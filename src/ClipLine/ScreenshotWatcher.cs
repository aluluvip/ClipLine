using System;
using System.Collections.Generic;
using System.IO;
using System.Windows.Threading;

namespace ClipLine
{
    /// <summary>
    /// Watches the folder screenshots land in and hangs each new one. A second capture tool
    /// keeps its own folder, so up to three more can be watched as well: a screenshot saved
    /// anywhere the line is looking still lands on the line.
    /// </summary>
    public class ScreenshotWatcher : IDisposable
    {
        readonly LineStore store;
        readonly DispatcherTimer timer;
        readonly List<FileSystemWatcher> watchers = new List<FileSystemWatcher>();
        readonly List<string> folders = new List<string>();
        readonly HashSet<string> known = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        readonly Dictionary<string, DateTime> pending = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);

        public event Action<LineItem> Hung;

        /// <summary>Like the macOS build: enough for another screenshot app, few enough to leave room.</summary>
        public const int MaxExtraFolders = 3;

        public ScreenshotWatcher(LineStore store)
        {
            this.store = store;
            timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(700) };
            timer.Tick += (s, e) => FlushPending();
            timer.Start();
        }

        /// <summary>The first folder watched, the one the tray menu calls "the screenshots folder".</summary>
        public string Folder { get { return folders.Count > 0 ? folders[0] : null; } }

        public List<string> Folders { get { return new List<string>(folders); } }

        /// <summary>Windows' own screenshot folder: the one in Pictures, or the Desktop if it was moved there.</summary>
        public static string DefaultFolder()
        {
            var configured = Settings.ScreenshotFolder;
            if (!string.IsNullOrEmpty(configured) && Directory.Exists(configured)) return configured;

            try
            {
                var pictures = Environment.GetFolderPath(Environment.SpecialFolder.MyPictures);
                if (!string.IsNullOrEmpty(pictures))
                {
                    var shots = Path.Combine(pictures, "Screenshots");
                    if (Directory.Exists(shots)) return shots;
                }
                var desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
                if (!string.IsNullOrEmpty(desktop)) return desktop;
            }
            catch { }
            return null;
        }

        /// <summary>Every folder the line should be watching right now, the main one first.</summary>
        public static List<string> WatchList()
        {
            var list = new List<string>();
            var main = DefaultFolder();
            if (!string.IsNullOrEmpty(main) && Directory.Exists(main)) list.Add(main);

            foreach (var extra in Settings.ExtraFolders)
            {
                if (list.Count > MaxExtraFolders) break;
                if (!Directory.Exists(extra)) continue;
                bool seen = false;
                foreach (var f in list)
                    if (string.Equals(f, extra, StringComparison.OrdinalIgnoreCase)) { seen = true; break; }
                if (!seen) list.Add(extra);
            }
            return list;
        }

        public void Start()
        {
            Stop();

            foreach (var folder in WatchList())
            {
                if (!Attach(folder)) continue;
                // Anything already there is old news; only new files get hung.
                try
                {
                    foreach (var f in Directory.GetFiles(folder))
                        if (LineStore.IsImage(f)) known.Add(f);
                }
                catch { }
            }
        }

        bool Attach(string folder)
        {
            try
            {
                var w = new FileSystemWatcher(folder)
                {
                    IncludeSubdirectories = false,
                    NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite | NotifyFilters.Size | NotifyFilters.CreationTime,
                    InternalBufferSize = 64 * 1024,
                };
                w.Created += OnFile;
                w.Changed += OnFile;
                w.Renamed += (s, e) => OnFile(s, e);
                w.EnableRaisingEvents = true;
                watchers.Add(w);
                folders.Add(folder);
                return true;
            }
            catch { return false; }
        }

        /// <summary>Start watching one more folder, and remember it across restarts.</summary>
        public bool AddFolder(string path)
        {
            if (string.IsNullOrEmpty(path) || !Directory.Exists(path)) return false;
            var extras = Settings.ExtraFolders;
            foreach (var f in extras)
                if (string.Equals(f, path, StringComparison.OrdinalIgnoreCase)) return true;
            if (extras.Count >= MaxExtraFolders) return false;
            extras.Add(path);
            Settings.ExtraFolders = extras;
            Start();
            return true;
        }

        /// <summary>Stop watching one of the extra folders.</summary>
        public void RemoveFolder(string path)
        {
            var extras = Settings.ExtraFolders;
            var kept = new List<string>();
            foreach (var f in extras)
                if (!string.Equals(f, path, StringComparison.OrdinalIgnoreCase)) kept.Add(f);
            Settings.ExtraFolders = kept;
            Start();
        }

        public void Restart() { Start(); }

        public void Stop()
        {
            foreach (var w in watchers)
            {
                try { w.EnableRaisingEvents = false; w.Dispose(); } catch { }
            }
            watchers.Clear();
            folders.Clear();
        }

        void OnFile(object sender, FileSystemEventArgs e)
        {
            try
            {
                var path = e != null && !string.IsNullOrEmpty(e.FullPath) ? e.FullPath : null;
                if (path == null || !LineStore.IsImage(path)) return;
                lock (pending) pending[path] = DateTime.Now;
            }
            catch { }
        }

        /// <summary>A screenshot is written in two steps; wait until the file stops growing.</summary>
        void FlushPending()
        {
            List<string> ready = null;
            lock (pending)
            {
                if (pending.Count == 0) return;
                var now = DateTime.Now;
                foreach (var kv in new List<KeyValuePair<string, DateTime>>(pending))
                {
                    if ((now - kv.Value).TotalMilliseconds < 650) continue;
                    if (ready == null) ready = new List<string>();
                    ready.Add(kv.Key);
                    pending.Remove(kv.Key);
                }
            }
            if (ready == null) return;

            foreach (var path in ready)
            {
                if (!File.Exists(path)) continue;
                if (known.Contains(path)) continue;
                if (!IsSettled(path)) { lock (pending) pending[path] = DateTime.Now; continue; }
                known.Add(path);

                var item = store.HangImageFile(path, false, true);
                if (item != null)
                {
                    Chime.Play();
                    var h = Hung;
                    if (h != null) h(item);
                }
            }
        }

        static bool IsSettled(string path)
        {
            try
            {
                var a = new FileInfo(path);
                long len = a.Length;
                System.Threading.Thread.Sleep(60);
                a.Refresh();
                return a.Length == len && len > 0;
            }
            catch { return false; }
        }

        public void Dispose() { Stop(); timer.Stop(); }
    }
}
