using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace ClipLine
{
    /// <summary>
    /// Asked once, on the first start: what you copy can hang too. Without this the three
    /// clipboard switches stay off and copying anything does nothing at all, which looks
    /// exactly like the app being broken. Mirrors the macOS build's offer.
    /// </summary>
    public class FirstRun : Window
    {
        public bool Accepted { get; private set; }
        public bool WantImages { get; private set; }
        public bool WantText { get; private set; }
        public bool WantLinks { get; private set; }
        public bool WantLogin { get; private set; }

        readonly CheckBox images;
        readonly CheckBox text;
        readonly CheckBox links;
        CheckBox login;

        public FirstRun(bool offerLogin)
        {
            Title = Loc.CopyOfferTitle;
            WindowStyle = WindowStyle.ToolWindow;
            ResizeMode = ResizeMode.NoResize;
            SizeToContent = SizeToContent.Height;
            Width = 460;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            Background = Theme.Brush(Theme.IsDark ? Color.FromRgb(0x24, 0x24, 0x2C) : Colors.White);
            Foreground = Theme.Brush(Theme.Text);
            ShowInTaskbar = false;
            Topmost = true;

            var stack = new StackPanel { Margin = new Thickness(20, 18, 20, 16) };

            stack.Children.Add(new TextBlock
            {
                Text = Loc.CopyOfferTitle,
                FontSize = 16,
                FontWeight = FontWeights.SemiBold,
                Foreground = Theme.Brush(Theme.Text),
                Margin = new Thickness(0, 0, 0, 8),
            });

            stack.Children.Add(new TextBlock
            {
                Text = Loc.CopyOfferBody,
                TextWrapping = TextWrapping.Wrap,
                FontSize = 12.5,
                LineHeight = 19,
                Foreground = Theme.Brush(Theme.Muted),
                Margin = new Thickness(0, 0, 0, 14),
            });

            images = Box(Loc.Images, true);
            text = Box(Loc.Text, true);
            links = Box(Loc.Links, true);
            stack.Children.Add(images);
            stack.Children.Add(text);
            stack.Children.Add(links);

            if (offerLogin)
            {
                login = Box(Loc.OpenAtLogin, true);
                login.Margin = new Thickness(0, 14, 0, 0);
                stack.Children.Add(login);
            }

            stack.Children.Add(new TextBlock
            {
                Text = Loc.CopyOfferFoot,
                TextWrapping = TextWrapping.Wrap,
                FontSize = 11.5,
                Foreground = Theme.Brush(Theme.Muted),
                Margin = new Thickness(0, 14, 0, 0),
            });

            var row = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Right,
                Margin = new Thickness(0, 16, 0, 0),
            };
            var notNow = MakeButton(Loc.NotNow, false);
            notNow.Click += (s, e) => { Accepted = false; Close(); };
            var turnOn = MakeButton(Loc.TurnOn, true);
            turnOn.Click += (s, e) => Accept();
            row.Children.Add(notNow);
            row.Children.Add(turnOn);
            stack.Children.Add(row);

            Content = stack;
            Loaded += (s, e) => { try { Activate(); turnOn.Focus(); } catch { } };
            PreviewKeyDown += (s, e) =>
            {
                if (e.Key == Key.Escape) { Accepted = false; Close(); }
                if (e.Key == Key.Enter) Accept();
            };
        }

        void Accept()
        {
            WantImages = images.IsChecked == true;
            WantText = text.IsChecked == true;
            WantLinks = links.IsChecked == true;
            WantLogin = login != null && login.IsChecked == true;
            Accepted = true;
            Close();
        }

        static CheckBox Box(string label, bool ticked)
        {
            return new CheckBox
            {
                Content = label,
                IsChecked = ticked,
                FontSize = 13,
                Margin = new Thickness(0, 0, 0, 7),
                Foreground = Theme.Brush(Theme.Text),
                Cursor = Cursors.Hand,
            };
        }

        static Button MakeButton(string label, bool primary)
        {
            var b = new Button
            {
                Content = label,
                Padding = new Thickness(16, 6, 16, 6),
                Margin = new Thickness(8, 0, 0, 0),
                BorderThickness = new Thickness(0),
                Background = primary ? Theme.Brush(Theme.Accent) : Theme.Brush(Color.FromArgb(20, 120, 120, 140)),
                Foreground = primary ? Brushes.White : Theme.Brush(Theme.Text),
                Cursor = Cursors.Hand,
            };
            return b;
        }
    }
}
