using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Windows;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace ClipLine
{
    /// <summary>Listens for what Windows puts on the clipboard and hangs it on the line.</summary>
    public class ClipboardWatcher
    {
        readonly LineStore store;
        readonly DispatcherTimer retryTimer;
        long muteUntilTicks;
        string lastHash;
        DateTime lastHashAt = DateTime.MinValue;
        int retryCount;
        const int MaxRetries = 8;

        public ClipboardWatcher(LineStore store)
        {
            this.store = store;
            retryTimer = new DispatcherTimer(DispatcherPriority.Normal) { Interval = TimeSpan.FromMilliseconds(90) };
            retryTimer.Tick += (s, e) =>
            {
                retryTimer.Stop();
                ProcessClipboard();
            };
        }

        bool IsMuted { get { return DateTime.UtcNow.Ticks < System.Threading.Interlocked.Read(ref muteUntilTicks); } }

        /// <summary>Called when Tendedero itself copies something, so it does not hang its own copy.</summary>
        public void Mute()
        {
            System.Threading.Interlocked.Exchange(ref muteUntilTicks, DateTime.UtcNow.AddSeconds(1.5).Ticks);
            if (retryTimer.Dispatcher.CheckAccess())
            {
                retryTimer.Stop();
                retryCount = 0;
            }
        }

        public void RememberHash(string hash)
        {
            if (string.IsNullOrEmpty(hash)) return;
            lastHash = hash;
            lastHashAt = DateTime.UtcNow;
        }

        public void OnClipboardChanged()
        {
            if (IsMuted) return;
            if (!Settings.ClipboardAny) return;
            retryTimer.Stop();
            retryCount = 0;
            ProcessClipboard();
        }

        void ScheduleRetry(string reason)
        {
            if (retryCount >= MaxRetries)
            {
                App.Trace("clip gave up after retries: " + reason);
                return;
            }
            retryCount++;
            App.Trace("clip retry #" + retryCount + " (" + reason + ")");
            retryTimer.Stop();
            retryTimer.Start();
        }

        bool IsRecentDuplicate(string h)
        {
            return !string.IsNullOrEmpty(h) && h == lastHash && (DateTime.UtcNow - lastHashAt).TotalSeconds < 3.0;
        }

        void RecordHash(string h)
        {
            lastHash = h;
            lastHashAt = DateTime.UtcNow;
        }

        void ProcessClipboard()
        {
            if (IsMuted) return;
            if (!Settings.ClipboardAny) return;

            IDataObject data = null;
            System.Windows.Forms.IDataObject wfData = null;
            try
            {
                data = Clipboard.GetDataObject();
            }
            catch (COMException ex)
            {
                ScheduleRetry("wpf-com " + ex.ErrorCode);
                return;
            }
            catch (Exception ex)
            {
                App.Trace("clip wpf err: " + ex.Message);
            }

            try
            {
                wfData = System.Windows.Forms.Clipboard.GetDataObject();
            }
            catch (ExternalException ex)
            {
                if (data == null) { ScheduleRetry("wf-ext " + ex.ErrorCode); return; }
            }
            catch { }

            if (data == null && wfData == null)
            {
                ScheduleRetry("null-data");
                return;
            }

            try
            {
                var formats = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                try { if (data != null) foreach (var f in data.GetFormats(false)) formats.Add(f); } catch { }
                try { if (wfData != null) foreach (var f in wfData.GetFormats(false)) formats.Add(f); } catch { }

                if (LineWindow.DiagOn)
                {
                    var arr = new string[formats.Count];
                    formats.CopyTo(arr);
                    App.Trace("clip formats: " + string.Join(", ", arr));
                }

                if (formats.Count == 0)
                {
                    ScheduleRetry("empty-formats");
                    return;
                }

                // Never hang a password manager's secret.
                if (formats.Contains("org.nspasteboard.ConcealedType") ||
                    formats.Contains("ExcludeClipboardContentFromMonitorProcessing"))
                    return;
                try
                {
                    if (data != null && formats.Contains("CanIncludeInClipboardHistory"))
                    {
                        var noHistory = data.GetData("CanIncludeInClipboardHistory");
                        if (noHistory is string && (string)noHistory == "0") return;
                        if (noHistory is MemoryStream)
                        {
                            var ms = (MemoryStream)noHistory;
                            if (ms.Length >= 4)
                            {
                                var buf = ms.ToArray();
                                if (BitConverter.ToInt32(buf, 0) == 0) return;
                            }
                        }
                    }
                }
                catch { }

                // 1. Images (WeChat Alt+A, QQ, Snipaste, Windows Snipping Tool, browsers, etc.)
                bool hasImageFormat =
                    formats.Contains("PNG") ||
                    formats.Contains("image/png") ||
                    formats.Contains(DataFormats.Bitmap) ||
                    formats.Contains(DataFormats.Dib) ||
                    formats.Contains("Format17") || // CF_DIBV5
                    formats.Contains("CF_DIBV5");

                if (Settings.ClipboardImages && hasImageFormat)
                {
                    bool locked;
                    var png = ExtractClipboardPng(data, wfData, formats, out locked);
                    if (png != null && png.Length > 16)
                    {
                        var h = "b:" + LineStore.HashBytes(png);
                        if (!IsRecentDuplicate(h))
                        {
                            RecordHash(h);
                            var item = store.HangPngBytes(png);
                            if (item != null) OnHung(item);
                        }
                        return;
                    }
                    if (locked)
                    {
                        ScheduleRetry("image-locked");
                        return;
                    }
                    // Some capture apps announce an image format first and flush pixels milliseconds later.
                    if (retryCount < 3 && !formats.Contains(DataFormats.FileDrop))
                    {
                        ScheduleRetry("image-not-ready");
                        return;
                    }
                }

                // 2. Dropped image files on the clipboard (some capture tools copy a temp image file)
                if (Settings.ClipboardImages && formats.Contains(DataFormats.FileDrop))
                {
                    string[] files = null;
                    try { if (data != null) files = data.GetData(DataFormats.FileDrop) as string[]; } catch { }
                    if (files == null)
                    {
                        try { if (wfData != null) files = wfData.GetData(System.Windows.Forms.DataFormats.FileDrop) as string[]; } catch { }
                    }
                    if (files != null)
                    {
                        bool any = false;
                        foreach (var f in files)
                        {
                            if (!File.Exists(f) || !LineStore.IsImage(f)) continue;
                            var h = "f:" + LineStore.HashFile(f);
                            if (IsRecentDuplicate(h)) continue;
                            RecordHash(h);
                            var item = store.HangImageFile(f, false, true);
                            if (item != null) { OnHung(item); any = true; }
                        }
                        if (any) return;
                    }
                }

                // 3. Text & links
                if (Settings.ClipboardLinks || Settings.ClipboardText)
                {
                    string text = null;
                    try
                    {
                        if (data != null && data.GetDataPresent(DataFormats.UnicodeText))
                            text = data.GetData(DataFormats.UnicodeText) as string;
                        if (string.IsNullOrEmpty(text) && data != null && data.GetDataPresent(DataFormats.Text))
                            text = data.GetData(DataFormats.Text) as string;
                        if (string.IsNullOrEmpty(text) && wfData != null && wfData.GetDataPresent(System.Windows.Forms.DataFormats.UnicodeText))
                            text = wfData.GetData(System.Windows.Forms.DataFormats.UnicodeText) as string;
                    }
                    catch { }
                    if (string.IsNullOrEmpty(text)) return;

                    var trimmed = text.Trim();
                    if (trimmed.Length == 0 || trimmed.Length > 20000) return;

                    var h = "t:" + ShortHash(trimmed);
                    if (IsRecentDuplicate(h)) return;

                    if (LineStore.LooksLikeLink(trimmed))
                    {
                        if (!Settings.ClipboardLinks) return;
                        RecordHash(h);
                        var item = store.HangLink(trimmed, trimmed);
                        if (item != null) OnHung(item);
                    }
                    else
                    {
                        if (!Settings.ClipboardText) return;
                        RecordHash(h);
                        var item = store.HangNote(trimmed);
                        if (item != null) OnHung(item);
                    }
                }
            }
            catch (COMException ex)
            {
                ScheduleRetry("proc-com " + ex.ErrorCode);
            }
            catch (Exception ex)
            {
                App.Trace("clip proc err: " + ex.Message);
            }
        }

        static byte[] ExtractClipboardPng(IDataObject wpfData, System.Windows.Forms.IDataObject wfData, HashSet<string> formats, out bool locked)
        {
            locked = false;

            // Path A: Raw "PNG" stream (Windows Snipping Tool, Chrome, WeChat, Snipaste).
            foreach (var fmt in new[] { "PNG", "image/png" })
            {
                if (!formats.Contains(fmt)) continue;
                try
                {
                    object raw = null;
                    if (wfData != null) raw = wfData.GetData(fmt);
                    if (raw == null && wpfData != null) raw = wpfData.GetData(fmt);
                    var bytes = ReadStreamOrBytes(raw);
                    if (IsPngHeader(bytes))
                    {
                        App.Trace("clip image via " + fmt + " bytes=" + bytes.Length);
                        return bytes;
                    }
                }
                catch (COMException) { locked = true; }
                catch (ExternalException) { locked = true; }
                catch { }
            }

            // Path B: WinForms GDI+ GetImage (handles CF_BITMAP / CF_DIB / CF_DIBV5 reliably
            // for WeChat Alt+A, QQ, Snipaste, Paint — avoids WPF's known CF_DIB/DIBV5 bugs).
            try
            {
                using (var img = System.Windows.Forms.Clipboard.GetImage())
                {
                    if (img != null)
                    {
                        var bytes = DrawingImageToPng(img);
                        if (bytes != null)
                        {
                            App.Trace("clip image via WinForms.GetImage " + img.Width + "x" + img.Height);
                            return bytes;
                        }
                    }
                }
            }
            catch (ExternalException) { locked = true; }
            catch (Exception ex) { App.Trace("clip wf-img err: " + ex.Message); }

            // Path C: Raw CF_DIB / CF_DIBV5 stream wrapped with BITMAPFILEHEADER.
            foreach (var fmt in new[] { DataFormats.Dib, "Format17" })
            {
                if (!formats.Contains(fmt)) continue;
                try
                {
                    object raw = null;
                    if (wfData != null) raw = wfData.GetData(fmt);
                    if (raw == null && wpfData != null) raw = wpfData.GetData(fmt);
                    var dib = ReadStreamOrBytes(raw);
                    var png = DibBytesToPng(dib);
                    if (png != null)
                    {
                        App.Trace("clip image via raw " + fmt + " bytes=" + png.Length);
                        return png;
                    }
                }
                catch (COMException) { locked = true; }
                catch (ExternalException) { locked = true; }
                catch (Exception ex) { App.Trace("clip dib err: " + ex.Message); }
            }

            // Path D: WPF BitmapSource fallback (and handle System.Drawing.Bitmap if WPF hands one back).
            try
            {
                BitmapSource bmp = null;
                if (wpfData != null && wpfData.GetDataPresent(DataFormats.Bitmap))
                {
                    var obj = wpfData.GetData(DataFormats.Bitmap);
                    bmp = obj as BitmapSource;
                    if (bmp == null && obj is Image)
                    {
                        using (var img = (Image)obj)
                        {
                            var bytes = DrawingImageToPng(img);
                            if (bytes != null) { App.Trace("clip image via wpf-drawing"); return bytes; }
                        }
                    }
                }
                if (bmp == null) bmp = Clipboard.GetImage();
                if (bmp != null)
                {
                    var bytes = LineStore.EncodePng(bmp);
                    if (bytes != null)
                    {
                        App.Trace("clip image via WPF.GetImage " + bmp.PixelWidth + "x" + bmp.PixelHeight);
                        return bytes;
                    }
                }
            }
            catch (COMException) { locked = true; }
            catch (Exception ex) { App.Trace("clip wpf-img err: " + ex.Message); }

            return null;
        }

        static byte[] ReadStreamOrBytes(object obj)
        {
            if (obj == null) return null;
            if (obj is byte[]) return (byte[])obj;
            var ms = obj as MemoryStream;
            if (ms != null) return ms.ToArray();
            var st = obj as Stream;
            if (st != null)
            {
                using (var copy = new MemoryStream())
                {
                    if (st.CanSeek) st.Position = 0;
                    st.CopyTo(copy);
                    return copy.ToArray();
                }
            }
            return null;
        }

        static bool IsPngHeader(byte[] b)
        {
            return b != null && b.Length > 32 && b[0] == 0x89 && b[1] == 0x50 && b[2] == 0x4E && b[3] == 0x47;
        }

        static byte[] DrawingImageToPng(Image img)
        {
            if (img == null || img.Width <= 0 || img.Height <= 0) return null;

            // If it is already a Bitmap, read pixels directly via LockBits so GDI+ DrawImage
            // never premultiplies away RGB bytes when CF_DIB leaves alpha = 0.
            var srcBmp = img as Bitmap;
            if (srcBmp != null)
            {
                using (var copy = new Bitmap(srcBmp.Width, srcBmp.Height, PixelFormat.Format32bppArgb))
                {
                    var rect = new Rectangle(0, 0, srcBmp.Width, srcBmp.Height);
                    BitmapData srcBd = null, dstBd = null;
                    try
                    {
                        srcBd = srcBmp.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
                        dstBd = copy.LockBits(rect, ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
                        int rowBytes = srcBmp.Width * 4;
                        var px = new byte[rowBytes * srcBmp.Height];
                        bool anyOpaque = false;
                        for (int y = 0; y < srcBmp.Height; y++)
                        {
                            Marshal.Copy(IntPtr.Add(srcBd.Scan0, y * srcBd.Stride), px, y * rowBytes, rowBytes);
                        }
                        for (int i = 3; i < px.Length; i += 4)
                        {
                            if (px[i] != 0) { anyOpaque = true; break; }
                        }
                        if (!anyOpaque)
                        {
                            for (int i = 3; i < px.Length; i += 4) px[i] = 255;
                        }
                        for (int y = 0; y < srcBmp.Height; y++)
                        {
                            Marshal.Copy(px, y * rowBytes, IntPtr.Add(dstBd.Scan0, y * dstBd.Stride), rowBytes);
                        }
                    }
                    finally
                    {
                        if (srcBd != null) try { srcBmp.UnlockBits(srcBd); } catch { }
                        if (dstBd != null) try { copy.UnlockBits(dstBd); } catch { }
                    }

                    using (var ms = new MemoryStream())
                    {
                        copy.Save(ms, ImageFormat.Png);
                        return ms.ToArray();
                    }
                }
            }

            using (var fallback = new Bitmap(img.Width, img.Height, PixelFormat.Format32bppArgb))
            {
                using (var g = Graphics.FromImage(fallback))
                {
                    g.CompositingMode = System.Drawing.Drawing2D.CompositingMode.SourceCopy;
                    g.DrawImage(img, 0, 0, img.Width, img.Height);
                }
                FlattenDrawingAlpha(fallback);
                using (var ms = new MemoryStream())
                {
                    fallback.Save(ms, ImageFormat.Png);
                    return ms.ToArray();
                }
            }
        }

        static void FlattenDrawingAlpha(Bitmap bmp)
        {
            var rect = new Rectangle(0, 0, bmp.Width, bmp.Height);
            BitmapData bd = null;
            try
            {
                bd = bmp.LockBits(rect, ImageLockMode.ReadWrite, PixelFormat.Format32bppArgb);
                int byteCount = Math.Abs(bd.Stride) * bmp.Height;
                var px = new byte[byteCount];
                Marshal.Copy(bd.Scan0, px, 0, byteCount);
                bool anyOpaque = false;
                for (int i = 3; i < px.Length; i += 4)
                {
                    if (px[i] != 0) { anyOpaque = true; break; }
                }
                if (!anyOpaque)
                {
                    for (int i = 3; i < px.Length; i += 4) px[i] = 255;
                    Marshal.Copy(px, 0, bd.Scan0, byteCount);
                }
            }
            catch { }
            finally
            {
                if (bd != null) try { bmp.UnlockBits(bd); } catch { }
            }
        }

        static byte[] DibBytesToPng(byte[] dib)
        {
            if (dib == null || dib.Length < 40) return null;
            int headerSize = BitConverter.ToInt32(dib, 0);
            if (headerSize < 40 || headerSize > dib.Length) return null;
            int bpp = BitConverter.ToInt16(dib, 14);
            int compression = BitConverter.ToInt32(dib, 16);
            int clrUsed = BitConverter.ToInt32(dib, 32);

            int paletteBytes = 0;
            if (clrUsed > 0) paletteBytes = clrUsed * 4;
            else if (bpp <= 8) paletteBytes = (1 << bpp) * 4;
            else if (compression == 3 && headerSize == 40) paletteBytes = 12; // BI_BITFIELDS masks

            int offset = 14 + headerSize + paletteBytes;
            if (offset >= 14 + dib.Length) offset = 14 + headerSize;

            var bmpFile = new byte[14 + dib.Length];
            bmpFile[0] = (byte)'B';
            bmpFile[1] = (byte)'M';
            BitConverter.GetBytes(bmpFile.Length).CopyTo(bmpFile, 2);
            BitConverter.GetBytes(offset).CopyTo(bmpFile, 10);
            Buffer.BlockCopy(dib, 0, bmpFile, 14, dib.Length);

            try
            {
                using (var ms = new MemoryStream(bmpFile))
                using (var img = Image.FromStream(ms))
                    return DrawingImageToPng(img);
            }
            catch
            {
                try
                {
                    using (var ms = new MemoryStream(bmpFile))
                    {
                        var frame = BitmapFrame.Create(ms, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
                        return LineStore.EncodePng(frame);
                    }
                }
                catch { return null; }
            }
        }

        public event Action<LineItem> Hung;
        void OnHung(LineItem item)
        {
            Chime.Play();
            var h = Hung;
            if (h != null) h(item);
        }

        static string ShortHash(string s)
        {
            using (var md5 = MD5.Create())
            {
                var bytes = md5.ComputeHash(Encoding.UTF8.GetBytes(s));
                var sb = new StringBuilder();
                for (int i = 0; i < 8; i++) sb.Append(bytes[i].ToString("x2"));
                return sb.ToString();
            }
        }
    }
}
