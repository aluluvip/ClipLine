using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace ClipLine
{
    /// <summary>Small key=value store in %LOCALAPPDATA%\ClipLine\settings.ini.</summary>
    public static class Settings
    {
        /// <summary>
        /// Where the line keeps its things. A CLIPLINE_HOME environment variable wins (handy for
        /// testing and for keeping several lines apart); otherwise a "ClipLine.portable" file next
        /// to the exe makes the app keep everything in a "data" folder beside itself; otherwise
        /// %LOCALAPPDATA%\ClipLine.
        /// </summary>
        public static readonly string Root = ResolveRoot();

        static string ResolveRoot()
        {
            var candidates = new List<string>();
            try
            {
                var custom = Environment.GetEnvironmentVariable("CLIPLINE_HOME");
                if (!string.IsNullOrWhiteSpace(custom)) candidates.Add(Path.GetFullPath(custom));
            }
            catch { }

            string exeDir = null;
            try { exeDir = Path.GetDirectoryName(System.Reflection.Assembly.GetExecutingAssembly().Location); }
            catch { }

            if (!string.IsNullOrEmpty(exeDir) && File.Exists(Path.Combine(exeDir, "ClipLine.portable")))
                candidates.Add(Path.Combine(exeDir, "data"));

            try
            {
                var localApp = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                if (!string.IsNullOrEmpty(localApp))
                {
                    candidates.Add(Path.Combine(localApp, "ClipLine"));
                    // If the exe is launched from a Low-Integrity folder, AppData\Local is
                    // read-only (UnauthorizedAccessException) while AppData\LocalLow is writable.
                    var parent = Path.GetDirectoryName(localApp.TrimEnd('\\', '/'));
                    if (!string.IsNullOrEmpty(parent))
                    {
                        var localLow = Path.Combine(parent, "LocalLow");
                        if (Directory.Exists(localLow)) candidates.Add(Path.Combine(localLow, "ClipLine"));
                    }
                }
            }
            catch { }

            if (!string.IsNullOrEmpty(exeDir)) candidates.Add(Path.Combine(exeDir, "data"));
            try { candidates.Add(Path.Combine(Path.GetTempPath(), "ClipLine")); } catch { }

            foreach (var dir in candidates)
            {
                if (CanWrite(dir)) return dir;
            }
            return candidates.Count > 0 ? candidates[0] : Path.Combine(Path.GetTempPath(), "ClipLine");
        }

        static bool CanWrite(string dir)
        {
            try
            {
                Directory.CreateDirectory(dir);
                var probe = Path.Combine(dir, ".w-" + Guid.NewGuid().ToString("N").Substring(0, 8) + ".tmp");
                File.WriteAllText(probe, "1");
                File.Delete(probe);
                return true;
            }
            catch { return false; }
        }

        public static readonly string ImagesDir = Path.Combine(Root, "images");
        public static readonly string NotesDir = Path.Combine(Root, "notes");

        /// <summary>
        /// Where pictures go when they come off the line. They sit here for a few days so
        /// Undo can put them back; anything older is cleaned up on the next start.
        /// </summary>
        public static readonly string TrashDir = Path.Combine(Root, "trash");
        static readonly string FilePath = Path.Combine(Root, "settings.ini");

        static readonly Dictionary<string, string> Values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        static bool loaded;

        public static void Load()
        {
            if (loaded) return;
            loaded = true;
            try
            {
                Directory.CreateDirectory(Root);
                Directory.CreateDirectory(ImagesDir);
                Directory.CreateDirectory(NotesDir);
                if (File.Exists(FilePath))
                {
                    foreach (var line in File.ReadAllLines(FilePath, Encoding.UTF8))
                    {
                        int eq = line.IndexOf('=');
                        if (eq <= 0) continue;
                        Values[line.Substring(0, eq).Trim()] = line.Substring(eq + 1).Trim();
                    }
                }
            }
            catch { /* a broken settings file must never stop the app */ }
        }

        public static void Save()
        {
            try
            {
                Directory.CreateDirectory(Root);
                var sb = new StringBuilder();
                foreach (var kv in Values) sb.Append(kv.Key).Append('=').Append(kv.Value).Append('\n');
                File.WriteAllText(FilePath, sb.ToString(), new UTF8Encoding(false));
            }
            catch { }
        }

        public static string Get(string key, string fallback)
        {
            Load();
            string v;
            return Values.TryGetValue(key, out v) ? v : fallback;
        }

        public static void Set(string key, string value)
        {
            Load();
            Values[key] = value ?? "";
            Save();
        }

        public static bool GetBool(string key, bool fallback)
        {
            var v = Get(key, fallback ? "1" : "0");
            return v == "1" || v.Equals("true", StringComparison.OrdinalIgnoreCase);
        }

        public static void SetBool(string key, bool value) { Set(key, value ? "1" : "0"); }

        public static int GetInt(string key, int fallback)
        {
            int n;
            return int.TryParse(Get(key, ""), NumberStyles.Integer, CultureInfo.InvariantCulture, out n) ? n : fallback;
        }

        public static void SetInt(string key, int value) { Set(key, value.ToString(CultureInfo.InvariantCulture)); }

        // ---- the switches the tray menu flips ---------------------------------

        public static bool ClipboardImages
        {
            get { return GetBool("clipboardImages", false); }
            set { SetBool("clipboardImages", value); }
        }

        public static bool ClipboardText
        {
            get { return GetBool("clipboardText", false); }
            set { SetBool("clipboardText", value); }
        }

        public static bool ClipboardLinks
        {
            get { return GetBool("clipboardLinks", false); }
            set { SetBool("clipboardLinks", value); }
        }

        public static bool ClipboardAny { get { return ClipboardImages || ClipboardText || ClipboardLinks; } }

        /// <summary>How many photos the line keeps; 0 means as many as fit across the screen.</summary>
        public static int KeepOnLine
        {
            get { var n = GetInt("keepOnLine", 0); return n == 25 || n == 50 || n == 100 ? n : 0; }
            set { SetInt("keepOnLine", value); }
        }

        public static string LineSize
        {
            get { var s = Get("lineSize", "medium"); return s == "small" || s == "large" ? s : "medium"; }
            set { Set("lineSize", value); }
        }

        /// <summary>UI language: "auto" (follow Windows) or one of zh-CN, zh-TW, en, ja, ko, es, fr, de.</summary>
        public static string Language
        {
            get { var s = Get("language", "auto"); return string.IsNullOrEmpty(s) ? "auto" : s; }
            set { Set("language", string.IsNullOrEmpty(value) ? "auto" : value); }
        }

        public static bool SoundOn
        {
            get { return GetBool("soundOn", true); }
            set { SetBool("soundOn", value); }
        }

        public static bool StartWithWindows
        {
            get { return Startup.IsEnabled(); }
            set { Startup.Set(value); }
        }

        /// <summary>The folder new screenshots land in. Empty means Windows' own.</summary>
        public static string ScreenshotFolder
        {
            get { return Get("screenshotFolder", ""); }
            set { Set("screenshotFolder", value); }
        }

        /// <summary>
        /// Other folders to watch as well, for a second capture tool or an export folder.
        /// Up to three, like the macOS build, so screenshots still have room on the line.
        /// </summary>
        public static List<string> ExtraFolders
        {
            get
            {
                var list = new List<string>();
                foreach (var part in Get("extraFolders", "").Split('|'))
                {
                    var p = part.Trim();
                    if (p.Length == 0) continue;
                    bool seen = false;
                    foreach (var q in list)
                        if (string.Equals(q, p, StringComparison.OrdinalIgnoreCase)) { seen = true; break; }
                    if (!seen) list.Add(p);
                }
                return list;
            }
            set { Set("extraFolders", string.Join("|", value.ToArray())); }
        }

        /// <summary>
        /// True once the "Hang what you copy too?" offer has been shown. Without it every
        /// clipboard switch stays off and copying something does nothing at all.
        /// </summary>
        public static bool CopyingOffered
        {
            get { return GetBool("copyingOffered", false); }
            set { SetBool("copyingOffered", value); }
        }

        /// <summary>True once the line has been shown by itself on the very first start.</summary>
        public static bool Welcomed
        {
            get { return GetBool("welcomed", false); }
            set { SetBool("welcomed", value); }
        }
    }
}
