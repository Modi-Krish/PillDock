using System;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;

namespace PillDock
{
    // The first thing a new user sees: what PillDock is, its terms, and two choices. Nothing on the PC changes until "Accept" is pressed.
    sealed class WelcomeWindow : Window
    {
        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int attr, ref int value, int size);
        bool working; readonly CheckBox start = new CheckBox { IsChecked = true }, updates = new CheckBox { IsChecked = true };
        public bool Installs { get; } public bool WithWindows => start.IsChecked == true; public bool Updates => updates.IsChecked == true; public Button Accept { get; } public Button Decline { get; } public ScrollViewer Reading { get; }
        public Func<System.Threading.Tasks.Task> Install; // done while the window still shows that something happens

        public WelcomeWindow(bool installs, bool withWindows = true, bool changed = false)
        {
            Installs = installs; start.IsChecked = withWindows; Title = "Welcome to PillDock"; Width = 860; Height = 640; ResizeMode = ResizeMode.NoResize; WindowStartupLocation = WindowStartupLocation.CenterScreen; UseLayoutRounding = true; FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI"); FontSize = 14; Foreground = Hex("#F3F4F7"); Background = Hex("#17191F"); Icon = Picture(32);
            Resources.MergedDictionaries.Add(SettingsWindow.Look());
            SourceInitialized += (s, e) => { var h = new WindowInteropHelper(this).Handle; int on = 1, colour = 0x1F1917; DwmSetWindowAttribute(h, 20, ref on, 4); DwmSetWindowAttribute(h, 35, ref colour, 4); };

            var all = new Grid(); all.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(300) }); all.ColumnDefinitions.Add(new ColumnDefinition()); Content = all;
            var side = new Border { Background = new LinearGradientBrush(new GradientStopCollection { new GradientStop(Color.FromRgb(20, 30, 58), 0), new GradientStop(Color.FromRgb(94, 44, 74), .6), new GradientStop(Color.FromRgb(196, 92, 62), 1) }, 62), Child = Greeting() }; all.Children.Add(side);

            var right = new DockPanel { Margin = new Thickness(30, 26, 30, 24) }; Grid.SetColumn(right, 1); all.Children.Add(right);
            var title = new TextBlock { Text = changed ? "The terms have changed" : "Before you start", FontSize = 22, FontWeight = FontWeights.SemiBold }; DockPanel.SetDock(title, Dock.Top); right.Children.Add(title); var lead = new TextBlock { TextWrapping = TextWrapping.Wrap, Text = changed ? "PillDock can now clean up your PC and change the settings of Windows, so please read them again. Until you accept, your Windows taskbar is there as usual." : "Please read the terms. They are short and in plain words.", Foreground = Hex("#A3A9B6"), Margin = new Thickness(0, 4, 0, 14) }; DockPanel.SetDock(lead, Dock.Top); right.Children.Add(lead);
            Decline = new Button { Content = "Decline", MinWidth = 104 }; Accept = new Button { Content = installs ? "Accept and install" : "Accept", MinWidth = 168, FontWeight = FontWeights.SemiBold, Margin = new Thickness(10, 0, 0, 0), Background = Hex("#4C9BFF") }; Accept.SetResourceReference(StyleProperty, "Primary"); Decline.Click += (s, e) => { DialogResult = false; }; Accept.Click += async (s, e) =>
            {
                if (Install != null) { Accept.IsEnabled = Decline.IsEnabled = start.IsEnabled = updates.IsEnabled = false; Accept.Content = "Installing\u2026"; working = true; try { await Install(); } finally { working = false; } }
                DialogResult = true;
            };
            Closing += (s, e) => e.Cancel = working;
            var foot = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 16, 0, 0) }; foot.Children.Add(Decline); foot.Children.Add(Accept); DockPanel.SetDock(foot, Dock.Bottom); right.Children.Add(foot);
            var choices = new StackPanel { Margin = new Thickness(0, 14, 0, 0) }; choices.Children.Add(Choice(updates, "Update automatically", "New versions install by themselves when you're away.")); choices.Children.Add(Choice(start, "Start with Windows", null)); DockPanel.SetDock(choices, Dock.Bottom); right.Children.Add(choices);
            Reading = new ScrollViewer { Content = Write(Terms.Text), VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Padding = new Thickness(18, 12, 14, 12) }; AutomationProperties.SetName(Reading, "Terms"); right.Children.Add(new Border { Background = Hex("#22252D"), CornerRadius = new CornerRadius(14), Child = Reading });
            Reading.Focusable = true; Loaded += (s, e) => { Activate(); Reading.Focus(); }; // there is no default button: a stray Enter must not accept anything
        }

        static SolidColorBrush Hex(string c) { var b = (SolidColorBrush)new BrushConverter().ConvertFromString(c); b.Freeze(); return b; }
        internal static BitmapSource Picture(int side) { var d = BitmapDecoder.Create(new Uri("pack://application:,,,/PillDock;component/Assets/PillDock.ico"), BitmapCreateOptions.None, BitmapCacheOption.OnLoad); BitmapFrame best = null; foreach (var f in d.Frames) if (best == null || f.PixelWidth >= side && (best.PixelWidth < side || f.PixelWidth < best.PixelWidth)) best = f; return best; }

        FrameworkElement Greeting()
        {
            var all = new DockPanel { Margin = new Thickness(28, 34, 28, 30) }; var top = new StackPanel(); DockPanel.SetDock(top, Dock.Top); all.Children.Add(top);
            top.Children.Add(new Image { Source = Picture(128), Width = 76, Height = 76, HorizontalAlignment = HorizontalAlignment.Left }); top.Children.Add(new TextBlock { Text = "PillDock", FontSize = 34, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 16, 0, 2) });
            top.Children.Add(new TextBlock { Text = "A glass dock, status pill and Start for Windows.", TextWrapping = TextWrapping.Wrap, Opacity = .86, FontSize = 15 });
            var hints = new StackPanel { VerticalAlignment = VerticalAlignment.Bottom }; foreach (var (glyph, words) in new[] { ("\uE90E", "Rest the pointer on the bottom edge for the dock"), ("\uE823", "Rest it on the top edge for the status pill"), ("\uE71D", "Press the Windows key for Start") }) { var row = new DockPanel { Margin = new Thickness(0, 12, 0, 0) }; var g = new TextBlock { Text = glyph, FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"), FontSize = 17, Width = 32, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 1, 0, 0) }; DockPanel.SetDock(g, Dock.Left); row.Children.Add(g); row.Children.Add(new TextBlock { Text = words, TextWrapping = TextWrapping.Wrap, FontSize = 13.5, Opacity = .92 }); hints.Children.Add(row); }
            all.Children.Add(hints); int i = 0; foreach (UIElement e in new UIElement[] { top, hints }) { var move = new TranslateTransform(0, 14); e.RenderTransform = move; e.Opacity = 0; var wait = TimeSpan.FromMilliseconds(120 + 140 * i++); e.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(420)) { BeginTime = wait }); move.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(14, 0, TimeSpan.FromMilliseconds(520)) { BeginTime = wait, EasingFunction = new CubicEase() }); }
            return all;
        }

        static FrameworkElement Choice(CheckBox c, string title, string hint)
        {
            var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center }; words.Children.Add(new TextBlock { Text = title }); if (hint != null) words.Children.Add(new TextBlock { Text = hint, FontSize = 12, Foreground = Hex("#A3A9B6"), Margin = new Thickness(0, 1, 0, 0) });
            var row = new DockPanel { Margin = new Thickness(4, 6, 4, 6) }; c.VerticalAlignment = VerticalAlignment.Center; DockPanel.SetDock(c, Dock.Right); row.Children.Add(c); row.Children.Add(words); AutomationProperties.SetName(c, title); return row;
        }

        // Shows the simple Markdown the terms and release notes are written in: headings, lists, bold.
        internal static StackPanel Write(string text)
        {
            var all = new StackPanel(); const string quiet = "Read"; // the colours are those of the window it stands in
            foreach (var raw in text.Replace("\r", "").Split('\n'))
            {
                var line = raw.Trim(); if (line.Length == 0) continue; bool main = line.StartsWith("# "), head = line.StartsWith("## "), item = line.StartsWith("- ");
                var t = new TextBlock { TextWrapping = TextWrapping.Wrap, FontSize = main ? 17 : head ? 14.5 : 13, FontWeight = main || head ? FontWeights.SemiBold : FontWeights.Normal, LineHeight = main || head ? double.NaN : 19, Margin = new Thickness(0, head ? 12 : 0, 0, head ? 4 : item ? 5 : 7) }; t.SetResourceReference(TextBlock.ForegroundProperty, main || head ? "Ink" : quiet);
                string words = line.TrimStart('#', ' '); if (item) words = line.Substring(2); int at = 0; foreach (Match m in Regex.Matches(words, @"\*\*(.+?)\*\*|`(.+?)`|\[(.+?)\]\(.+?\)")) { t.Inlines.Add(words.Substring(at, m.Index - at)); var run = new Run(m.Groups[1].Value + m.Groups[2].Value + m.Groups[3].Value) { FontWeight = m.Groups[1].Success ? FontWeights.SemiBold : FontWeights.Normal }; run.SetResourceReference(TextElement.ForegroundProperty, m.Groups[1].Success ? "Ink" : quiet); t.Inlines.Add(run); at = m.Index + m.Length; } t.Inlines.Add(words.Substring(at));
                if (!item) { all.Children.Add(t); continue; } var row = new DockPanel(); var dot = new TextBlock { Text = "\u2022", Width = 14, FontSize = 13 }; dot.SetResourceReference(TextBlock.ForegroundProperty, quiet); DockPanel.SetDock(dot, Dock.Left); row.Children.Add(dot); row.Children.Add(t); all.Children.Add(row);
            }
            return all;
        }
    }
}
