using System;
using System.Windows;
using System.Windows.Media;

namespace ClipLine
{
    /// <summary>
    /// The wire the cards hang from: a thin neutral parabolic cord spanning edge to edge,
    /// with a soft shadow and subtle top highlight so it reads cleanly on light and dark
    /// desktops alike, fading out at both ends.
    /// </summary>
    public class RopeView : FrameworkElement
    {
        public double Sag { get; set; }
        public double RopeTop { get; set; }

        public RopeView()
        {
            IsHitTestVisible = false;
            OpacityMask = new LinearGradientBrush(
                new GradientStopCollection
                {
                    new GradientStop(Color.FromArgb(0, 0, 0, 0), 0.0),
                    new GradientStop(Color.FromArgb(255, 0, 0, 0), 0.06),
                    new GradientStop(Color.FromArgb(255, 0, 0, 0), 0.94),
                    new GradientStop(Color.FromArgb(0, 0, 0, 0), 1.0),
                },
                new Point(0, 0),
                new Point(1, 0));
        }

        public static double YAt(double x, double width, double ropeTop, double sag)
        {
            if (width <= 1) return ropeTop;
            double f = x / width;                  // 0 .. 1
            return ropeTop + 4 * sag * f * (1 - f);
        }

        protected override void OnRender(DrawingContext dc)
        {
            double w = ActualWidth, h = ActualHeight;
            if (w <= 1 || h <= 1) return;

            var geo = new StreamGeometry();
            using (var ctx = geo.Open())
            {
                ctx.BeginFigure(new Point(-20, RopeTop), false, false);
                int steps = Math.Max(24, (int)(w / 16));
                for (int i = 0; i <= steps; i++)
                {
                    double x = w * i / steps;
                    ctx.LineTo(new Point(x, YAt(x, w, RopeTop, Sag)), true, false);
                }
                ctx.LineTo(new Point(w + 20, RopeTop), true, false);
            }
            geo.Freeze();

            // Soft drop shadow underneath so the cord reads over bright windows
            dc.PushTransform(new TranslateTransform(0, 1.5));
            dc.DrawGeometry(null, new Pen(new SolidColorBrush(Color.FromArgb(62, 0, 0, 0)), 2.4), geo);
            dc.Pop();

            // Neutral mid-gray cord
            dc.DrawGeometry(null, new Pen(new SolidColorBrush(Color.FromRgb(140, 143, 152)), 1.45), geo);

            // Faint specular top highlight so the cord reads over dark windows
            dc.PushTransform(new TranslateTransform(0, -0.45));
            dc.DrawGeometry(null, new Pen(new SolidColorBrush(Color.FromArgb(145, 255, 255, 255)), 0.55), geo);
            dc.Pop();
        }
    }
}
