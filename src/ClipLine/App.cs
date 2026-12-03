using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Forms;
using System.Windows.Interop;
using System.Windows.Threading;
using Microsoft.Win32;

namespace ClipLine
{
    /// <summary>The app: one tray icon, hotkeys, and the line.</summary>
    public class App : System.Windows.Application
    {
        const int HotkeyToggle = 1;
        const int HotkeySearch = 2;
        const int HotkeyUndo = 3;
        const int HotkeyMenu = 4;
        const int HotkeyLeft = 5;
        const int HotkeyRight = 6;
        const uint TrayIconId = 1;

        static Mutex singleInstance;
        static EventWaitHandle activateEvent;
        bool demo;
        bool quitting;

        LineStore store;
        ClipboardWatcher clip;
        ScreenshotWatcher shots;
        LineWindow line;
        HwndSource source;
        IntPtr mainHwnd;
        bool hooksInstalled;

        ContextMenuStrip trayMenu;
        ToolStripMenuItem revealMenuItem;
        ToolStripMenuItem clearMenuItem;
        IntPtr trayHIcon;
        bool trayAdded;
        bool arrowHotkeysOn;
        uint wmTaskbarCreated;
        DispatcherTimer trayRetryTimer;
        int trayRetryAttempts;

        [STAThread]
        public static void Main()
        {
            AppDomain.CurrentDomain.UnhandledException += (s, e) => Log("unhandled", e.ExceptionObject as Exception);
            try
            {
                var argv0 = Environment.GetCommandLineArgs();
                LineWindow.DiagOn = Array.IndexOf(argv0, "--demo") > 0 || Array.IndexOf(argv0, "--diag") > 0;

                bool created;
                singleInstance = new Mutex(true, "ClipLine.SingleInstance.9f2c", out created);
                Trace("main start created=" + created);
                if (!created) { AskTheOtherOneToShow(); return; }

                var app = new App();
                app.DispatcherUnhandledException += (s, e) => { Log("dispatcher", e.Exception); e.Handled = true; };
                app.InitializeComponent();
                var argv = Environment.GetCommandLineArgs();
                app.demo = Array.IndexOf(argv, "--demo") > 0;
                LineWindow.DiagOn = app.demo || Array.IndexOf(argv, "--diag") > 0;
                app.Run();
                Trace("run returned");
            }
            catch (Exception ex)
            {
                Log("main", ex);
            }
        }

        /// <summary>
        /// A second copy of the exe (double-clicked in Explorer, say) wakes the one already
        /// running and asks it to drop the line, instead of failing silently.
        /// </summary>
        static void AskTheOtherOneToShow()
        {
            for (int attempt = 0; attempt < 40; attempt++)
            {
                try
                {
                    using (var handle = EventWaitHandle.OpenExisting(ActivateEventName))
                    {
                        handle.Set();
                        return;
                    }
                }
                catch (WaitHandleCannotBeOpenedException) { Thread.Sleep(50); }
                catch { return; }
            }
        }

        const string ActivateEventName = "ClipLine.Activate.9f2c";

        internal static void Trace(string what)
        {
            if (!LineWindow.DiagOn) return;
            try
            {
                var path = Environment.GetEnvironmentVariable("CLIPLINE_DIAG");
                if (string.IsNullOrEmpty(path)) path = Path.Combine(Settings.Root, "diag.log");
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                File.AppendAllText(path, DateTime.Now.ToString("HH:mm:ss.fff") + " app " + what + "\r\n");
            }
            catch { }
        }

        static void Log(string where, Exception ex)
        {
            try
            {
                var path = Environment.GetEnvironmentVariable("CLIPLINE_DIAG");
                if (string.IsNullOrEmpty(path)) path = Path.Combine(Settings.Root, "crash.log");
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                File.AppendAllText(path, DateTime.Now.ToString("s") + " [" + where + "] " + ex + "\r\n\r\n");
            }
            catch { }
        }

        void InitializeComponent()
        {
            ShutdownMode = ShutdownMode.OnExplicitShutdown;
            Startup += OnStartup;
        }

        void OnStartup(object sender, StartupEventArgs e)
        {
            Settings.Load();
            Loc.Apply(Settings.Language);
            wmTaskbarCreated = Native.RegisterWindowMessage("TaskbarCreated");

            store = new LineStore();
            store.Load();
            LineStore.PurgeTrash();

            clip = new ClipboardWatcher(store);
            shots = new ScreenshotWatcher(store);

            line = new LineWindow(store, clip);
            line.Message += text => { /* reserved for toasts */ };
            line.ContextMenuAsked += at => ShowTrayMenu(at);
            line.ArrowHotkeysWanted += on => SetArrowHotkeys(on);
            line.SourceInitialized += (s, a) =>
            {
                var helper = new WindowInteropHelper(line);
                mainHwnd = helper.Handle;
                source = HwndSource.FromHwnd(mainHwnd);
                if (source != null) source.AddHook(WndProc);
                InstallHooks(mainHwnd);
                EnsureTrayIcon();
            };
            line.Show();
            line.HideLine();

            shots.Hung += item => line.Peek(item);
            clip.Hung += item => line.Peek(item);
            StartWatchers();

            RebuildTrayMenu();
            EnsureTrayIcon();
            Dispatcher.BeginInvoke(new Action(() => OfferFirstRun()), DispatcherPriority.ApplicationIdle);

            SystemEvents.UserPreferenceChanged += (s, a) =>
            {
                if (a.Category == UserPreferenceCategory.General || a.Category == UserPreferenceCategory.Color)
                    Dispatcher.BeginInvoke(new Action(() => RefreshTheme()));
            };

            ListenForSecondInstance();

            if (demo) Dispatcher.BeginInvoke(new Action(() => line.DemoMode()));
        }

        void StartWatchers()
        {
            shots.Start();
            Trace("watching " + string.Join(", ", shots.Folders.ToArray()));
        }

        /// <summary>
        /// The first start asks once whether copying should hang too. Until it is answered the
        /// three clipboard switches are all off, so a copy looks like it does nothing.
        /// </summary>
        void OfferFirstRun()
        {
            try
            {
                if (Settings.CopyingOffered) { WelcomeOnce(); return; }
                Settings.CopyingOffered = true;

                var dlg = new FirstRun(!Settings.StartWithWindows);
                dlg.ShowDialog();
                if (dlg.Accepted)
                {
                    Settings.ClipboardImages = dlg.WantImages;
                    Settings.ClipboardText = dlg.WantText;
                    Settings.ClipboardLinks = dlg.WantLinks;
                    if (dlg.WantLogin) Settings.StartWithWindows = true;
                }
                RebuildTrayMenu();
                WelcomeOnce();
            }
            catch (Exception ex) { Log("firstrun", ex); }
        }

        /// <summary>The very first start drops the line so it is obvious where it lives.</summary>
        void WelcomeOnce()
        {
            if (Settings.Welcomed) return;
            Settings.Welcomed = true;
            line.Reveal(false);
            var t = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
            t.Tick += (s, e) => { t.Stop(); line.HideLine(); };
            t.Start();
        }

        void StartWatchLine()
        {
            using (var dlg = new FolderBrowserDialog())
            {
                dlg.Description = Loc.PickExtraFolder;
                dlg.SelectedPath = shots.Folder ?? "";
                dlg.ShowNewFolderButton = true;
                if (dlg.ShowDialog() == DialogResult.OK)
                {
                    if (!shots.AddFolder(dlg.SelectedPath))
                        System.Windows.MessageBox.Show(Loc.FolderMissing + "\n" + dlg.SelectedPath, "ClipLine");
                    RebuildTrayMenu();
                }
            }
        }

        void ListenForSecondInstance()
        {
            try
            {
                activateEvent = new EventWaitHandle(false, EventResetMode.AutoReset, ActivateEventName);
                var thread = new Thread(() =>
                {
                    while (true)
                    {
                        activateEvent.WaitOne();
                        if (quitting) return;
                        Dispatcher.BeginInvoke(new Action(() => line.ToggleReveal()));
                    }
                });
                thread.IsBackground = true;
                thread.Start();
            }
            catch (Exception ex) { Log("activate", ex); }
        }

        void InstallHooks(IntPtr hwnd)
        {
            if (hooksInstalled) return;
            hooksInstalled = true;

            Trace("clipboard listener " + Native.AddClipboardFormatListener(hwnd));

            // Ctrl+Alt+T / F / Z / M
            Trace("hotkey toggle " + Native.RegisterHotKey(hwnd, HotkeyToggle, 0x0003, 0x54)); // T
            Trace("hotkey search " + Native.RegisterHotKey(hwnd, HotkeySearch, 0x0003, 0x46)); // F
            Trace("hotkey undo " + Native.RegisterHotKey(hwnd, HotkeyUndo, 0x0003, 0x5A));     // Z
            Trace("hotkey menu " + Native.RegisterHotKey(hwnd, HotkeyMenu, 0x0003, 0x4D));     // M

            // Tool window (hidden from Alt+Tab); WM_MOUSEACTIVATE handles non-activating clicks
            // so clicking a card puts it on the clipboard without stealing focus from your app.
            Native.AddStyle(hwnd, Native.WS_EX_TOOLWINDOW);
        }

        void SetArrowHotkeys(bool on)
        {
            if (mainHwnd == IntPtr.Zero || quitting) return;
            if (on == arrowHotkeysOn) return;
            arrowHotkeysOn = on;
            try
            {
                if (on)
                {
                    Native.RegisterHotKey(mainHwnd, HotkeyLeft, 0, 0x25);  // VK_LEFT
                    Native.RegisterHotKey(mainHwnd, HotkeyRight, 0, 0x27); // VK_RIGHT
                }
                else
                {
                    Native.UnregisterHotKey(mainHwnd, HotkeyLeft);
                    Native.UnregisterHotKey(mainHwnd, HotkeyRight);
                }
            }
            catch { }
        }

        IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (msg == Native.WM_MOUSEACTIVATE)
            {
                // Keep focus in the user's editor/chat window unless they are typing in search.
                if (!line.IsSearchVisible)
                {
                    handled = true;
                    return new IntPtr(Native.MA_NOACTIVATE);
                }
            }
            else if (msg == Native.WM_HOTKEY)
            {
                int id = wParam.ToInt32();
                Dispatcher.BeginInvoke(new Action(() => line.OnHotkey(id)));
                handled = true;
            }
            else if (msg == Native.WM_CLIPBOARDUPDATE)
            {
                Dispatcher.BeginInvoke(new Action(() => clip.OnClipboardChanged()));
                handled = true;
            }
            else if (msg == Native.WM_TRAYICON)
            {
                int ev = (int)(lParam.ToInt64() & 0xFFFF);
                if (ev == Native.WM_LBUTTONUP || ev == Native.NIN_SELECT || ev == Native.NIN_KEYSELECT)
                {
                    Dispatcher.BeginInvoke(new Action(() => line.ToggleReveal()));
                    handled = true;
                }
                else if (ev == Native.WM_RBUTTONUP || ev == Native.WM_CONTEXTMENU)
                {
                    Native.POINT p;
                    Native.GetCursorPos(out p);
                    Dispatcher.BeginInvoke(new Action(() => ShowTrayMenu(new System.Windows.Point(p.X, p.Y))));
                    handled = true;
                }
            }
            else if (msg == Native.WM_SETTINGCHANGE)
            {
                Dispatcher.BeginInvoke(new Action(() => RefreshTheme()));
            }
            else if (wmTaskbarCreated != 0 && msg == (int)wmTaskbarCreated)
            {
                trayAdded = false;
                trayRetryAttempts = 0;
                Dispatcher.BeginInvoke(new Action(() => EnsureTrayIcon()));
            }
            return IntPtr.Zero;
        }

        void RefreshTheme()
        {
            Theme.Forget();
            if (line != null) line.Retheme();
            UpdateTrayIcon();
            RebuildTrayMenu();
        }

        void UpdateTrayIcon()
        {
            if (quitting || !trayAdded || mainHwnd == IntPtr.Zero) return;
            IntPtr nextIcon = LoadTrayHIcon();
            if (nextIcon == IntPtr.Zero) return;
            IntPtr oldIcon = trayHIcon;
            trayHIcon = nextIcon;
            try
            {
                var nid = new Native.NOTIFYICONDATA
                {
                    cbSize = Marshal.SizeOf(typeof(Native.NOTIFYICONDATA)),
                    hWnd = mainHwnd,
                    uID = TrayIconId,
                    uFlags = Native.NIF_ICON,
                    hIcon = trayHIcon,
                };
                Native.Shell_NotifyIconW(Native.NIM_MODIFY, ref nid);
            }
            catch { }
            if (oldIcon != IntPtr.Zero && oldIcon != trayHIcon)
            {
                try { Native.DestroyIcon(oldIcon); } catch { }
            }
        }

        // ---- tray ------------------------------------------------------------

        void EnsureTrayIcon()
        {
            if (quitting || mainHwnd == IntPtr.Zero || trayAdded) return;

            if (trayHIcon == IntPtr.Zero) trayHIcon = LoadTrayHIcon();
            if (trayHIcon == IntPtr.Zero) return;

            var nid = new Native.NOTIFYICONDATA
            {
                cbSize = Marshal.SizeOf(typeof(Native.NOTIFYICONDATA)),
                hWnd = mainHwnd,
                uID = TrayIconId,
                uFlags = Native.NIF_MESSAGE | Native.NIF_ICON | Native.NIF_TIP | Native.NIF_SHOWTIP,
                uCallbackMessage = Native.WM_TRAYICON,
                hIcon = trayHIcon,
                szTip = "ClipLine",
            };

            bool ok = Native.Shell_NotifyIconW(Native.NIM_ADD, ref nid);
            int err = Marshal.GetLastWin32Error();
            Trace("tray NIM_ADD=" + ok + " err=" + err + " hwnd=" + mainHwnd + " hIcon=" + trayHIcon);
            if (ok)
            {
                trayAdded = true;
                if (trayRetryTimer != null) trayRetryTimer.Stop();

                nid.uTimeoutOrVersion = Native.NOTIFYICON_VERSION_4;
                Native.Shell_NotifyIconW(Native.NIM_SETVERSION, ref nid);

                // On Windows 11, Explorer puts newly registered tray icons inside the overflow
                // chevron unless IsPromoted=1. Promote our own entry once if unset.
                var promoteTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(900) };
                promoteTimer.Tick += (s, e) => { promoteTimer.Stop(); PromoteOwnTrayIconOnce(); };
                promoteTimer.Start();
            }
            else
            {
                if (trayRetryAttempts < 15)
                {
                    trayRetryAttempts++;
                    if (trayRetryTimer == null)
                    {
                        trayRetryTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
                        trayRetryTimer.Tick += (s, e) => { trayRetryTimer.Stop(); EnsureTrayIcon(); };
                    }
                    trayRetryTimer.Start();
                }
            }
        }

        static void PromoteOwnTrayIconOnce()
        {
            try
            {
                var exePath = System.Reflection.Assembly.GetExecutingAssembly().Location;
                if (string.IsNullOrEmpty(exePath)) return;
                using (var root = Registry.CurrentUser.OpenSubKey(@"Control Panel\NotifyIconSettings", false))
                {
                    if (root == null) return;
                    foreach (var name in root.GetSubKeyNames())
                    {
                        try
                        {
                            using (var sub = Registry.CurrentUser.OpenSubKey(@"Control Panel\NotifyIconSettings\" + name, true))
                            {
                                if (sub == null) continue;
                                var p = sub.GetValue("ExecutablePath") as string;
                                if (!string.Equals(p, exePath, StringComparison.OrdinalIgnoreCase)) continue;
                                // Only promote when the user has not explicitly turned it off (0).
                                if (sub.GetValue("IsPromoted") == null)
                                {
                                    sub.SetValue("IsPromoted", 1, RegistryValueKind.DWord);
                                    Trace("tray promoted key=" + name);
                                }
                                return;
                            }
                        }
                        catch { }
                    }
                }
            }
            catch { }
        }

        void RemoveTrayIcon()
        {
            if (trayRetryTimer != null) trayRetryTimer.Stop();
            if (trayAdded && mainHwnd != IntPtr.Zero)
            {
                try
                {
                    var nid = new Native.NOTIFYICONDATA
                    {
                        cbSize = Marshal.SizeOf(typeof(Native.NOTIFYICONDATA)),
                        hWnd = mainHwnd,
                        uID = TrayIconId,
                    };
                    Native.Shell_NotifyIconW(Native.NIM_DELETE, ref nid);
                }
                catch { }
                trayAdded = false;
            }
            if (trayHIcon != IntPtr.Zero)
            {
                try { Native.DestroyIcon(trayHIcon); } catch { }
                trayHIcon = IntPtr.Zero;
            }
        }

        void RebuildTrayMenu()
        {
            if (trayMenu == null)
            {
                trayMenu = new ContextMenuStrip();
                trayMenu.Opening += (s, e) =>
                {
                    if (revealMenuItem != null && line != null)
                    {
                        revealMenuItem.Text = Loc.KeepDown + "   Ctrl+Alt+T";
                        revealMenuItem.Checked = line.IsKeptDown;
                    }
                    if (clearMenuItem != null && store != null)
                        clearMenuItem.Enabled = store.Items.Count > 0;
                };
            }

            var menu = trayMenu;
            menu.Items.Clear();
            menu.ShowImageMargin = true;

            revealMenuItem = new ToolStripMenuItem(Loc.KeepDown + "   Ctrl+Alt+T")
            {
                Checked = line != null && line.IsKeptDown,
                CheckOnClick = false,
            };
            revealMenuItem.Click += (s, e) => line.ToggleReveal();
            menu.Items.Add(revealMenuItem);
            menu.Items.Add(Item(Loc.Search + "   Ctrl+Alt+F", () => line.FocusSearch()));
            menu.Items.Add(Item(Loc.NewNoteMenu, () => line.AddNote()));
            clearMenuItem = Item(Loc.ClearLine, () => line.ClearAll());
            clearMenuItem.Enabled = store != null && store.Items.Count > 0;
            menu.Items.Add(clearMenuItem);
            menu.Items.Add(new ToolStripSeparator());

            var hang = Item(Loc.HangCopied, null);
            hang.DropDownItems.Add(Check(Loc.Images, Settings.ClipboardImages, v => { Settings.ClipboardImages = v; }));
            hang.DropDownItems.Add(Check(Loc.Text, Settings.ClipboardText, v => { Settings.ClipboardText = v; }));
            hang.DropDownItems.Add(Check(Loc.Links, Settings.ClipboardLinks, v => { Settings.ClipboardLinks = v; }));
            menu.Items.Add(hang);

            var keep = Item(Loc.KeepOnLine, null);
            keep.DropDownItems.Add(Radio(Loc.AsManyAsFit, Settings.KeepOnLine == 0, () => { Settings.KeepOnLine = 0; RebuildTrayMenu(); }));
            keep.DropDownItems.Add(Radio("25", Settings.KeepOnLine == 25, () => { Settings.KeepOnLine = 25; RebuildTrayMenu(); }));
            keep.DropDownItems.Add(Radio("50", Settings.KeepOnLine == 50, () => { Settings.KeepOnLine = 50; RebuildTrayMenu(); }));
            keep.DropDownItems.Add(Radio("100", Settings.KeepOnLine == 100, () => { Settings.KeepOnLine = 100; RebuildTrayMenu(); }));
            menu.Items.Add(keep);

            var size = Item(Loc.Size, null);
            size.DropDownItems.Add(Radio(Loc.Small, Settings.LineSize == "small", () => SetSize("small")));
            size.DropDownItems.Add(Radio(Loc.Medium, Settings.LineSize == "medium", () => SetSize("medium")));
            size.DropDownItems.Add(Radio(Loc.Large, Settings.LineSize == "large", () => SetSize("large")));
            menu.Items.Add(size);

            var lang = Item(Loc.Language, null);
            var curLang = Settings.Language;
            lang.DropDownItems.Add(Radio(Loc.FollowSystem, curLang.Equals("auto", StringComparison.OrdinalIgnoreCase), () => SetLanguage("auto")));
            lang.DropDownItems.Add(new ToolStripSeparator());
            foreach (var code in Loc.SupportedCodes)
            {
                var c = code;
                lang.DropDownItems.Add(Radio(Loc.NativeName(c), curLang.Equals(c, StringComparison.OrdinalIgnoreCase), () => SetLanguage(c)));
            }
            menu.Items.Add(lang);

            menu.Items.Add(Check(Loc.Sound, Settings.SoundOn, v => Settings.SoundOn = v));
            menu.Items.Add(Check(Loc.Startup, Settings.StartWithWindows, v => Settings.StartWithWindows = v));
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(Item(Loc.ScreenshotFolderMenu + "  (" + ShortPath(shots.Folder) + ")", ChooseFolder));

            // A second capture tool keeps its own folder; the line can watch those too.
            var watch = Item(Loc.WatchFolders, null);
            var folders = shots.Folders;
            for (int i = 0; i < folders.Count; i++)
            {
                var path = folders[i];
                if (i == 0)
                {
                    var main = Item(ShortPath(path), null);
                    main.Enabled = false;
                    watch.DropDownItems.Add(main);
                    continue;
                }
                watch.DropDownItems.Add(Item(ShortPath(path) + "   " + Loc.StopWatching, () => { shots.RemoveFolder(path); RebuildTrayMenu(); }));
            }
            if (folders.Count <= ScreenshotWatcher.MaxExtraFolders)
                watch.DropDownItems.Add(Item(Loc.AddFolder, StartWatchLine));
            menu.Items.Add(watch);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(Item(Loc.Quit, QuitApp));
        }

        void SetLanguage(string code)
        {
            Settings.Language = code;
            Loc.Apply(code);
            if (line != null) line.RefreshLanguage();
            RebuildTrayMenu();
        }

        static string ShortPath(string path)
        {
            if (string.IsNullOrEmpty(path)) return "—";
            var name = Path.GetFileName(path.TrimEnd(Path.DirectorySeparatorChar));
            return string.IsNullOrEmpty(name) ? path : name;
        }

        void SetSize(string size)
        {
            Settings.LineSize = size;
            line.RefreshWatchers();
            RebuildTrayMenu();
        }

        void ChooseFolder()
        {
            using (var dlg = new FolderBrowserDialog())
            {
                dlg.Description = Loc.PickScreenshotFolder;
                dlg.SelectedPath = shots.Folder ?? "";
                dlg.ShowNewFolderButton = true;
                if (dlg.ShowDialog() == DialogResult.OK)
                {
                    Settings.ScreenshotFolder = dlg.SelectedPath;
                    shots.Restart();
                    RebuildTrayMenu();
                }
            }
        }

        /// <summary>Opens the tray menu where asked (from the tray icon, corner button, or Ctrl+Alt+M).</summary>
        void ShowTrayMenu(System.Windows.Point at)
        {
            try
            {
                if (trayMenu == null) RebuildTrayMenu();
                var menu = trayMenu;
                Trace("menu asked at " + at.X + "," + at.Y + " items=" + (menu != null ? menu.Items.Count : -1));
                if (menu == null) return;

                if (mainHwnd != IntPtr.Zero) Native.SetForegroundWindow(mainHwnd);

                int x = (int)Math.Round(at.X);
                int y = (int)Math.Round(at.Y);
                var screen = System.Windows.Forms.Screen.FromPoint(new System.Drawing.Point(x, y));
                var area = screen.WorkingArea;
                var pref = menu.GetPreferredSize(System.Drawing.Size.Empty);
                int mw = Math.Max(menu.Width, pref.Width);
                int mh = Math.Max(menu.Height, pref.Height);
                if (x + mw > area.Right) x = Math.Max(area.Left, area.Right - mw);
                if (y + mh > area.Bottom) y = Math.Max(area.Top, area.Bottom - mh);
                if (x < area.Left) x = area.Left;
                if (y < area.Top) y = area.Top;
                menu.Show(new System.Drawing.Point(x, y));
                Trace("menu shown at " + x + "," + y + " visible=" + menu.Visible + " size=" + menu.Width + "x" + menu.Height);
            }
            catch (Exception ex) { Trace("menu failed: " + ex.GetType().Name + " " + ex.Message); }
        }

        static ToolStripMenuItem Item(string text, Action action)
        {
            var item = new ToolStripMenuItem(text);
            if (action != null) item.Click += (s, e) => action();
            return item;
        }

        static ToolStripMenuItem Check(string text, bool isChecked, Action<bool> set)
        {
            var item = new ToolStripMenuItem(text) { Checked = isChecked, CheckOnClick = false };
            item.Click += (s, e) => { item.Checked = !item.Checked; set(item.Checked); };
            return item;
        }

        static ToolStripMenuItem Radio(string text, bool isChecked, Action onPick)
        {
            var item = new ToolStripMenuItem(text) { Checked = isChecked, CheckOnClick = false };
            item.Click += (s, e) => { if (onPick != null) onPick(); };
            return item;
        }

        void QuitApp()
        {
            quitting = true;
            try
            {
                if (activateEvent != null) { activateEvent.Set(); }
                shots.Dispose();
                RemoveTrayIcon();
                if (trayMenu != null) trayMenu.Dispose();
                if (mainHwnd != IntPtr.Zero)
                {
                    SetArrowHotkeys(false);
                    Native.UnregisterHotKey(mainHwnd, HotkeyToggle);
                    Native.UnregisterHotKey(mainHwnd, HotkeySearch);
                    Native.UnregisterHotKey(mainHwnd, HotkeyUndo);
                    Native.UnregisterHotKey(mainHwnd, HotkeyMenu);
                    Native.RemoveClipboardFormatListener(mainHwnd);
                }
            }
            catch { }
            Shutdown();
        }

        // ---- icon ------------------------------------------------------------

        static IntPtr LoadTrayHIcon()
        {
            int cx = Native.GetSystemMetrics(Native.SM_CXSMICON);
            int cy = Native.GetSystemMetrics(Native.SM_CYSMICON);
            int size = Math.Max(16, Math.Min(64, Math.Max(cx, cy)));
            bool darkTaskbar = Theme.IsTaskbarDark;

            using (var bmp = RenderMonoTrayBitmap(size, darkTaskbar))
            {
                return bmp.GetHicon();
            }
        }

        /// <summary>
        /// Renders a crisp Windows 11-style monochrome line-art tray icon (a curved clothesline
        /// with a clothespin and a hanging photo card outline) that adapts automatically to dark
        /// and light taskbar themes.
        /// </summary>
        internal static Bitmap RenderMonoTrayBitmap(int size, bool darkTaskbar)
        {
            var bmp = new Bitmap(size, size, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.HighQuality;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.Clear(Color.Transparent);

                float s = size / 20f;
                float sw = Math.Max(1.3f, 1.55f * s);
                Color fg = darkTaskbar ? Color.FromArgb(250, 248, 249, 250) : Color.FromArgb(245, 24, 24, 27);

                using (var pen = new Pen(fg, sw) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
                using (var pegPen = new Pen(fg, sw * 1.25f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                using (var innerPen = new Pen(fg, Math.Max(1.1f, sw * 0.85f)) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
                {
                    // 1. Curved clothesline wire spanning across the upper area
                    g.DrawBezier(pen,
                        1.1f * s, 4.2f * s,
                        6.2f * s, 6.4f * s,
                        13.8f * s, 6.4f * s,
                        18.9f * s, 4.2f * s);

                    // 2. Crisp small clothespin gripping the wire at center
                    g.DrawLine(pegPen, 10.0f * s, 2.4f * s, 10.0f * s, 7.6f * s);

                    // 3. Rounded photo card outline hanging from the clothespin
                    var card = new RectangleF(4.0f * s, 7.4f * s, 12.0f * s, 10.2f * s);
                    using (var cardPath = RoundRectF(card, 2.2f * s))
                        g.DrawPath(pen, cardPath);

                    // 4. Minimalist single-stroke mountain wave inside the card
                    var wave = new[]
                    {
                        new PointF(6.3f * s, 14.8f * s),
                        new PointF(8.8f * s, 11.7f * s),
                        new PointF(11.1f * s, 14.1f * s),
                        new PointF(12.6f * s, 12.6f * s),
                        new PointF(13.9f * s, 14.8f * s),
                    };
                    g.DrawLines(innerPen, wave);
                }
            }
            return bmp;
        }

        static GraphicsPath RoundRectF(RectangleF r, float radius)
        {
            var path = new GraphicsPath();
            float d = Math.Min(radius * 2f, Math.Min(r.Width, r.Height));
            path.AddArc(r.X, r.Y, d, d, 180, 90);
            path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }
    }
}
