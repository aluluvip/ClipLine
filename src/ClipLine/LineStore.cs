using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace ClipLine
{
    /// <summary>Everything hanging on the line, and the file that remembers it.</summary>
    public class LineStore
    {
        public readonly List<LineItem> Items = new List<LineItem>();
        static readonly string StateFile = Path.Combine(Settings.Root, "line.json");

        public event Action Changed;

        void Raise() { var h = Changed; if (h != null) h(); }

        // ---- loading -------------------------------------------------------

        public void Load()
        {
            Items.Clear();
            try
            {
                if (File.Exists(StateFile))
                {
                    var root = Json.Parse(File.ReadAllText(StateFile, Encoding.UTF8)) as Dictionary<string, object>;
                    object arrObj;
                    if (root != null && root.TryGetValue("items", out arrObj))
                    {
                        var arr = arrObj as List<object>;
                        if (arr != null)
                        {
                            foreach (var entry in arr)
                            {
                                var o = entry as Dictionary<string, object>;
                                if (o == null) continue;
                                var it = FromJson(o);
                                if (it != null) Items.Add(it);
                            }
                        }
                    }
                }
            }
            catch { }

            // Photos already in our own folder but missing from the file (crash, manual copy).
            try
            {
                Directory.CreateDirectory(Settings.ImagesDir);
                foreach (var f in Directory.GetFiles(Settings.ImagesDir))
                {
                    if (!IsImage(f)) continue;
                    bool known = false;
                    foreach (var it in Items)
                        if (it.Kind == ItemKind.Photo && string.Equals(it.Path, f, StringComparison.OrdinalIgnoreCase)) { known = true; break; }
                    if (known) continue;
                    Items.Add(LineItem.NewPhoto(f, true, null));
                }
            }
            catch { }

            // A smaller "keep on line" than last time takes effect straight away.
            EnforceLimit(null);
            Sort();
            Save();
            Raise();
        }

        public static bool IsImage(string path)
        {
            var e = Path.GetExtension(path);
            if (string.IsNullOrEmpty(e)) return false;
            e = e.ToLowerInvariant();
            return e == ".png" || e == ".jpg" || e == ".jpeg" || e == ".gif" || e == ".bmp" || e == ".webp" || e == ".tif" || e == ".tiff";
        }

        LineItem FromJson(Dictionary<string, object> o)
        {
            var kindText = Json.Str(o, "kind", "photo");
            var it = new LineItem
            {
                Id = Json.Str(o, "id", Guid.NewGuid().ToString("N")),
                Path = Json.Str(o, "path", null),
                Text = Json.Str(o, "text", null),
                Hash = Json.Str(o, "hash", null),
                Pinned = Json.Bool(o, "pinned", false),
                Owned = Json.Bool(o, "owned", false),
                TrashPath = Json.Str(o, "trashPath", null),
                Created = FromUnix(Json.Num(o, "created", 0)),
                Kind = kindText == "note" ? ItemKind.Note : kindText == "link" ? ItemKind.Link : ItemKind.Photo,
            };
            return it;
        }

        static DateTime FromUnix(double seconds)
        {
            if (seconds <= 0) return DateTime.Now;
            try { return DateTimeOffset.FromUnixTimeSeconds((long)seconds).LocalDateTime; }
            catch { return DateTime.Now; }
        }

        static double ToUnix(DateTime t)
        {
            try { return new DateTimeOffset(t).ToUnixTimeSeconds(); } catch { return 0; }
        }

        // ---- saving --------------------------------------------------------

        public void Save()
        {
            try
            {
                Directory.CreateDirectory(Settings.Root);
                var sb = new StringBuilder();
                sb.Append("{\"version\":1,\"items\":[");
                for (int i = 0; i < Items.Count; i++)
                {
                    var it = Items[i];
                    if (i > 0) sb.Append(',');
                    sb.Append('{');
                    sb.Append("\"id\":").Append(Json.Escape(it.Id)).Append(',');
                    sb.Append("\"kind\":").Append(Json.Escape(it.Kind == ItemKind.Note ? "note" : it.Kind == ItemKind.Link ? "link" : "photo")).Append(',');
                    sb.Append("\"path\":").Append(Json.Escape(it.Path)).Append(',');
                    sb.Append("\"text\":").Append(Json.Escape(it.Text)).Append(',');
                    sb.Append("\"hash\":").Append(Json.Escape(it.Hash)).Append(',');
                    sb.Append("\"owned\":").Append(it.Owned ? "true" : "false").Append(',');
                    sb.Append("\"trashPath\":").Append(Json.Escape(it.TrashPath)).Append(',');
                    sb.Append("\"pinned\":").Append(it.Pinned ? "true" : "false").Append(',');
                    sb.Append("\"created\":").Append(ToUnix(it.Created).ToString("0", CultureInfo.InvariantCulture));
                    sb.Append('}');
                }
                sb.Append("]}");
                File.WriteAllText(StateFile, sb.ToString(), new UTF8Encoding(false));
            }
            catch { }
        }

        // ---- adding --------------------------------------------------------

        /// <summary>Puts an item at the left end of the line. Returns false when it is already there.</summary>
        public bool Add(LineItem item)
        {
            if (item == null) return false;
            if (!string.IsNullOrEmpty(item.Hash))
                foreach (var it in Items)
                    if (it.Kind == item.Kind && it.Hash == item.Hash) return false;

            Items.Insert(0, item);
            EnforceLimit(item);
            Sort();
            Save();
            Raise();
            return true;
        }

        void EnforceLimit(LineItem justAdded)
        {
            int limit = Settings.KeepOnLine;
            if (limit <= 0) return;
            while (Items.Count > limit)
            {
                LineItem victim = null;
                for (int i = Items.Count - 1; i >= 0; i--)
                {
                    var it = Items[i];
                    if (it.Pinned || ReferenceEquals(it, justAdded)) continue;
                    victim = it;
                    break;
                }
                if (victim == null) break;
                Items.Remove(victim);
                DeleteFileOf(victim);
            }
        }

        /// <summary>
        /// Takes a picture off the disk, but not away: it moves to the trash folder for a
        /// few days, which is what makes Ctrl+Alt+Z able to put it back on the line.
        /// </summary>
        void DeleteFileOf(LineItem it)
        {
            if (it.Kind != ItemKind.Photo || !it.Owned || string.IsNullOrEmpty(it.Path)) return;
            try
            {
                if (!File.Exists(it.Path)) return;
                Directory.CreateDirectory(Settings.TrashDir);
                var name = DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture)
                    + "-" + Guid.NewGuid().ToString("N").Substring(0, 6)
                    + Path.GetExtension(it.Path);
                var target = Path.Combine(Settings.TrashDir, name);
                File.Move(it.Path, target);
                it.TrashPath = target;
            }
            catch
            {
                try { Native.Recycle(it.Path); } catch { }
            }
        }

        /// <summary>Forgets pictures that have been off the line for more than a week.</summary>
        public static void PurgeTrash()
        {
            try
            {
                if (!Directory.Exists(Settings.TrashDir)) return;
                var cutoff = DateTime.Now.AddDays(-7);
                foreach (var f in Directory.GetFiles(Settings.TrashDir))
                {
                    try
                    {
                        if (File.GetLastWriteTime(f) < cutoff) File.Delete(f);
                    }
                    catch { }
                }
            }
            catch { }
        }

        public void Remove(LineItem item, bool deleteFile)
        {
            if (item == null) return;
            Items.Remove(item);
            if (deleteFile) DeleteFileOf(item);
            Save();
            Raise();
        }

        public void RemoveMany(IEnumerable<LineItem> items, bool deleteFile)
        {
            foreach (var it in new List<LineItem>(items))
            {
                Items.Remove(it);
                if (deleteFile) DeleteFileOf(it);
            }
            Save();
            Raise();
        }

        public void TogglePin(LineItem item)
        {
            if (item == null) return;
            item.Pinned = !item.Pinned;
            Sort();
            Save();
            Raise();
        }

        /// <summary>Pinned cards keep their place; the rest are newest first.</summary>
        public void Sort()
        {
            Items.Sort((a, b) =>
            {
                if (a.Pinned != b.Pinned) return a.Pinned ? -1 : 1;
                return b.Created.CompareTo(a.Created);
            });
        }

        public LineItem Find(string id)
        {
            foreach (var it in Items) if (it.Id == id) return it;
            return null;
        }

        // ---- putting things on the line ------------------------------------

        public LineItem HangImageFile(string path, bool owned, bool copyIntoLibrary)
        {
            string finalPath = path;
            bool isOwned = owned;
            string hash = HashFile(path);

            // Same picture again: it is already on the line, so do not spend a
            // second copy of it on disk.
            if (!string.IsNullOrEmpty(hash))
                foreach (var it in Items)
                    if (it.Kind == ItemKind.Photo && it.Hash == hash) return null;

            if (copyIntoLibrary)
            {
                try
                {
                    Directory.CreateDirectory(Settings.ImagesDir);
                    var ext = Path.GetExtension(path);
                    if (string.IsNullOrEmpty(ext)) ext = ".png";
                    var name = DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture) + "-" + Guid.NewGuid().ToString("N").Substring(0, 6) + ext;
                    finalPath = Path.Combine(Settings.ImagesDir, name);
                    File.Copy(path, finalPath, true);
                    isOwned = true;
                }
                catch
                {
                    finalPath = path;
                    isOwned = false;
                }
            }

            var item = LineItem.NewPhoto(finalPath, isOwned, hash);
            return Add(item) ? item : null;
        }

        public LineItem HangBitmap(BitmapSource bmp)
        {
            try
            {
                var png = EncodePng(bmp);
                return png != null ? HangPngBytes(png) : null;
            }
            catch { return null; }
        }

        public LineItem HangPngBytes(byte[] pngBytes)
        {
            if (pngBytes == null || pngBytes.Length < 16) return null;
            try
            {
                var hash = HashBytes(pngBytes);
                if (!string.IsNullOrEmpty(hash))
                    foreach (var it in Items)
                        if (it.Kind == ItemKind.Photo && it.Hash == hash) return null;

                Directory.CreateDirectory(Settings.ImagesDir);
                var name = DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture) + "-" + Guid.NewGuid().ToString("N").Substring(0, 6) + ".png";
                var path = Path.Combine(Settings.ImagesDir, name);
                File.WriteAllBytes(path, pngBytes);

                var item = LineItem.NewPhoto(path, true, hash);
                return Add(item) ? item : null;
            }
            catch { return null; }
        }

        public static byte[] EncodePng(BitmapSource bmp)
        {
            if (bmp == null) return null;
            try
            {
                bmp = FlattenAlpha(bmp);
                var enc = new PngBitmapEncoder();
                enc.Frames.Add(BitmapFrame.Create(bmp));
                using (var ms = new MemoryStream())
                {
                    enc.Save(ms);
                    return ms.ToArray();
                }
            }
            catch { return null; }
        }

        public static string HashBytes(byte[] data)
        {
            if (data == null || data.Length == 0) return null;
            try
            {
                using (var md5 = MD5.Create())
                {
                    var bytes = md5.ComputeHash(data);
                    var sb = new StringBuilder();
                    foreach (var b in bytes) sb.Append(b.ToString("x2", CultureInfo.InvariantCulture));
                    return sb.ToString();
                }
            }
            catch { return null; }
        }

        /// <summary>
        /// A CF_DIB picture put on the clipboard by a screen-capture tool carries no real
        /// alpha channel, and WPF reads its 4th byte as 0. Saved as-is that is a fully
        /// transparent PNG, i.e. a blank white card. When every pixel is transparent, the
        /// colour is all we have: lay it over white.
        /// </summary>
        static BitmapSource FlattenAlpha(BitmapSource bmp)
        {
            try
            {
                if (bmp == null) return null;
                var src = bmp;
                if (src.Format != PixelFormats.Bgra32 && src.Format != PixelFormats.Pbgra32)
                    src = new FormatConvertedBitmap(src, PixelFormats.Bgra32, null, 0);
                int w = src.PixelWidth, h = src.PixelHeight;
                if (w <= 0 || h <= 0) return bmp;
                int stride = w * 4;
                var px = new byte[stride * h];
                src.CopyPixels(px, stride, 0);
                bool anyOpaque = false;
                for (int i = 3; i < px.Length; i += 4) if (px[i] != 0) { anyOpaque = true; break; }
                if (anyOpaque) return bmp;
                // The colour is still in the RGB bytes; only the alpha byte is a lie.
                for (int i = 3; i < px.Length; i += 4) px[i] = 255;
                var fixedBmp = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgra32, null, px, stride);
                fixedBmp.Freeze();
                return fixedBmp;
            }
            catch { return bmp; }
        }

        public LineItem HangNote(string text)
        {
            var t = (text ?? "").Trim();
            if (t.Length == 0) return null;
            var item = LineItem.NewNote(t);
            item.Hash = "t:" + ShortHash(t);
            return Add(item) ? item : null;
        }

        public LineItem HangLink(string url, string title)
        {
            var item = LineItem.NewLink(url, title);
            item.Hash = "l:" + ShortHash(url);
            return Add(item) ? item : null;
        }

        // ---- hashing -------------------------------------------------------

        public static string HashFile(string path)
        {
            try
            {
                using (var md5 = MD5.Create())
                using (var fs = File.OpenRead(path))
                {
                    var bytes = md5.ComputeHash(fs);
                    var sb = new StringBuilder();
                    foreach (var b in bytes) sb.Append(b.ToString("x2", CultureInfo.InvariantCulture));
                    return sb.ToString();
                }
            }
            catch { return null; }
        }

        static string ShortHash(string s)
        {
            try
            {
                using (var md5 = MD5.Create())
                {
                    var bytes = md5.ComputeHash(Encoding.UTF8.GetBytes(s));
                    var sb = new StringBuilder();
                    for (int i = 0; i < 8; i++) sb.Append(bytes[i].ToString("x2", CultureInfo.InvariantCulture));
                    return sb.ToString();
                }
            }
            catch { return s.GetHashCode().ToString("x", CultureInfo.InvariantCulture); }
        }

        public static bool LooksLikeLink(string text)
        {
            if (string.IsNullOrEmpty(text)) return false;
            var t = text.Trim();
            if (t.IndexOf(' ') >= 0 || t.IndexOf('\n') >= 0) return false;
            return t.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
                || t.StartsWith("https://", StringComparison.OrdinalIgnoreCase)
                || t.StartsWith("www.", StringComparison.OrdinalIgnoreCase);
        }
    }
}
