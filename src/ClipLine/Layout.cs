using System;

namespace ClipLine
{
    /// <summary>The numbers the whole line is built from (macOS LineView.Layout, scaled for Windows).</summary>
    public static class Layout
    {
        public static double Scale(string size)
        {
            switch (size)
            {
                case "small": return 0.82;
                case "large": return 1.24;
                default: return 1.0;
            }
        }

        public static double CardWidth(double s) { return Math.Round(150 * s); }
        public static double PhotoHeight(double s) { return Math.Round(104 * s); }
        public static double FrameInset { get { return 4; } }
        public static double PinHeight { get { return 20; } }
        public static double CardHeight(double s) { return PhotoHeight(s) + 24; }
        public static double Spacing(double s) { return CardWidth(s) + 24; }
        public static double RopeTop { get { return 12; } }
        public static double BarHeight(double s) { return PhotoHeight(s) + 78; }
        public static double Sag(double width) { return Math.Min(30, width * 0.018); }
    }
}
