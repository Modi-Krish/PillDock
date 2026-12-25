using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace PillDock
{
    public partial class SettingsWindow : Window
    {
        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int attr, ref int value, int size);

        readonly Settings settings;
        StackPanel card;
        public bool Preview => PreviewSwitch.IsChecked == true;
        public event Action PreviewChanged;

        public SettingsWindow(Settings s)
        {
            settings = s; DataContext = s; InitializeComponent(); Nav.SelectedIndex = 0;
            SourceInitialized += (a, b) =>
            {
                var h = new WindowInteropHelper(this).Handle; int on = 1, colour = 0x1F1917; // dark title bar in the window's own colour
                DwmSetWindowAttribute(h, 20, ref on, 4); DwmSetWindowAttribute(h, 35, ref colour, 4);
            };
        }
        void Preview_Changed(object sender, RoutedEventArgs e) => PreviewChanged?.Invoke();

        void Nav_Changed(object sender, SelectionChangedEventArgs e)
        {
            Page.Children.Clear(); Scroller.ScrollToTop();
            switch (Nav.SelectedIndex)
            {
                case 0:
                    Card("Dock"); Toggle("Show the glass dock", "Replaces the Windows taskbar while PillDock runs.", nameof(Settings.DockEnabled));
                    Toggle("Hide automatically", "Slides away until you rest the pointer on the bottom edge. Off keeps it there, floating over your windows.", nameof(Settings.DockAutoHide));
                    Card("Size and position"); Slide("Height", nameof(Settings.DockHeight), 44, 104, "{0:0} px"); Slide("Icon size", nameof(Settings.IconSize), 20, 72, "{0:0} px");
                    Slide("Minimum width", nameof(Settings.DockWidth), 0, 1800, "{0:0} px", "At 0 the dock fits its icons."); Slide("Space below", nameof(Settings.DockMargin), 0, 60, "{0:0} px");
                    Card("Icons"); Toggle("Magnify on hover", "Icons swell under the pointer, like the Mac dock.", nameof(Settings.Magnify)); Toggle("Show open windows", "Rest on an app to see a small live picture of each window it has open.", nameof(Settings.Previews)); Toggle("Search button", null, nameof(Settings.ShowSearch));
                    Card("Start"); Toggle("Open with the Windows key", "Off gives the key back to the Windows Start menu.", nameof(Settings.WindowsKey)); Toggle("Show the linked phone", "Your phone's battery, shortcuts and latest items beside Start, from Phone Link.", nameof(Settings.ShowPhone));
                    Note("Right-click an icon in the dock to pin, unpin or move it."); break;
                case 1:
                    Card("Status pill"); Toggle("Show the status pill", "Notifications, Bluetooth, Wi-Fi, volume, battery, date and time.", nameof(Settings.StatusEnabled));
                    Toggle("Hide automatically", "Slides away until you rest the pointer on the top edge where it sits.", nameof(Settings.StatusAutoHide));
                    Toggle("Show what is playing", "The song in the pill, and its card above your notifications.", nameof(Settings.ShowMedia));
                    Choice("Full-screen player", "Appears by itself when you leave the PC alone while music plays. Esc or a click beside it closes it.", settings.PlayerAfter, v => settings.PlayerAfter = v, v => v switch { PlayerWait.Never => "Never", PlayerWait.TwoMinutes => "2 min", _ => "5 min" });
                    Card("Size and position"); Slide("Height", nameof(Settings.StatusHeight), 28, 60, "{0:0} px"); Slide("Space above", nameof(Settings.StatusTop), 0, 80, "{0:0} px");
                    Choice("Position", "In the middle of the top edge, or in its right corner.", settings.StatusPlace, v => { settings.StatusPlace = v; Nav_Changed(null, null); });
                    if (settings.StatusPlace == PillPlace.Right) Slide("Space to the right", nameof(Settings.StatusRight), 0, 400, "{0:0} px"); break;
                case 2:
                    Card("Theme"); Choice("Glass", "Adaptive picks light or dark from what is behind each pill.", settings.Theme, v => settings.Theme = v);
                    Card("Material"); Slide("Transparency", nameof(Settings.Transparency), 0, 100, "{0:0}%"); Slide("Extra blur", nameof(Settings.Blur), 0, 100, "{0:0}%", "Added to the blur Windows always applies.");
                    Slide("Shadow", nameof(Settings.Shadow), 0, 100, "{0:0}%"); Toggle("Glass border", null, nameof(Settings.Border)); break;
                case 3:
                    Card("Movement"); Slide("Animation speed", nameof(Settings.AnimationSpeed), 40, 250, "{0:0}%"); Slide("Wait before showing", nameof(Settings.RevealDelay), 0, 1000, "{0:0} ms"); Slide("Wait before hiding", nameof(Settings.HideDelay), 100, 5000, "{0:0} ms");
                    Card("System"); Toggle("Show on every display", "Off shows the pills on the main display only.", nameof(Settings.AllDisplays)); StartWithWindows();
                    Card(null); Buttons(("Reset to defaults", settings.Reset), ("Exit PillDock", () => Application.Current.Shutdown())); break;
                case 4:
                    Note("These apply when the glass dock is switched off.");
                    Card("Trimmed taskbar"); Toggle("Trim the Windows taskbar into a pill", null, nameof(Settings.TrimTaskbar)); Toggle("Keep system tray and clock", null, nameof(Settings.ShowTray)); Toggle("Keep weather and widgets", null, nameof(Settings.ShowWidgets));
                    Slide("Corner roundness", nameof(Settings.Roundness), 0, 100, "{0:0}%"); Slide("Opacity", nameof(Settings.Opacity), 30, 100, "{0:0}%"); Slide("Side padding", nameof(Settings.Padding), 0, 60, "{0:0} px");
                    Card(null); Buttons(("Windows taskbar settings", () => Process.Start(new ProcessStartInfo("ms-settings:taskbar") { UseShellExecute = true }))); break;
            }
            Page.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(160)));
        }

        // ---- building blocks

        void Card(string title)
        {
            if (title != null) Page.Children.Add(new TextBlock { Text = title, FontWeight = FontWeights.SemiBold, Margin = new Thickness(4, Page.Children.Count == 0 ? 0 : 20, 0, 8) });
            card = new StackPanel(); Page.Children.Add(new Border { Background = (Brush)Resources["Card"], CornerRadius = new CornerRadius(14), Padding = new Thickness(18, 4, 18, 4), Margin = new Thickness(0, title == null ? 20 : 0, 0, 0), Child = card });
        }
        void Note(string text) => Page.Children.Add(new TextBlock { Text = text, Foreground = (Brush)Resources["Quiet"], FontSize = 13, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(4, 12, 0, 0) });

        void Row(string title, string hint, FrameworkElement control)
        {
            var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 18, 0) };
            words.Children.Add(new TextBlock { Text = title });
            if (hint != null) words.Children.Add(new TextBlock { Text = hint, FontSize = 12, Foreground = (Brush)Resources["Quiet"], TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0) });
            var row = new DockPanel { Margin = new Thickness(0, 11, 0, 11) }; DockPanel.SetDock(control, Dock.Right); control.VerticalAlignment = VerticalAlignment.Center;
            row.Children.Add(control); row.Children.Add(words);
            if (card.Children.Count > 0) card.Children.Add(new Border { Height = 1, Background = (Brush)Resources["Line"] });
            card.Children.Add(row); AutomationProperties.SetName(control, title);
        }

        void Toggle(string title, string hint, string property) { var c = new CheckBox(); c.SetBinding(CheckBox.IsCheckedProperty, new Binding(property)); Row(title, hint, c); }

        void Slide(string title, string property, double min, double max, string format, string hint = null)
        {
            var s = new Slider { Minimum = min, Maximum = max, Width = 200, SmallChange = (max - min) / 50, LargeChange = (max - min) / 10 }; s.SetBinding(Slider.ValueProperty, new Binding(property));
            var v = new TextBlock { Width = 62, TextAlignment = TextAlignment.Right, Foreground = (Brush)Resources["Quiet"], VerticalAlignment = VerticalAlignment.Center }; v.SetBinding(TextBlock.TextProperty, new Binding(property) { StringFormat = format });
            var both = new StackPanel { Orientation = Orientation.Horizontal }; both.Children.Add(s); both.Children.Add(v); Row(title, hint, both); AutomationProperties.SetName(s, title);
        }

        void Choice<T>(string title, string hint, T now, Action<T> pick, Func<T, string> name = null) where T : struct, Enum
        {
            var bar = new StackPanel { Orientation = Orientation.Horizontal };
            foreach (T t in Enum.GetValues(typeof(T)))
            {
                var r = new RadioButton { Content = name?.Invoke(t) ?? t.ToString(), GroupName = typeof(T).Name, IsChecked = t.Equals(now) }; r.Checked += (s, e) => pick(t); bar.Children.Add(r);
            }
            Row(title, hint, new Border { Background = (Brush)Resources["Line"], CornerRadius = new CornerRadius(10), Padding = new Thickness(3), Child = bar });
        }

        void StartWithWindows()
        {
            var c = new CheckBox { IsChecked = Startup.Enabled }; c.Click += (s, e) => { Startup.Enabled = c.IsChecked == true; c.IsChecked = Startup.Enabled; };
            Row("Start with Windows", null, c);
        }

        void Buttons(params (string text, Action run)[] all)
        {
            var row = new WrapPanel { Margin = new Thickness(0, 10, 0, 10) };
            foreach (var (text, run) in all) { var b = new Button { Content = text, Margin = new Thickness(0, 0, 10, 0) }; b.Click += (s, e) => { run(); if (IsLoaded) Nav_Changed(null, null); }; row.Children.Add(b); }
            card.Children.Add(row);
        }
    }
}
