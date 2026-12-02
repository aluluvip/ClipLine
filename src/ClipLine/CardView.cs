using System;
using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace ClipLine
{
    /// <summary>
    /// One thing pegged to the line: a clothespin, a crisp frame, and what is inside it.
    /// Pivots from its clothespin with spring-pendulum physics so it drops in, sways in the
    /// breeze, and reacts naturally when brushed or clicked.
    /// </summary>
    public class CardView : FrameworkElement
    {
        public LineItem Item { get; private set; }

        public static double PinSpace { get { return 22; } }

        double scale = 1;
        bool hover;
        bool pressed;
        double copiedFor;

        // Pendulum & spring animation state
        readonly RotateTransform rotateTransform;
        readonly ScaleTransform scaleTransform;
        readonly TranslateTransform dropTransform;

        double swingAngle;
        double swingVelocity;
        double dropOffset;
        double dropVelocity;
        double currentScale = 1.0;
        double scaleVelocity;
        readonly double breezePhase;
        readonly double breezeFreq;

        static readonly Typeface UiFace = new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);

        public bool Selected { get; set; }
        public double ScaleFactor { get { return scale; } }

        public CardView(LineItem item, double scale)
        {
            Item = item;
            this.scale = scale;
            Width = Layout.CardWidth(scale);
            Height = PinSpace + Layout.CardHeight(scale);
            SnapsToDevicePixels = true;

            // Anchor right where the clothespin grips the wire.
            double pivotY = 9.0;
            RenderTransformOrigin = new Point(0.5, pivotY / Height);

            scaleTransform = new ScaleTransform(1, 1);
            rotateTransform = new RotateTransform(item.Tilt);
            dropTransform = new TranslateTransform(0, 0);

            var group = new TransformGroup();
            group.Children.Add(scaleTransform);
            group.Children.Add(rotateTransform);
            group.Children.Add(dropTransform);
            RenderTransform = group;

            // Deterministic per-card ambient breeze phase & frequency so cards never move in lockstep.
            int h = 17;
            foreach (char c in (item.Id ?? "")) h = (h * 31 + c) & 0x7fffffff;
            breezePhase = (h % 628) / 100.0;
            breezeFreq = 1.35 + ((h / 7) % 100) / 120.0; // ~1.35..2.18 rad/s

            Cursor = Cursors.Hand;
            ToolTip = TipText();
            System.Windows.Controls.ToolTipService.SetInitialShowDelay(this, 700);
        }

        string TipText()
        {
            switch (Item.Kind)
            {
                case ItemKind.Note:
                    var t = Item.Text ?? "";
                    if (t.Length > 240) t = t.Substring(0, 240) + "…";
                    return t;
                case ItemKind.Link:
                    return Item.Text + "\n" + Item.Path;
                default:
                    return Item.FileName ?? "";
            }
        }

        public double CardWidth { get { return Layout.CardWidth(scale); } }
        public double CardHeight { get { return Layout.CardHeight(scale); } }

        public Rect CardRect { get { return new Rect(0, PinSpace, Width, Layout.CardHeight(scale)); } }

        public Rect CloseButtonRect
        {
            get
            {
                double d = 18 * scale;
                var card = CardRect;
                return new Rect(card.Left + 4 * scale, card.Top + 4 * scale, d, d);
            }
        }

        protected override HitTestResult HitTestCore(PointHitTestParameters p)
        {
            return CardRect.Contains(p.HitPoint)
                ? new PointHitTestResult(this, p.HitPoint)
                : null;
        }

        /// <summary>Drop-in + lively pendulum swing when a brand-new item lands on the rope.</summary>
        public void StartArrive()
        {
            dropOffset = -44;
            dropVelocity = 0;
            swingAngle = 15.0;
            swingVelocity = 22.0;
            ApplyTransforms(0);
        }

        /// <summary>Gives the hanging card a physical impulse (breeze, brush-past, click, scroll).</summary>
        public void Nudge(double velocityDegPerSec, double angleBumpDeg = 0)
        {
            swingVelocity += velocityDegPerSec;
            swingAngle += angleBumpDeg;
            if (swingAngle > 24) swingAngle = 24;
            if (swingAngle < -24) swingAngle = -24;
            if (swingVelocity > 180) swingVelocity = 180;
            if (swingVelocity < -180) swingVelocity = -180;
        }

        public void SetHover(bool on, double brushDir = 0)
        {
            if (hover == on) return;
            hover = on;
            if (on && Math.Abs(brushDir) > 0.01)
                Nudge(brushDir * 44.0, brushDir * 2.0);
            InvalidateVisual();
        }

        public void SetPressed(bool on)
        {
            if (pressed == on) return;
            pressed = on;
        }

        public void FlashCopied()
        {
            copiedFor = 1.25;
            Nudge(36.0, 2.4);
            InvalidateVisual();
        }

        /// <summary>Advances pendulum, drop, scale, ambient sway, and copied-pill fade by dt seconds.</summary>
        public void StepPhysics(double dt, double elapsedSeconds)
        {
            if (dt <= 0) return;
            if (dt > 0.04) dt = 0.04;

            // Underdamped harmonic pendulum (like macOS stiffness ~44, damping ~2.3).
            const double kSwing = 44.0;
            const double cSwing = 2.25;
            double sAcc = -kSwing * swingAngle - cSwing * swingVelocity;
            swingVelocity += sAcc * dt;
            swingAngle += swingVelocity * dt;
            if (Math.Abs(swingAngle) < 0.008 && Math.Abs(swingVelocity) < 0.02)
            {
                swingAngle = 0;
                swingVelocity = 0;
            }

            // Spring drop-in from above
            if (dropOffset != 0 || dropVelocity != 0)
            {
                double dAcc = -190.0 * dropOffset - 19.5 * dropVelocity;
                dropVelocity += dAcc * dt;
                dropOffset += dropVelocity * dt;
                if (Math.Abs(dropOffset) < 0.05 && Math.Abs(dropVelocity) < 0.2)
                {
                    dropOffset = 0;
                    dropVelocity = 0;
                }
            }

            // Tactile hover/press scale spring
            double targetScale = pressed ? 0.945 : (hover ? 1.04 : 1.0);
            if (Math.Abs(targetScale - currentScale) > 0.0005 || Math.Abs(scaleVelocity) > 0.001)
            {
                double scAcc = 280.0 * (targetScale - currentScale) - 22.0 * scaleVelocity;
                scaleVelocity += scAcc * dt;
                currentScale += scaleVelocity * dt;
            }
            else
            {
                currentScale = targetScale;
                scaleVelocity = 0;
            }

            // Gentle continuous micro-breeze so hung cards always breathe softly on the wire
            double ambient = Math.Sin(elapsedSeconds * breezeFreq + breezePhase) * 0.85
                           + Math.Sin(elapsedSeconds * breezeFreq * 0.47 + breezePhase * 1.7) * 0.45;

            ApplyTransforms(ambient);

            if (copiedFor > 0)
            {
                copiedFor -= dt;
                if (copiedFor < 0) copiedFor = 0;
                InvalidateVisual();
            }
        }

        void ApplyTransforms(double ambientDeg)
        {
            rotateTransform.Angle = Item.Tilt + swingAngle + ambientDeg;
            scaleTransform.ScaleX = currentScale;
            scaleTransform.ScaleY = currentScale;
            dropTransform.Y = dropOffset;
        }

        // ---- drawing ------------------------------------------------------

        protected override void OnRender(DrawingContext dc)
        {
            var card = CardRect;
            double r = 15 * Math.Max(0.8, scale);

            // Soft layered shadow so floating cards read crisply over any desktop window.
            int rings = hover ? 6 : 5;
            for (int i = rings; i >= 1; i--)
            {
                double grow = i * (hover ? 2.4 : 2.0) * scale;
                var ring = Rect.Inflate(card, grow, grow);
                ring.Offset(0, (hover ? 3.8 : 2.8) * scale);
                byte a = (byte)((hover ? 11 : 9) + (rings + 1 - i) * 4);
                dc.DrawRoundedRectangle(new SolidColorBrush(Color.FromArgb(a, 14, 14, 24)), null, ring, r + grow, r + grow);
            }

            // Frosted crisp white/glass frame
            dc.DrawRoundedRectangle(new SolidColorBrush(Color.FromArgb(245, 255, 255, 255)), null, card, r, r);

            var inner = Rect.Inflate(card, -Layout.FrameInset, -Layout.FrameInset);
            double ir = Math.Max(2, r - 3);
            switch (Item.Kind)
            {
                case ItemKind.Photo: DrawPhoto(dc, inner, ir); break;
                case ItemKind.Note: DrawNote(dc, inner, ir); break;
                default: DrawLink(dc, inner, ir); break;
            }

            dc.DrawRoundedRectangle(null, new Pen(new SolidColorBrush(Color.FromArgb(36, 0, 0, 0)), 0.8), card, r, r);

            if (Selected)
            {
                var ring = Rect.Inflate(card, 2.5, 2.5);
                dc.DrawRoundedRectangle(null, new Pen(new SolidColorBrush(Color.FromRgb(0x8B, 0x5C, 0xF6)), 2.5), ring, r + 2, r + 2);
            }

            DrawPin(dc, card);
            if (Item.Pinned) DrawPinnedDot(dc, card);
            if (hover) DrawCloseButton(dc, card);
            if (copiedFor > 0) DrawCopiedCapsule(dc, card);
        }

        void DrawPhoto(DrawingContext dc, Rect inner, double r)
        {
            var img = Item.Thumbnail;
            if (img == null)
            {
                dc.DrawRoundedRectangle(new SolidColorBrush(Color.FromRgb(0xEC, 0xEC, 0xF2)), null, inner, r, r);
                var t = Text(Item.FileMissing ? Loc.MissingFile : "…", 11 * scale, Brushes.Gray);
                dc.DrawText(t, new Point(inner.X + (inner.Width - t.Width) / 2, inner.Y + (inner.Height - t.Height) / 2));
                return;
            }

            double sw = img.PixelWidth, sh = img.PixelHeight;
            double target = inner.Width / inner.Height;
            Rect rel;
            if (sw / sh > target)
            {
                double w = sh * target;
                rel = new Rect(((sw - w) / 2) / sw, 0, w / sw, 1);
            }
            else
            {
                double h = sw / target;
                rel = new Rect(0, ((sh - h) / 2) / sh, 1, h / sh);
            }

            var brush = new ImageBrush(img)
            {
                Stretch = Stretch.Fill,
                ViewboxUnits = BrushMappingMode.RelativeToBoundingBox,
                Viewbox = rel,
            };
            dc.DrawRoundedRectangle(brush, null, inner, r, r);
        }

        void DrawNote(DrawingContext dc, Rect inner, double r)
        {
            dc.PushClip(new RectangleGeometry(inner, r, r));
            dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(0xFF, 0xFD, 0xF6)), null, inner);

            double bandH = Math.Min(15 * scale, inner.Height * 0.20);
            dc.DrawRectangle(new LinearGradientBrush(Color.FromRgb(0xFF, 0xD9, 0x54), Color.FromRgb(0xF5, 0xC0, 0x28), 90), null,
                             new Rect(inner.X, inner.Y, inner.Width, bandH));

            double pad = 9 * scale;
            var body = new Rect(inner.X + pad, inner.Y + bandH + pad * 0.75, inner.Width - pad * 2, inner.Height - bandH - pad * 1.75);
            if (body.Height > 6 && body.Width > 6)
            {
                var text = Text(Item.Text ?? "", 9.5 * scale, new SolidColorBrush(Color.FromRgb(0x39, 0x39, 0x3E)));
                text.MaxTextWidth = body.Width;
                text.MaxTextHeight = body.Height;
                text.Trimming = TextTrimming.CharacterEllipsis;
                dc.DrawText(text, body.TopLeft);
            }
            dc.Pop();
        }

        void DrawLink(DrawingContext dc, Rect inner, double r)
        {
            dc.PushClip(new RectangleGeometry(inner, r, r));
            dc.DrawRectangle(new LinearGradientBrush(Color.FromRgb(0x2B, 0x2D, 0x3C), Color.FromRgb(0x16, 0x17, 0x21), 90), null, inner);

            double pad = 9 * scale;
            var title = Text(Item.Text ?? "", 9.5 * scale, Brushes.White);
            title.MaxTextWidth = Math.Max(4, inner.Width - pad * 2);
            title.MaxTextHeight = Math.Max(4, inner.Height * 0.60);
            title.Trimming = TextTrimming.CharacterEllipsis;
            dc.DrawText(title, new Point(inner.X + pad, inner.Y + pad));

            var host = Text(Item.Host ?? "", 8 * scale, new SolidColorBrush(Color.FromRgb(0x9C, 0xA3, 0xC4)));
            host.MaxTextWidth = Math.Max(4, inner.Width - pad * 2);
            host.Trimming = TextTrimming.CharacterEllipsis;
            dc.DrawText(host, new Point(inner.X + pad, inner.Y + inner.Height - host.Height - pad * 0.7));
            dc.Pop();
        }

        void DrawPin(DrawingContext dc, Rect card)
        {
            // Minimal aluminium clothespin: silver normally, space grey when pinned.
            double w = 10 * Math.Max(0.85, Math.Min(1.15, scale));
            double h = PinSpace + 9 * Math.Max(0.85, Math.Min(1.15, scale));
            double x = card.X + card.Width / 2 - w / 2;
            double y = card.Y - h + 10 * Math.Max(0.85, Math.Min(1.15, scale));

            var body = new Rect(x, y, w, h);

            // Soft shadow under the clip
            var sh = body;
            sh.Offset(0, 1.4);
            dc.DrawRoundedRectangle(new SolidColorBrush(Color.FromArgb(65, 0, 0, 0)), null, sh, w * 0.4, w * 0.4);

            LinearGradientBrush metal;
            if (Item.Pinned)
            {
                metal = new LinearGradientBrush(
                    new GradientStopCollection {
                        new GradientStop(Color.FromRgb(0x4C, 0x4E, 0x56), 0),
                        new GradientStop(Color.FromRgb(0x78, 0x7A, 0x84), 0.35),
                        new GradientStop(Color.FromRgb(0x60, 0x62, 0x6B), 0.65),
                        new GradientStop(Color.FromRgb(0x3D, 0x3F, 0x46), 1),
                    }, 0);
            }
            else
            {
                metal = new LinearGradientBrush(
                    new GradientStopCollection {
                        new GradientStop(Color.FromRgb(0xB4, 0xB7, 0xC0), 0),
                        new GradientStop(Color.FromRgb(0xEE, 0xF0, 0xF4), 0.35),
                        new GradientStop(Color.FromRgb(0xD2, 0xD5, 0xDD), 0.65),
                        new GradientStop(Color.FromRgb(0x9E, 0xA2, 0xAE), 1),
                    }, 0);
            }

            dc.DrawRoundedRectangle(metal, new Pen(new SolidColorBrush(Color.FromArgb(70, 0, 0, 0)), 0.6), body, w * 0.4, w * 0.4);

            // The slot where the rope passes through
            double slotW = w * 0.56;
            double slotH = 1.6;
            double slotY = y + h * 0.31;
            dc.DrawRoundedRectangle(
                new SolidColorBrush(Color.FromArgb(Item.Pinned ? (byte)150 : (byte)95, 25, 28, 36)),
                null,
                new Rect(x + (w - slotW) / 2, slotY, slotW, slotH),
                slotH / 2, slotH / 2);
        }

        void DrawPinnedDot(DrawingContext dc, Rect card)
        {
            double d = 7 * scale;
            var c = new Point(card.Right - d - 5 * scale, card.Top + d + 5 * scale);
            dc.DrawEllipse(new SolidColorBrush(Color.FromRgb(0x8B, 0x5C, 0xF6)), null, c, d / 2, d / 2);
            dc.DrawEllipse(Brushes.White, null, c, d / 5, d / 5);
        }

        void DrawCloseButton(DrawingContext dc, Rect card)
        {
            double d = 18 * scale;
            var c = new Point(card.Left + 4 * scale + d / 2, card.Top + 4 * scale + d / 2);
            dc.DrawEllipse(new SolidColorBrush(Color.FromArgb(200, 28, 28, 32)), null, c, d / 2, d / 2);
            var pen = new Pen(Brushes.White, Math.Max(1.1, 1.5 * scale)) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
            double k = d * 0.19;
            dc.DrawLine(pen, new Point(c.X - k, c.Y - k), new Point(c.X + k, c.Y + k));
            dc.DrawLine(pen, new Point(c.X + k, c.Y - k), new Point(c.X - k, c.Y + k));
        }

        void DrawCopiedCapsule(DrawingContext dc, Rect card)
        {
            double op = Math.Min(1, copiedFor / 0.35);
            var t = Text(Loc.Copied, 10.5 * scale, Brushes.White);
            double padX = 10 * scale, padY = 4 * scale;
            var box = new Rect(card.X + (card.Width - (t.Width + padX * 2)) / 2,
                               card.Y + card.Height - t.Height - padY * 2 - 8 * scale,
                               t.Width + padX * 2, t.Height + padY * 2);
            dc.DrawRoundedRectangle(new SolidColorBrush(Color.FromArgb((byte)(225 * op), 0x20, 0x20, 0x26)), null, box, box.Height / 2, box.Height / 2);
            dc.DrawText(t, new Point(box.X + padX, box.Y + padY));
        }

        FormattedText Text(string s, double size, Brush brush)
        {
            double dpi = 1.0;
            try { dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip; } catch { }
            if (double.IsNaN(dpi) || dpi <= 0) dpi = 1.0;
            return new FormattedText(s ?? "", CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, UiFace, size, brush, dpi);
        }
    }
}
