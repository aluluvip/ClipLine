using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace ClipLine
{
    /// <summary>
    /// The line itself: a transparent full-width strip at the top of the screen with only
    /// a thin parabolic rope and swaying cards clipped to it. Empty space is click-through.
    /// </summary>
    public class LineWindow : Window
    {
        readonly LineStore store;
        readonly Canvas cardLayer = new Canvas();
        readonly RopeView rope = new RopeView();
        readonly Border panel;
        readonly Border searchHost;
        readonly TextBox searchBox;
        readonly Border emptyHintHost;
        readonly TextBlock emptyHint;
        readonly ClipboardWatcher clip;

        readonly List<CardView> views = new List<CardView>();
        readonly Dictionary<string, CardView> cardCache = new Dictionary<string, CardView>();
        readonly HashSet<string> knownIds = new HashSet<string>();
        readonly List<List<LineItem>> undoStack = new List<List<LineItem>>();
        readonly Random rng = new Random();
        readonly Stopwatch clock = Stopwatch.StartNew();

        DispatcherTimer poll;
        DispatcherTimer hideTimer;
        DispatcherTimer slide;
        DispatcherTimer peekTimer;
        DispatcherTimer physicsTimer;
        DispatcherTimer breezeTimer;

        double lastPhysicsTime;
        bool pinned;
        bool summoned;
        bool summonArrowGrab;
        bool arrowsActive;
        double slideFrom;
        double slideTo;
        DateTime slideStart;
        int slideMs;
        bool revealed;
        bool animating;
        double dpiScale = 1;
        double monitorTop;
        double monitorLeft;
        double workWidth;
        double panelHeight;
        double scrollOffset;
        double cachedScale = -1;
        string filter = "";
        Point lastMouse;
        CardView pressedCard;
        Point pressPoint;
        bool pressMoved;
        bool dragging;

        // Dedicated background STA thread for clipboard writes so decoding large screenshots
        // or waiting on OleFlushClipboard never freezes the 60fps UI thread.
        readonly object copyLock = new object();
        readonly AutoResetEvent copySignal = new AutoResetEvent(false);
        Action pendingCopyWork;
        Thread copyThread;

        public event Action<string> Message;

        /// <summary>Raised when the line is asked for its menu, with the screen point to open it at.</summary>
        public event Action<Point> ContextMenuAsked;

        /// <summary>Raised when Left/Right arrow keys should scroll the line even while non-activating.</summary>
        public event Action<bool> ArrowHotkeysWanted;

        public bool IsRevealed { get { return revealed; } }
        public bool IsKeptDown { get { return revealed && (pinned || summoned); } }
        public bool IsSearchVisible { get { return searchHost != null && searchHost.Visibility == Visibility.Visible; } }

        Border menuButton;
        TextBlock menuLabel;
        System.Windows.Shapes.Path menuIconPath;
        System.Windows.Shapes.Path menuChevronPath;
        bool menuHovered;

        public LineWindow(LineStore store, ClipboardWatcher clip)
        {
            this.store = store;
            this.clip = clip;

            foreach (var it in store.Items) knownIds.Add(it.Id);

            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ShowInTaskbar = false;
            Topmost = true;
            SnapsToDevicePixels = true;
            UseLayoutRounding = true;
            ShowActivated = false;
            AllowDrop = true;
            Title = "ClipLine";

            // No background board — completely transparent so only the rope and cards show.
            panel = new Border
            {
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                BorderBrush = null,
                Effect = null,
            };

            var root = new Grid { Background = Brushes.Transparent };
            root.Children.Add(rope);
            root.Children.Add(cardLayer);

            emptyHint = new TextBlock
            {
                FontSize = 12.5,
                Text = Loc.Hint,
                IsHitTestVisible = false,
            };
            emptyHintHost = new Border
            {
                CornerRadius = new CornerRadius(14),
                Padding = new Thickness(14, 6, 14, 6),
                BorderThickness = new Thickness(1),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Top,
                IsHitTestVisible = false,
                Child = emptyHint,
            };
            root.Children.Add(emptyHintHost);

            searchBox = new TextBox
            {
                BorderThickness = new Thickness(0),
                Background = Brushes.Transparent,
                FontSize = 13,
                VerticalContentAlignment = VerticalAlignment.Center,
                Margin = new Thickness(10, 0, 10, 0),
                Height = 30,
                Text = "",
            };
            searchBox.TextChanged += (s, e) => { filter = searchBox.Text; Rebuild(); };
            searchBox.PreviewKeyDown += SearchKeyDown;

            searchHost = new Border
            {
                CornerRadius = new CornerRadius(10),
                Height = 34,
                Width = 280,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Bottom,
                Margin = new Thickness(0, 0, 0, 8),
                Visibility = Visibility.Collapsed,
                Child = searchBox,
            };
            root.Children.Add(searchHost);

            // Centered frosted capsule pill tucked cleanly above the middle of the sagging wire,
            // well clear of maximized apps' top-right Close (X) button.
            menuIconPath = new System.Windows.Shapes.Path
            {
                Data = Geometry.Parse("M 0,1.5 L 11,1.5 M 0,5.2 L 11,5.2 M 0,8.9 L 8,8.9"),
                StrokeThickness = 1.5,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round,
                Width = 11,
                Height = 10.5,
                VerticalAlignment = VerticalAlignment.Center,
                IsHitTestVisible = false,
            };
            menuLabel = new TextBlock
            {
                Text = Loc.Menu,
                FontSize = 12,
                FontWeight = FontWeights.Medium,
                Margin = new Thickness(7, 0, 5, 0.5),
                VerticalAlignment = VerticalAlignment.Center,
                IsHitTestVisible = false,
            };
            menuChevronPath = new System.Windows.Shapes.Path
            {
                Data = Geometry.Parse("M 0,0 L 3.4,3.4 L 6.8,0"),
                StrokeThickness = 1.4,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round,
                StrokeLineJoin = PenLineJoin.Round,
                Width = 7,
                Height = 4,
                VerticalAlignment = VerticalAlignment.Center,
                Opacity = 0.72,
                IsHitTestVisible = false,
            };
            var menuRow = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center,
                IsHitTestVisible = false,
            };
            menuRow.Children.Add(menuIconPath);
            menuRow.Children.Add(menuLabel);
            menuRow.Children.Add(menuChevronPath);

            menuButton = new Border
            {
                Height = 25,
                MinWidth = 78,
                Padding = new Thickness(12, 0, 11, 0),
                CornerRadius = new CornerRadius(12.5),
                BorderThickness = new Thickness(1),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(0, 3, 0, 0),
                Opacity = 0.88,
                Cursor = Cursors.Hand,
                ToolTip = Loc.Menu + "  (Ctrl+Alt+M)",
                Effect = new System.Windows.Media.Effects.DropShadowEffect
                {
                    Color = Colors.Black,
                    BlurRadius = 10,
                    ShadowDepth = 2,
                    Direction = 270,
                    Opacity = 0.24,
                },
                Child = menuRow,
            };
            menuButton.MouseEnter += (s, e) => { menuHovered = true; ApplyMenuButtonStyle(); };
            menuButton.MouseLeave += (s, e) => { menuHovered = false; ApplyMenuButtonStyle(); };
            menuButton.MouseLeftButtonDown += (s, e) => { e.Handled = true; AskForMenu(); };
            menuButton.MouseRightButtonUp += (s, e) => { e.Handled = true; AskForMenu(); };
            root.Children.Add(menuButton);

            panel.Child = root;
            Content = panel;

            store.Changed += OnStoreChanged;
            SizeChanged += (s, e) => ApplyScale();

            poll = new DispatcherTimer(DispatcherPriority.Input) { Interval = TimeSpan.FromMilliseconds(55) };
            poll.Tick += (s, e) => Poll();
            poll.Start();

            hideTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(900) };
            hideTimer.Tick += (s, e) => { hideTimer.Stop(); if (!IsMouseOverLine()) HideLine(); };

            peekTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2.5) };
            peekTimer.Tick += (s, e) =>
            {
                peekTimer.Stop();
                if (revealed && !pinned && !IsMouseOverLine() && !searchHost.IsVisible) HideLine();
            };

            // 60 fps pendulum sway & spring physics loop (only runs while visible/animating).
            physicsTimer = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(16) };
            physicsTimer.Tick += (s, e) => PhysicsTick();

            // Periodic gentle breeze that ripples across the hanging cards.
            breezeTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(4.2) };
            breezeTimer.Tick += (s, e) => TriggerBreeze();

            MouseEnter += (s, e) => { hideTimer.Stop(); UpdateArrowHotkeys(); };
            MouseLeave += (s, e) => { if (revealed && !pinned && !summoned && !searchHost.IsVisible) hideTimer.Start(); UpdateArrowHotkeys(); };
            Activated += (s, e) => UpdateArrowHotkeys();
            Deactivated += (s, e) => UpdateArrowHotkeys();

            // Belt-and-suspenders mouse move/up handling so clicks on cards ALWAYS complete even
            // when the window is non-activating (MA_NOACTIVATE).
            PreviewMouseMove += WindowPreviewMouseMove;
            PreviewMouseLeftButtonUp += WindowPreviewMouseUp;
            PreviewKeyDown += OnKey;

            Drop += OnDrop;
            DragOver += (s, e) => { e.Effects = DragDropEffects.Copy; e.Handled = true; };

            Paint();
            ApplyScale();
        }

        // ---- geometry ------------------------------------------------------

        void ApplyScale()
        {
            try
            {
                var src = PresentationSource.FromVisual(this);
                dpiScale = src != null && src.CompositionTarget != null ? src.CompositionTarget.TransformToDevice.M11 : 1.0;
            }
            catch { dpiScale = 1; }

            var wa = SystemParameters.WorkArea;
            monitorLeft = wa.Left;
            monitorTop = wa.Top;
            workWidth = wa.Width;

            double s = Layout.Scale(Settings.LineSize);
            double sag = Layout.Sag(workWidth);
            double elemH = CardView.PinSpace + Layout.CardHeight(s);
            panelHeight = Layout.RopeTop + sag + elemH + 26;

            Diag("scale", string.Format("dpi={0:0.###} wa=({1:0.#},{2:0.#}) {3:0.#}x{4:0.#} panelH={5:0.#} workWidth={6:0.#}",
                dpiScale, wa.Left, wa.Top, wa.Width, wa.Height, panelHeight, workWidth));

            Width = workWidth;
            Left = monitorLeft;
            Height = panelHeight;
            rope.Width = workWidth;
            rope.Height = panelHeight;
            rope.Sag = sag;
            rope.RopeTop = Layout.RopeTop;

            emptyHintHost.Margin = new Thickness(0, Layout.RopeTop + sag + 22, 0, 0);

            Rebuild();
            if (!revealed) Top = monitorTop - panelHeight;
        }

        List<LineItem> VisibleItems()
        {
            if (string.IsNullOrEmpty(filter)) return store.Items;
            var q = filter.Trim().ToLowerInvariant();
            var list = new List<LineItem>();
            foreach (var it in store.Items)
                if ((it.Haystack ?? "").ToLowerInvariant().Contains(q)) list.Add(it);
            return list;
        }

        // ---- painting ------------------------------------------------------

        public void Paint()
        {
            bool dark = Theme.IsDark;
            panel.Background = Brushes.Transparent;
            panel.BorderBrush = null;

            emptyHint.Foreground = Theme.Brush(dark ? Color.FromRgb(0xEB, 0xEC, 0xF2) : Color.FromRgb(0x36, 0x38, 0x42));
            emptyHintHost.Background = Theme.Brush(dark ? Color.FromArgb(205, 0x26, 0x27, 0x30) : Color.FromArgb(215, 0xFF, 0xFF, 0xFF));
            emptyHintHost.BorderBrush = Theme.Brush(dark ? Color.FromArgb(55, 255, 255, 255) : Color.FromArgb(35, 0, 0, 0));

            searchHost.Background = Theme.Brush(Color.FromArgb(dark ? (byte)230 : (byte)242, dark ? (byte)42 : (byte)255, dark ? (byte)42 : (byte)255, dark ? (byte)52 : (byte)255));
            searchHost.BorderBrush = Theme.Brush(dark ? Color.FromArgb(65, 255, 255, 255) : Color.FromArgb(40, 0, 0, 0));
            searchHost.BorderThickness = new Thickness(1);
            searchBox.Foreground = Theme.Brush(Theme.Text);
            searchBox.CaretBrush = Theme.Brush(Theme.Text);

            ApplyMenuButtonStyle();

            rope.InvalidateVisual();
            Rebuild();
        }

        void ApplyMenuButtonStyle()
        {
            if (menuButton == null) return;
            bool dark = Theme.IsDark;
            menuButton.Opacity = menuHovered ? 1.0 : 0.88;
            if (menuHovered)
            {
                menuButton.Background = Theme.Brush(dark ? Color.FromArgb(242, 0x2F, 0x33, 0x42) : Color.FromArgb(250, 0xFF, 0xFF, 0xFF));
                menuButton.BorderBrush = Theme.Brush(Color.FromArgb(185, 0x14, 0x9B, 0x8E));
            }
            else
            {
                menuButton.Background = Theme.Brush(dark ? Color.FromArgb(215, 0x22, 0x24, 0x2E) : Color.FromArgb(232, 0xFF, 0xFF, 0xFF));
                menuButton.BorderBrush = Theme.Brush(dark ? Color.FromArgb(72, 255, 255, 255) : Color.FromArgb(46, 0, 0, 0));
            }
            var fg = Theme.Brush(dark ? Color.FromArgb(242, 0xF4, 0xF6, 0xFA) : Color.FromArgb(235, 0x22, 0x25, 0x2E));
            if (menuLabel != null) menuLabel.Foreground = fg;
            if (menuIconPath != null) menuIconPath.Stroke = fg;
            if (menuChevronPath != null) menuChevronPath.Stroke = fg;
        }

        void Rebuild()
        {
            var items = VisibleItems();
            double s = Layout.Scale(Settings.LineSize);
            double spacing = Layout.Spacing(s);
            double width = workWidth > 0 ? workWidth : Math.Max(520, Width);

            if (Math.Abs(cachedScale - s) > 0.001)
            {
                cardCache.Clear();
                cachedScale = s;
            }

            // Detect newly added items so they drop in with a spring swing.
            var newCards = new List<CardView>();
            var activeIds = new HashSet<string>();

            cardLayer.Children.Clear();
            views.Clear();

            double usableW = Math.Max(300, width - 120);
            double totalW = items.Count * spacing;
            double maxScroll = Math.Max(0, totalW - usableW);
            if (scrollOffset > maxScroll) scrollOffset = maxScroll;
            if (scrollOffset < 0) scrollOffset = 0;

            double startX = totalW <= usableW ? (width - totalW) / 2 : 60 - scrollOffset;

            for (int i = 0; i < items.Count; i++)
            {
                var item = items[i];
                activeIds.Add(item.Id);

                CardView card;
                if (!cardCache.TryGetValue(item.Id, out card))
                {
                    card = new CardView(item, s);
                    AttachCardHandlers(card);
                    cardCache[item.Id] = card;
                    if (!knownIds.Contains(item.Id))
                    {
                        knownIds.Add(item.Id);
                        card.StartArrive();
                        newCards.Add(card);
                    }
                }
                else
                {
                    // Refresh visuals (e.g. edited note text or pin state) while preserving live swing.
                    card.InvalidateVisual();
                }

                double cx = startX + i * spacing + Layout.CardWidth(s) / 2;
                double ropeY = RopeView.YAt(cx, width, Layout.RopeTop, rope.Sag);
                Canvas.SetLeft(card, cx - Layout.CardWidth(s) / 2);
                Canvas.SetTop(card, ropeY - 9);

                // Fade cards gently if scrolled near the screen edges.
                double edgeDist = Math.Min(cx, width - cx);
                card.Opacity = Math.Max(0, Math.Min(1, edgeDist / 70.0));

                cardLayer.Children.Add(card);
                views.Add(card);
            }

            // Prune removed items from cache.
            if (cardCache.Count > activeIds.Count)
            {
                var stale = new List<string>();
                foreach (var k in cardCache.Keys)
                    if (!activeIds.Contains(k)) stale.Add(k);
                foreach (var k in stale) cardCache.Remove(k);
            }

            // When a new item lands on the rope, shake neighboring cards gently!
            if (newCards.Count > 0)
            {
                for (int i = 0; i < views.Count; i++)
                {
                    var v = views[i];
                    if (newCards.Contains(v)) continue;
                    double falloff = Math.Max(0.25, 1.0 - i * 0.14);
                    double dir = (i % 2 == 0) ? 1.0 : -1.0;
                    v.Nudge(dir * 26.0 * falloff, dir * 1.4 * falloff);
                }
            }

            emptyHintHost.Visibility = items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            emptyHint.Text = string.IsNullOrEmpty(filter) ? Loc.Hint : Loc.EmptySearch;
        }

        void AttachCardHandlers(CardView card)
        {
            card.MouseLeftButtonDown += CardMouseDown;
            card.MouseLeftButtonUp += CardMouseUp;
            card.MouseMove += CardMouseMove;
            card.MouseRightButtonUp += CardRightClick;
            card.LostMouseCapture += (sender, e) =>
            {
                var c = (CardView)sender;
                c.SetPressed(false);
            };
            card.MouseEnter += (sender, e) =>
            {
                var c = (CardView)sender;
                var pos = e.GetPosition(c);
                // Brush from left -> swings right (+1); brush from right -> swings left (-1).
                double dir = pos.X < c.ActualWidth * 0.5 ? 1.0 : -1.0;
                c.SetHover(true, dir);
            };
            card.MouseLeave += (sender, e) =>
            {
                ((CardView)sender).SetHover(false);
            };
        }

        void OnStoreChanged()
        {
            Dispatcher.BeginInvoke(new Action(() => { Rebuild(); }));
        }

        // ---- physics & breeze ----------------------------------------------

        void StartMotion()
        {
            lastPhysicsTime = clock.Elapsed.TotalSeconds;
            if (!physicsTimer.IsEnabled) physicsTimer.Start();
            if (!breezeTimer.IsEnabled)
            {
                breezeTimer.Interval = TimeSpan.FromSeconds(3.4 + rng.NextDouble() * 2.2);
                breezeTimer.Start();
            }
        }

        void StopMotion()
        {
            physicsTimer.Stop();
            breezeTimer.Stop();
        }

        void PhysicsTick()
        {
            double now = clock.Elapsed.TotalSeconds;
            double dt = now - lastPhysicsTime;
            lastPhysicsTime = now;
            if (dt <= 0) return;

            for (int i = 0; i < views.Count; i++)
                views[i].StepPhysics(dt, now);
        }

        void ImpulseAllCards(double baseVelocity, double baseAngle)
        {
            for (int i = 0; i < views.Count; i++)
            {
                double sign = (i % 2 == 0) ? 1.0 : -1.0;
                double jitter = 0.65 + rng.NextDouble() * 0.7;
                views[i].Nudge(sign * baseVelocity * jitter, sign * baseAngle * jitter);
            }
        }

        void TriggerBreeze()
        {
            if (!revealed || views.Count == 0) return;

            double dir = rng.NextDouble() < 0.7 ? 1.0 : -1.0;
            for (int i = 0; i < views.Count; i++)
            {
                var card = views[i];
                int delayMs = i * 75 + rng.Next(0, 60);
                double vel = dir * (20.0 + rng.NextDouble() * 20.0);
                double ang = dir * (1.0 + rng.NextDouble() * 1.2);
                var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(Math.Max(10, delayMs)) };
                t.Tick += (s, e) =>
                {
                    t.Stop();
                    if (revealed) card.Nudge(vel, ang);
                };
                t.Start();
            }

            breezeTimer.Interval = TimeSpan.FromSeconds(3.8 + rng.NextDouble() * 2.8);
        }

        // ---- reveal / hide --------------------------------------------------

        public void Reveal(bool focusSearch)
        {
            bool wasHidden = !revealed;
            hideTimer.Stop();
            peekTimer.Stop();
            ApplyScale();

            if (!IsVisible) Show();

            if (Math.Abs(Top - monitorTop) > 0.5 || !revealed)
                SlideTo(monitorTop, animating ? 120 : 300, true);

            revealed = true;
            StartMotion();
            if (wasHidden) ImpulseAllCards(34.0, 2.6);

            Diag("reveal", string.Format("top={0:0.#} left={1:0.#} w={2:0.#} h={3:0.#} monTop={4:0.#} workW={5:0.#}",
                Top, Left, Width, Height, monitorTop, workWidth));

            if (focusSearch)
            {
                searchHost.Visibility = Visibility.Visible;
                searchBox.Focus();
                Keyboard.Focus(searchBox);
                Activate();
            }
            UpdateArrowHotkeys();
        }

        /// <summary>Peek: come down, show what has just landed, slide away again.</summary>
        public void Peek(LineItem justHung = null)
        {
            pinned = false;
            summoned = false;
            Reveal(false);
            if (justHung != null)
            {
                CardView cv;
                if (cardCache.TryGetValue(justHung.Id, out cv))
                    cv.StartArrive();
            }
            peekTimer.Stop();
            peekTimer.Start();
        }

        /// <summary>A line that is pinned stays down until it is pinned again.</summary>
        public void PinLine()
        {
            pinned = !pinned;
            if (pinned) { Reveal(false); } else { HideLine(); }
        }

        public void HideLine()
        {
            hideTimer.Stop();
            peekTimer.Stop();
            if (searchHost.Visibility == Visibility.Visible && !string.IsNullOrEmpty(searchBox.Text))
            {
                searchBox.Text = "";
                filter = "";
            }
            searchHost.Visibility = Visibility.Collapsed;
            ClearSelection();

            revealed = false;
            pinned = false;
            summoned = false;
            summonArrowGrab = false;
            UpdateArrowHotkeys();
            SlideTo(monitorTop - panelHeight, 260, false);
        }

        void SlideTo(double target, int milliseconds, bool easeOut)
        {
            if (slide == null)
            {
                slide = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(15) };
                slide.Tick += (s, e) => SlideTick();
            }

            if (Math.Abs(Top - target) < 0.5 && !slide.IsEnabled)
            {
                Top = target;
                if (!revealed) StopMotion();
                return;
            }

            slideFrom = Top;
            slideTo = target;
            slideStart = DateTime.UtcNow;
            slideMs = Math.Max(1, milliseconds);
            animating = true;
            slide.Start();
        }

        void SlideTick()
        {
            double t = (DateTime.UtcNow - slideStart).TotalMilliseconds / slideMs;
            if (t >= 1)
            {
                Top = slideTo;
                slide.Stop();
                animating = false;
                if (!revealed) StopMotion();
                Diag("slide", string.Format("done top={0:0.#}", Top));
                return;
            }
            double e = t < 0 ? 0 : t;
            e = 1 - Math.Pow(1 - e, 3); // cubic ease-out
            Top = slideFrom + (slideTo - slideFrom) * e;
        }

        public void RunWhenDown(Action action)
        {
            if (action == null) return;
            if (!animating && Math.Abs(Top - monitorTop) < 0.5) { action(); return; }
            EventHandler tick = null;
            var timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(30) };
            tick = (s, e) =>
            {
                if (animating && Math.Abs(Top - monitorTop) > 0.5) return;
                timer.Stop();
                action();
            };
            timer.Tick += tick;
            timer.Start();
        }

        void AskForMenu()
        {
            if (ContextMenuAsked == null) return;
            if (menuButton == null) return;
            ContextMenuAsked(menuButton.PointToScreen(new Point(0, menuButton.ActualHeight + 5)));
        }

        public static bool DiagOn;

        static void Diag(string what, string detail)
        {
            if (!DiagOn) return;
            try
            {
                var path = Environment.GetEnvironmentVariable("CLIPLINE_DIAG");
                if (string.IsNullOrEmpty(path)) path = System.IO.Path.Combine(Settings.Root, "diag.log");
                System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path));
                System.IO.File.AppendAllText(path,
                    DateTime.Now.ToString("HH:mm:ss.fff") + " " + what + " " + detail + "\r\n");
            }
            catch { }
        }

        /// <summary>Test hook: show the line and stop the pointer poll from hiding it again.</summary>
        public void DemoMode()
        {
            poll.Stop();
            Reveal(false);
        }

        public void ToggleReveal()
        {
            if (IsKeptDown) { HideLine(); return; }
            pinned = true;
            summoned = true;
            summonArrowGrab = true;
            Reveal(false);
        }

        void UpdateArrowHotkeys()
        {
            bool over = revealed && IsMouseOverLine();
            if (over) summonArrowGrab = false;
            else if (summonArrowGrab && (Native.GetAsyncKeyState(0x01) & 0x8000) != 0)
                summonArrowGrab = false;

            bool want = revealed && !IsSearchVisible && !IsActive && (over || summonArrowGrab);
            if (want == arrowsActive) return;
            arrowsActive = want;
            var h = ArrowHotkeysWanted;
            if (h != null) h(want);
        }

        public void ScrollBy(int direction)
        {
            if (direction == 0) return;
            double step = Layout.Spacing(Layout.Scale(Settings.LineSize));
            double prev = scrollOffset;
            scrollOffset = Math.Max(0, scrollOffset + direction * step);
            Rebuild();
            if (Math.Abs(scrollOffset - prev) > 0.5)
                foreach (var v in views) v.Nudge(direction * 24.0, direction * 1.2);
        }

        bool IsMouseOverLine()
        {
            var p = MouseInDips();
            if (p == null) return false;
            var pt = p.Value;
            return pt.Y >= Top - 8 && pt.Y <= Top + panelHeight + 8 && pt.X >= Left - 8 && pt.X <= Left + Width + 8;
        }

        Point? MouseInDips()
        {
            try
            {
                Native.POINT p;
                if (!Native.GetCursorPos(out p)) return null;
                double scale = dpiScale > 0 ? dpiScale : 1;
                return new Point(p.X / scale, p.Y / scale);
            }
            catch { return null; }
        }

        void Poll()
        {
            if (dragging) return;
            var maybe = MouseInDips();
            if (maybe == null) return;
            var p = maybe.Value;

            if (!revealed)
            {
                double half = Math.Max(180, Math.Min(420, workWidth * 0.26));
                double cx = monitorLeft + workWidth / 2;
                if (p.Y <= monitorTop + 3 && p.Y >= monitorTop - 40 && Math.Abs(p.X - cx) <= half)
                    Reveal(false);
            }
            else
            {
                UpdateArrowHotkeys();
                if (IsMouseOverLine())
                {
                    hideTimer.Stop();
                    return;
                }

                if (pinned || summoned || peekTimer.IsEnabled || hideTimer.IsEnabled || animating) return;
                hideTimer.Start();
            }
        }

        // ---- card interaction ------------------------------------------------

        void CardMouseDown(object sender, MouseButtonEventArgs e)
        {
            var card = sender as CardView;
            if (card == null) return;

            if (card.CloseButtonRect.Contains(e.GetPosition(card)))
            {
                e.Handled = true;
                RemoveWithUndo(new List<LineItem> { card.Item });
                pressedCard = null;
                return;
            }

            pressedCard = card;
            pressPoint = e.GetPosition(this);
            pressMoved = false;
            lastMouse = pressPoint;
            card.SetPressed(true);
            e.Handled = true;
            // Capture on the card itself (never on LineWindow!) so MouseMove/MouseUp arrive here.
            card.CaptureMouse();
        }

        void CardMouseMove(object sender, MouseEventArgs e)
        {
            HandlePressedMouseMove(e);
        }

        void WindowPreviewMouseMove(object sender, MouseEventArgs e)
        {
            if (pressedCard != null) HandlePressedMouseMove(e);
        }

        void HandlePressedMouseMove(MouseEventArgs e)
        {
            if (pressedCard == null || dragging) return;
            var p = e.GetPosition(this);
            if (!pressMoved && (Math.Abs(p.X - pressPoint.X) > 6 || Math.Abs(p.Y - pressPoint.Y) > 6))
            {
                pressMoved = true;
            }
            if (pressMoved && e.LeftButton == MouseButtonState.Pressed)
            {
                var card = pressedCard;
                pressedCard = null;
                card.SetPressed(false);
                if (card.IsMouseCaptured) card.ReleaseMouseCapture();
                StartDrag(card);
            }
        }

        void CardMouseUp(object sender, MouseButtonEventArgs e)
        {
            var card = sender as CardView;
            CompleteCardClick(card, e);
        }

        void WindowPreviewMouseUp(object sender, MouseButtonEventArgs e)
        {
            if (pressedCard != null)
            {
                CompleteCardClick(pressedCard, e);
            }
        }

        void CompleteCardClick(CardView card, MouseButtonEventArgs e)
        {
            var wasPressed = pressedCard;
            pressedCard = null;
            if (wasPressed != null)
            {
                wasPressed.SetPressed(false);
                if (wasPressed.IsMouseCaptured) wasPressed.ReleaseMouseCapture();
            }
            if (card == null || dragging) { dragging = false; return; }
            if (wasPressed != card) return;
            if (pressMoved) return;

            e.Handled = true;

            var mods = Keyboard.Modifiers;
            if ((mods & ModifierKeys.Control) != 0)
            {
                card.Selected = !card.Selected;
                card.InvalidateVisual();
                return;
            }
            if ((mods & ModifierKeys.Shift) != 0)
            {
                SelectRange(card);
                return;
            }

            if (e.ClickCount >= 2)
            {
                OpenItem(card.Item);
                return;
            }

            var sel = SelectedItems();
            if (sel.Count > 1 && card.Selected)
            {
                foreach (var v in views) if (v.Selected) v.FlashCopied();
                CopyItems(sel);
                return;
            }

            card.FlashCopied();
            CopyItem(card.Item);
        }

        void SelectRange(CardView to)
        {
            int idx = views.IndexOf(to);
            if (idx < 0) return;
            int last = -1;
            for (int i = 0; i < views.Count; i++) if (views[i].Selected) last = i;
            if (last < 0) { to.Selected = true; to.InvalidateVisual(); return; }
            int from = Math.Min(last, idx), until = Math.Max(last, idx);
            for (int i = from; i <= until; i++) { views[i].Selected = true; views[i].InvalidateVisual(); }
        }

        void ClearSelection()
        {
            foreach (var v in views) { if (v.Selected) { v.Selected = false; v.InvalidateVisual(); } }
        }

        List<LineItem> SelectedItems()
        {
            var list = new List<LineItem>();
            foreach (var v in views) if (v.Selected) list.Add(v.Item);
            return list;
        }

        void EnqueueClipboardWrite(Action work)
        {
            lock (copyLock)
            {
                pendingCopyWork = work;
                if (copyThread == null)
                {
                    copyThread = new Thread(CopyWorkerLoop) { IsBackground = true, Name = "ClipLine.ClipboardWriter" };
                    copyThread.SetApartmentState(ApartmentState.STA);
                    copyThread.Start();
                }
            }
            copySignal.Set();
        }

        void CopyWorkerLoop()
        {
            while (true)
            {
                copySignal.WaitOne();
                while (true)
                {
                    Action work;
                    lock (copyLock)
                    {
                        work = pendingCopyWork;
                        pendingCopyWork = null;
                    }
                    if (work == null) break;
                    try { work(); } catch { }
                }
            }
        }

        static bool SetWinFormsClipboard(System.Windows.Forms.DataObject data)
        {
            try
            {
                System.Windows.Forms.Clipboard.SetDataObject(data, true, 6, 25);
                return true;
            }
            catch
            {
                return false;
            }
        }

        void CopyItems(List<LineItem> items)
        {
            if (items == null || items.Count == 0) return;
            var snapshot = new List<LineItem>(items);
            clip.Mute();

            EnqueueClipboardWrite(() =>
            {
                var files = new List<string>();
                var text = new List<string>();
                string firstPhotoPath = null;

                foreach (var it in snapshot)
                {
                    if (it.Kind == ItemKind.Photo && !string.IsNullOrEmpty(it.Path) && File.Exists(it.Path))
                    {
                        files.Add(it.Path);
                        if (firstPhotoPath == null) firstPhotoPath = it.Path;
                    }
                    else if (it.Kind == ItemKind.Link && !string.IsNullOrEmpty(it.Path)) text.Add(it.Path);
                    else if (!string.IsNullOrEmpty(it.Text)) text.Add(it.Text);
                }

                if (files.Count == 0 && text.Count == 0) return;

                var data = new System.Windows.Forms.DataObject();
                System.Drawing.Bitmap bmp = null;
                MemoryStream pngStream = null;
                try
                {
                    if (files.Count > 0)
                    {
                        var sc = new System.Collections.Specialized.StringCollection();
                        sc.AddRange(files.ToArray());
                        data.SetFileDropList(sc);
                    }
                    if (firstPhotoPath != null)
                    {
                        try
                        {
                            var raw = File.ReadAllBytes(firstPhotoPath);
                            using (var ms = new MemoryStream(raw))
                            using (var img = System.Drawing.Image.FromStream(ms))
                                bmp = new System.Drawing.Bitmap(img);
                            data.SetImage(bmp);
                            if (string.Equals(Path.GetExtension(firstPhotoPath), ".png", StringComparison.OrdinalIgnoreCase))
                            {
                                pngStream = new MemoryStream(raw);
                                data.SetData("PNG", false, pngStream);
                            }
                        }
                        catch { }
                    }
                    if (text.Count > 0)
                    {
                        var joined = string.Join(Environment.NewLine, text.ToArray());
                        data.SetData(System.Windows.Forms.DataFormats.UnicodeText, joined);
                        data.SetData(System.Windows.Forms.DataFormats.Text, joined);
                    }

                    clip.Mute();
                    bool ok = SetWinFormsClipboard(data);
                    Diag("copy", "multi count=" + snapshot.Count + " ok=" + ok);
                }
                finally
                {
                    if (bmp != null) bmp.Dispose();
                    if (pngStream != null) pngStream.Dispose();
                }
            });
        }

        void StartDrag(CardView card)
        {
            dragging = true;
            var item = card.Item;
            try
            {
                var data = new DataObject();
                if (item.Kind == ItemKind.Photo && !string.IsNullOrEmpty(item.Path) && File.Exists(item.Path))
                {
                    data.SetData(DataFormats.FileDrop, new[] { item.Path });
                    var bmp = item.Thumbnail;
                    if (bmp != null) data.SetData(DataFormats.Bitmap, bmp);
                }
                else if (item.Kind == ItemKind.Link)
                {
                    data.SetData(DataFormats.UnicodeText, item.Path);
                    data.SetData(DataFormats.Text, item.Path);
                }
                else
                {
                    data.SetData(DataFormats.UnicodeText, item.Text ?? "");
                    data.SetData(DataFormats.Text, item.Text ?? "");
                }
                DragDrop.DoDragDrop(card, data, DragDropEffects.Copy);
            }
            catch { }
            dragging = false;
        }

        void CardRightClick(object sender, MouseButtonEventArgs e)
        {
            var card = sender as CardView;
            if (card == null) return;
            e.Handled = true;

            if (!card.Selected) { ClearSelection(); card.Selected = true; card.InvalidateVisual(); }
            var targets = SelectedItems();
            if (targets.Count == 0) targets.Add(card.Item);

            var menu = new ContextMenu();
            menu.Background = Theme.Brush(Theme.IsDark ? Color.FromRgb(0x2A, 0x2A, 0x33) : Colors.White);
            menu.Foreground = Theme.Brush(Theme.Text);

            menu.Items.Add(MenuItem(Loc.Copy, () =>
            {
                foreach (var v in views) if (v.Selected) v.FlashCopied();
                if (targets.Count == 1) CopyItem(targets[0]); else CopyItems(targets);
            }));
            if (targets.Count == 1 && targets[0].Kind != ItemKind.Note)
                menu.Items.Add(MenuItem(Loc.Open, () => OpenItem(targets[0])));
            if (targets.Count == 1 && targets[0].Kind == ItemKind.Note)
                menu.Items.Add(MenuItem(Loc.EditNote, () => EditNote(targets[0])));
            if (targets.Count == 1 && targets[0].Kind == ItemKind.Photo)
            {
                menu.Items.Add(MenuItem(Loc.SaveAs, () => SaveAs(targets[0])));
                menu.Items.Add(MenuItem(Loc.ShowInFolder, () => { if (File.Exists(targets[0].Path)) Native.ShowInExplorer(targets[0].Path); }));
            }
            menu.Items.Add(new Separator());
            menu.Items.Add(MenuItem(targets.Count == 1 && targets[0].Pinned ? Loc.Unpin : Loc.Pin, () => { foreach (var t in targets) store.TogglePin(t); }));
            menu.Items.Add(new Separator());
            menu.Items.Add(MenuItem(targets.Count > 1 ? Loc.RemoveMany : Loc.Remove, () => RemoveWithUndo(targets)));

            menu.PlacementTarget = card;
            menu.Placement = System.Windows.Controls.Primitives.PlacementMode.MousePoint;
            menu.IsOpen = true;
        }

        static MenuItem MenuItem(string text, Action action)
        {
            var mi = new MenuItem { Header = text };
            mi.Click += (s, e) => action();
            return mi;
        }

        // ---- actions ---------------------------------------------------------

        public void CopyItem(LineItem item)
        {
            if (item == null) return;
            clip.Mute();
            clip.RememberHash(item.Hash);

            var kind = item.Kind;
            var path = item.Path;
            var text = item.Text;
            var fileName = item.FileName;

            EnqueueClipboardWrite(() =>
            {
                try
                {
                    if (kind == ItemKind.Photo && !string.IsNullOrEmpty(path) && File.Exists(path))
                    {
                        var data = new System.Windows.Forms.DataObject();
                        var sc = new System.Collections.Specialized.StringCollection();
                        sc.Add(path);
                        data.SetFileDropList(sc);

                        System.Drawing.Bitmap bmp = null;
                        MemoryStream pngStream = null;
                        try
                        {
                            var raw = File.ReadAllBytes(path);
                            using (var ms = new MemoryStream(raw))
                            using (var img = System.Drawing.Image.FromStream(ms))
                                bmp = new System.Drawing.Bitmap(img);
                            data.SetImage(bmp);

                            if (string.Equals(Path.GetExtension(path), ".png", StringComparison.OrdinalIgnoreCase))
                            {
                                pngStream = new MemoryStream(raw);
                                data.SetData("PNG", false, pngStream);
                            }

                            clip.Mute();
                            bool ok = SetWinFormsClipboard(data);
                            Diag("copy", "photo ok=" + ok + " path=" + fileName);
                        }
                        finally
                        {
                            if (bmp != null) bmp.Dispose();
                            if (pngStream != null) pngStream.Dispose();
                        }
                    }
                    else if (kind == ItemKind.Link)
                    {
                        var url = path ?? text ?? "";
                        var data = new System.Windows.Forms.DataObject();
                        data.SetData(System.Windows.Forms.DataFormats.UnicodeText, url);
                        data.SetData(System.Windows.Forms.DataFormats.Text, url);
                        clip.Mute();
                        bool ok = SetWinFormsClipboard(data);
                        Diag("copy", "link ok=" + ok + " len=" + url.Length);
                    }
                    else
                    {
                        var txt = text ?? "";
                        var data = new System.Windows.Forms.DataObject();
                        data.SetData(System.Windows.Forms.DataFormats.UnicodeText, txt);
                        data.SetData(System.Windows.Forms.DataFormats.Text, txt);
                        clip.Mute();
                        bool ok = SetWinFormsClipboard(data);
                        Diag("copy", "note ok=" + ok + " len=" + txt.Length);
                    }
                }
                catch (Exception ex) { Diag("copy", "err " + ex.Message); }
            });
        }

        public void OpenItem(LineItem item)
        {
            try
            {
                if (item.Kind == ItemKind.Link) System.Diagnostics.Process.Start(item.Path);
                else if (item.Kind == ItemKind.Note) EditNote(item);
                else if (File.Exists(item.Path)) System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(item.Path) { UseShellExecute = true });
            }
            catch { }
        }

        void EditNote(LineItem item)
        {
            var editor = new NoteEditor(item.Text, false);
            if (editor.ShowDialog() == true)
            {
                item.Text = editor.Result;
                store.Save();
                Rebuild();
            }
        }

        void SaveAs(LineItem item)
        {
            var dlg = new Microsoft.Win32.SaveFileDialog
            {
                FileName = item.FileName,
                Filter = Loc.ImageFilter + "|*.png;*.jpg;*.jpeg;*.gif;*.bmp|" + Loc.AllFilesFilter + "|*.*",
            };
            if (dlg.ShowDialog() == true)
            {
                try { File.Copy(item.Path, dlg.FileName, true); } catch { }
            }
        }

        public void RemoveWithUndo(IEnumerable<LineItem> items)
        {
            var list = new List<LineItem>(items);
            if (list.Count == 0) return;
            undoStack.Add(list);
            if (undoStack.Count > 40) undoStack.RemoveAt(0);
            store.RemoveMany(list, true);
            Rebuild();
        }

        /// <summary>Takes everything off the line in one click (can still be restored with Ctrl+Alt+Z).</summary>
        public void ClearAll()
        {
            if (store.Items.Count == 0) return;
            if (searchHost.Visibility == Visibility.Visible)
            {
                searchBox.Text = "";
                filter = "";
                searchHost.Visibility = Visibility.Collapsed;
            }
            scrollOffset = 0;
            ClearSelection();
            RemoveWithUndo(new List<LineItem>(store.Items));
        }

        public void Undo()
        {
            if (undoStack.Count == 0) return;
            var batch = undoStack[undoStack.Count - 1];
            undoStack.RemoveAt(undoStack.Count - 1);
            bool anyRestored = false;
            foreach (var item in batch)
            {
                if (item.Kind == ItemKind.Photo && !string.IsNullOrEmpty(item.Path) && !File.Exists(item.Path))
                {
                    if (!item.RestoreFile())
                    {
                        if (Message != null) Message(Loc.GoneFromTrash);
                        continue;
                    }
                }
                knownIds.Remove(item.Id);
                store.Items.Add(item);
                anyRestored = true;
            }
            if (!anyRestored) return;
            store.Sort();
            store.Save();
            Rebuild();
        }

        public void AddNote()
        {
            var editor = new NoteEditor("", true);
            if (editor.ShowDialog() == true)
            {
                var item = store.HangNote(editor.Result);
                if (item != null) Chime.Play();
            }
        }

        public void FocusSearch()
        {
            summoned = true;
            Reveal(true);
        }

        void OnKey(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Escape)
            {
                if (searchHost.Visibility == Visibility.Visible)
                {
                    searchBox.Text = "";
                    filter = "";
                    searchHost.Visibility = Visibility.Collapsed;
                }
                else HideLine();
                e.Handled = true;
            }
            else if (e.Key == Key.Delete)
            {
                var sel = SelectedItems();
                if (sel.Count > 0) { RemoveWithUndo(sel); e.Handled = true; }
            }
            else if (e.Key == Key.A && (Keyboard.Modifiers & ModifierKeys.Control) != 0)
            {
                foreach (var v in views) { v.Selected = true; v.InvalidateVisual(); }
                e.Handled = true;
            }
            else if (e.Key == Key.F && (Keyboard.Modifiers & ModifierKeys.Control) != 0)
            {
                FocusSearch();
                e.Handled = true;
            }
            else if (e.Key == Key.Left)
            {
                ScrollBy(-1);
                e.Handled = true;
            }
            else if (e.Key == Key.Right)
            {
                ScrollBy(1);
                e.Handled = true;
            }
        }

        void SearchKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Escape)
            {
                searchBox.Text = "";
                filter = "";
                searchHost.Visibility = Visibility.Collapsed;
                e.Handled = true;
            }
            else if (e.Key == Key.Enter)
            {
                if (views.Count > 0) { CopyItem(views[0].Item); views[0].FlashCopied(); }
                e.Handled = true;
            }
        }

        protected override void OnMouseWheel(MouseWheelEventArgs e)
        {
            base.OnMouseWheel(e);
            double spacing = Layout.Spacing(Layout.Scale(Settings.LineSize));
            int dir = Math.Sign(e.Delta);
            scrollOffset = Math.Max(0, scrollOffset - dir * spacing * 0.8);
            Rebuild();
            foreach (var v in views) v.Nudge(-dir * 22.0, -dir * 1.0);
            e.Handled = true;
        }

        void OnDrop(object sender, DragEventArgs e)
        {
            try
            {
                if (e.Data.GetDataPresent(DataFormats.FileDrop))
                {
                    var files = e.Data.GetData(DataFormats.FileDrop) as string[];
                    if (files != null)
                    {
                        foreach (var f in files)
                        {
                            if (!File.Exists(f) || !LineStore.IsImage(f)) continue;
                            var item = store.HangImageFile(f, false, true);
                            if (item != null) Chime.Play();
                        }
                    }
                    return;
                }
                if (e.Data.GetDataPresent(DataFormats.UnicodeText))
                {
                    var text = (e.Data.GetData(DataFormats.UnicodeText) as string ?? "").Trim();
                    if (text.Length == 0) return;
                    if (LineStore.LooksLikeLink(text)) store.HangLink(text, text);
                    else store.HangNote(text);
                }
            }
            catch { }
        }

        // ---- hotkeys from the app -------------------------------------------

        public void OnHotkey(int id)
        {
            switch (id)
            {
                case 1: ToggleReveal(); break;
                case 2: FocusSearch(); break;
                case 3: Undo(); Reveal(false); break;
                case 4:
                    summoned = true;
                    Reveal(false);
                    RunWhenDown(() => AskForMenu());
                    break;
                case 5: ScrollBy(-1); break;
                case 6: ScrollBy(1); break;
            }
        }

        public void Retheme() { Theme.Forget(); Paint(); }

        public void RefreshWatchers() { ApplyScale(); }

        public void RefreshLanguage()
        {
            if (menuButton != null) menuButton.ToolTip = Loc.Menu + "  (Ctrl+Alt+M)";
            if (menuLabel != null) menuLabel.Text = Loc.Menu;
            emptyHint.Text = string.IsNullOrEmpty(filter) ? Loc.Hint : Loc.EmptySearch;
            foreach (var v in views) v.InvalidateVisual();
        }
    }
}
