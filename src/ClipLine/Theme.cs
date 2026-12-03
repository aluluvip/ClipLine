using System;
using System.Windows.Media;
using Microsoft.Win32;

namespace ClipLine
{
    /// <summary>Two palettes, picked by whether Windows is in light or dark mode.</summary>
    public static class Theme
    {
        static bool? dark;
        static bool? taskbarDark;

        public static bool IsDark
        {
            get
            {
                if (dark.HasValue) return dark.Value;
                var forced = Environment.GetEnvironmentVariable("CLIPLINE_THEME");
                if (string.Equals(forced, "dark", StringComparison.OrdinalIgnoreCase)) { dark = true; return true; }
                if (string.Equals(forced, "light", StringComparison.OrdinalIgnoreCase)) { dark = false; return false; }
                try
                {
                    using (var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"))
                    {
                        var v = key != null ? key.GetValue("AppsUseLightTheme") : null;
                        dark = v is int && (int)v == 0;
                    }
                }
                catch { dark = false; }
                return dark.Value;
            }
        }

        /// <summary>
        /// Windows 10/11 taskbar theme (SystemUsesLightTheme), which can differ from app theme
        /// (e.g. dark taskbar with light apps). Used so the monochrome tray icon always matches
        /// native system tray icons.
        /// </summary>
        public static bool IsTaskbarDark
        {
            get
            {
                if (taskbarDark.HasValue) return taskbarDark.Value;
                var forced = Environment.GetEnvironmentVariable("CLIPLINE_THEME");
                if (string.Equals(forced, "dark", StringComparison.OrdinalIgnoreCase)) { taskbarDark = true; return true; }
                if (string.Equals(forced, "light", StringComparison.OrdinalIgnoreCase)) { taskbarDark = false; return false; }
                try
                {
                    using (var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"))
                    {
                        var v = key != null ? key.GetValue("SystemUsesLightTheme") : null;
                        if (v is int) { taskbarDark = ((int)v == 0); return taskbarDark.Value; }
                    }
                }
                catch { }
                taskbarDark = IsDark;
                return taskbarDark.Value;
            }
        }

        public static void Forget() { dark = null; taskbarDark = null; }

        public static Color PanelTop { get { return IsDark ? C(0x25, 0x24, 0x2D) : C(0xEF, 0xF1, 0xFC); } }
        public static Color PanelBottom { get { return IsDark ? C(0x2C, 0x25, 0x2A) : C(0xFC, 0xEF, 0xF3); } }
        public static Color PanelEdge { get { return IsDark ? C(0x3A, 0x39, 0x45) : C(0xFF, 0xFF, 0xFF); } }
        public static Color Text { get { return IsDark ? C(0xF3, 0xF3, 0xF6) : C(0x26, 0x26, 0x2E); } }
        public static Color Muted { get { return IsDark ? C(0x9E, 0xA2, 0xB2) : C(0x6E, 0x6E, 0x7E); } }
        public static Color Rope { get { return IsDark ? C(0x6C, 0x72, 0x84) : C(0x9C, 0xA2, 0xB0); } }
        public static Color Accent { get { return C(0x8B, 0x5C, 0xF6); } }
        public static Color Field { get { return IsDark ? C(0x3A, 0x39, 0x45) : C(0xFF, 0xFF, 0xFF); } }

        static Color C(byte r, byte g, byte b) { return Color.FromRgb(r, g, b); }

        public static SolidColorBrush Brush(Color c) { var b = new SolidColorBrush(c); b.Freeze(); return b; }
    }
}
