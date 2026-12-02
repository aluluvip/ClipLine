using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace ClipLine
{
    /// <summary>A small window for writing or changing a note.</summary>
    public class NoteEditor : Window
    {
        readonly TextBox box;
        public string Result { get; private set; }

        public NoteEditor(string initial, bool isNew)
        {
            Title = isNew ? Loc.NewNoteTitle : Loc.EditNote;
            WindowStyle = WindowStyle.ToolWindow;
            ResizeMode = ResizeMode.CanResize;
            Width = 380;
            Height = 260;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            Background = Theme.Brush(Theme.IsDark ? Color.FromRgb(0x24, 0x24, 0x2C) : Colors.White);
            ShowInTaskbar = false;
            Topmost = true;

            var grid = new Grid { Margin = new Thickness(14) };
            grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            box = new TextBox
            {
                Text = initial ?? "",
                AcceptsReturn = true,
                TextWrapping = TextWrapping.Wrap,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Foreground = Theme.Brush(Theme.Text),
                FontSize = 13,
                Padding = new Thickness(2),
            };
            Grid.SetRow(box, 0);
            grid.Children.Add(box);

            var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 10, 0, 0) };
            var cancel = MakeButton(Loc.Cancel, false);
            cancel.Click += (s, e) => { DialogResult = false; Close(); };
            var ok = MakeButton(isNew ? Loc.HangIt : Loc.Save, true);
            ok.Click += (s, e) => { Result = box.Text; DialogResult = true; Close(); };
            row.Children.Add(cancel);
            row.Children.Add(ok);
            Grid.SetRow(row, 1);
            grid.Children.Add(row);

            Content = grid;
            Loaded += (s, e) => { box.Focus(); box.CaretIndex = box.Text.Length; };
            PreviewKeyDown += (s, e) =>
            {
                if (e.Key == Key.Escape) { DialogResult = false; Close(); }
                if (e.Key == Key.Enter && Keyboard.Modifiers == ModifierKeys.Control) { Result = box.Text; DialogResult = true; Close(); }
            };
        }

        static Button MakeButton(string text, bool primary)
        {
            var b = new Button
            {
                Content = text,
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
