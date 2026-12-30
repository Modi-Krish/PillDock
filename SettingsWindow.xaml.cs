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
        internal const int UpdatesPage = 7;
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
        internal static ResourceDictionary Look() => (ResourceDictionary)Application.LoadComponent(new Uri("/PillDock;component/SettingsLook.xaml", UriKind.Relative));
        void Preview_Changed(object sender, RoutedEventArgs e) => PreviewChanged?.Invoke();

        void Nav_Changed(object sender, SelectionChangedEventArgs e)
        {
            Page.Children.Clear(); if (e != null) Scroller.ScrollToTop();
            switch (Nav.SelectedIndex)
            {
                case 0:
                    // Our dock and the Windows taskbar in our glass follow the same settings; what only one of them can do is only shown there.
                    bool ours = settings.Taskbar == TaskbarKind.Dock; Card("Taskbar"); Kind(); if (settings.Taskbar == TaskbarKind.Windows) { Note(Pc.GlassTaskbar ? "Choose PillDock or Windows in glass to change how it looks." : "Choose PillDock to change how it looks."); break; }
                    if (ours) { Card("Shape"); Shapes(false); When(nameof(Settings.DockHill), true, () => Slide("Slope", nameof(Settings.DockSlope), 40, 320, "{0:0}%", "Low is steep, high is long and soft.")); }
                    Card(ours ? "Dock" : "Behaviour"); Toggle("Hide automatically", ours ? "Slides away until you rest the pointer on the bottom edge. Off keeps it there all the time." : "Slides away until you rest the pointer on the bottom edge. This is the setting of Windows itself, and it goes back to what it was when the glass goes.", nameof(Settings.DockAutoHide));
                    if (ours) When(nameof(Settings.DockAutoHide), false, () =>
                    {
                        Toggle("Keep windows above the dock", "Maximised windows end above it, so it never covers their buttons. Off lets it float over them.", nameof(Settings.DockRoom));
                        When(nameof(Settings.DockRoom), true, () => Toggle("Carry on the app's colour", "The strip beside the dock takes the colour at the bottom of the window above it. Off shows your wallpaper there.", nameof(Settings.DockBlend)));
                    });
                    Card("Size and position"); Slide("Height", nameof(Settings.DockHeight), 44, 104, "{0:0} px"); Slide("Icon size", nameof(Settings.IconSize), 20, 72, "{0:0} px");
                    Slide("Minimum width", nameof(Settings.DockWidth), 0, 1800, "{0:0} px", "At 0 it fits its icons."); if (ours) When(nameof(Settings.DockHill), false, Below); else Below(); void Below() => Slide("Space below", nameof(Settings.DockMargin), 0, 60, "{0:0} px");
                    Card("Icons"); Toggle("Magnify on hover", "Icons swell under the pointer, like the Mac dock.", nameof(Settings.Magnify)); if (ours) { Toggle("Show open windows", "Rest on an app to see a small live picture of each window it has open.", nameof(Settings.Previews)); Toggle("Search button", null, nameof(Settings.ShowSearch)); }
                    Card("Start"); Toggle("Show the linked phone", "Your phone's battery, shortcuts and latest items beside Start, from Phone Link.", nameof(Settings.ShowPhone));
                    if (ours) Note("Right-click an icon in the dock to pin, unpin or move it."); break;
                case 1:
                    Card("Shape"); Shapes(true); When(nameof(Settings.StatusHill), true, () => Slide("Slope", nameof(Settings.StatusSlope), 40, 320, "{0:0}%", "Low is steep, high is long and soft."));
                    Card("Status pill"); Toggle("Show the status pill", "Notifications, Bluetooth, Wi-Fi, volume, battery, date and time.", nameof(Settings.StatusEnabled));
                    Toggle("Hide automatically", "Slides away until you rest the pointer on the top edge where it sits. Off keeps it there all the time.", nameof(Settings.StatusAutoHide));
                    When(nameof(Settings.StatusAutoHide), false, () =>
                    {
                        Toggle("Keep windows below it", "Maximised windows begin below it, so it never covers their tabs and buttons. Off lets it float over them.", nameof(Settings.StatusRoom));
                        When(nameof(Settings.StatusRoom), true, () => Toggle("Carry on the app's colour", "The strip beside it takes the colour at the top of the window below. Off shows your wallpaper there.", nameof(Settings.StatusBlend)));
                    });
                    Toggle("Camera and microphone", "A sign in the pill while a program uses one of them.", nameof(Settings.ShowSenses));
                    Toggle("Show what just changed", "The volume, the charger, a USB drive or a finished download, for a moment.", nameof(Settings.ShowMoments));
                    Toggle("Show what is playing", "The song in the pill, and its card above your notifications.", nameof(Settings.ShowMedia));
                    Choice("Full-screen player", "Appears by itself when you leave the PC alone while music plays. Esc or a click beside it closes it.", settings.PlayerAfter, v => settings.PlayerAfter = v, v => v switch { PlayerWait.Never => "Never", PlayerWait.TwoMinutes => "2 min", _ => "5 min" });
                    Card("Notifications"); Toggle("Show new notifications in glass", "They drop down from the top with the same buttons Windows gives them. Off leaves them to Windows.", nameof(Settings.NoticePopups)); When(nameof(Settings.NoticePopups), true, () => Choice("Sound", "For apps that send theirs silently. The others keep the sound of Windows.", settings.NoticeSound, v => { settings.NoticeSound = v; Chime.Play(v); })); Hush();
                    Card("Size and position"); Slide("Height", nameof(Settings.StatusHeight), 28, 60, "{0:0} px"); When(nameof(Settings.StatusHill), false, () => Slide("Space above", nameof(Settings.StatusTop), 0, 80, "{0:0} px"));
                    Choice("Position", "In the middle of the top edge, or in its right corner.", settings.StatusPlace, v => { settings.StatusPlace = v; Nav_Changed(null, null); });
                    if (settings.StatusPlace == PillPlace.Right) Slide("Space to the right", nameof(Settings.StatusRight), 0, 400, "{0:0} px"); break;
                case 2:
                    Card("PillDock Files"); Toggle("Open from the folder icon in the dock", "Off opens File Explorer from there.", nameof(Settings.FilesFromDock)); DefaultFiles(); Buttons(("Open PillDock Files", () => Files.FilesApp.Launch()));
                    Card("Good to know"); foreach (var (keys, what) in new[] { ("Space", "Look into a file without opening it"), ("Ctrl+F", "Search here; Enter also looks in all folders below"), ("Ctrl+T", "New tab"), ("Ctrl+Shift+D", "Two folders side by side"), ("F2", "Rename, also many at once"), ("Ctrl+Z", "Take back what was moved, renamed or deleted") }) Row(what, null, new TextBlock { Text = keys, Foreground = (Brush)Resources["Quiet"] }); break;
                case 3:
                    Card("Instead of Windows"); Toggle("Start with the Windows key", "Off gives the key back to the Windows Start menu.", nameof(Settings.WindowsKey)); Toggle("Alt+Tab", "All open windows as live pictures in glass.", nameof(Settings.SwitchWindows)); Toggle("Emoji with Win and .", null, nameof(Settings.EmojiKey)); Toggle("What you copied with Win+V", null, nameof(Settings.ClipKey));
                    Card("Privacy"); Toggle("Remember what I copy", "The last 25 things, in memory only. What password managers mark as private is never kept.", nameof(Settings.ClipHistory)); Note("While a program with administrator rights is in front, Windows answers these keys itself."); break;
                case 4:
                    Card("Theme"); Choice("Glass", "Adaptive picks light or dark from what is behind each pill.", settings.Theme, v => settings.Theme = v);
                    Card("Material"); Slide("Transparency", nameof(Settings.Transparency), 0, 100, "{0:0}%"); Slide("Extra blur", nameof(Settings.Blur), 0, 100, "{0:0}%", "Added to the blur Windows always applies.");
                    Slide("Shadow", nameof(Settings.Shadow), 0, 100, "{0:0}%"); Toggle("Glass border", null, nameof(Settings.Border)); break;
                case 5:
                    Card("Movement"); Slide("Animation speed", nameof(Settings.AnimationSpeed), 40, 250, "{0:0}%"); Slide("Wait before showing", nameof(Settings.RevealDelay), 0, 1000, "{0:0} ms", "How long the pointer rests at the edge. Pushing on against the bottom edge brings the dock at once."); Slide("Wait before hiding", nameof(Settings.HideDelay), 100, 5000, "{0:0} ms");
                    Card("System"); Toggle("Show on every display", "Off shows the pills on the main display only.", nameof(Settings.AllDisplays)); StartWithWindows();
                    Card(null); Buttons(("Reset to defaults", settings.Reset), ("Exit PillDock", () => Application.Current.Shutdown())); break;
                case 6:
                    Card("Windows taskbar"); Kind(); if (!Pc.GlassTaskbar) { Note(NoGlass); TaskbarSettings(); break; } Slide("Corner roundness", nameof(Settings.Roundness), 20, 100, "{0:0}%"); Toggle("Magnify on hover", "Icons swell under the pointer, like in our dock.", nameof(Settings.Magnify));
                    Toggle("Tray and clock", "The status pill at the top already shows the time, Wi-Fi, volume and battery. Without that pill they always stay.", nameof(Settings.TaskbarTray)); Toggle("Weather and widgets", null, nameof(Settings.TaskbarWidgets));
                    Note("With the glass on, every button is still the one from Windows. Transparency, blur and shadow come from the Glass page. Light or dark follows Windows, so the clock stays readable.");
                    TaskbarSettings(); break;
            }
            if (Nav.SelectedIndex == UpdatesPage) Updates();
            Page.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(160)));
        }

        // ---- updates

        readonly System.Windows.Threading.DispatcherTimer watching = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) }; TextBlock news; Border filled; bool wired;
        // For the self-test.
        internal string News => news?.Text; internal Button CheckButton { get; private set; } internal Button RestartButton { get; private set; }

        void Updates()
        {
            if (!wired) { wired = true; Updater.Changed += Again; watching.Tick += (s, e) => Follow(); Closed += (s, e) => { Updater.Changed -= Again; watching.Stop(); }; }
            var u = Updater.State; Card("PillDock " + Setup.Version); news = new TextBlock { Foreground = (Brush)Resources["Quiet"], FontSize = 13, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 2) }; card.Children.Add(news);
            filled = new Border { Height = 4, CornerRadius = new CornerRadius(2), Background = (Brush)Resources["Accent"], HorizontalAlignment = HorizontalAlignment.Left, Width = 0 }; card.Children.Add(new Border { Height = 4, CornerRadius = new CornerRadius(2), Background = (Brush)Resources["Line"], Margin = new Thickness(0, 8, 0, 0), Child = filled, Visibility = Updater.Busy ? Visibility.Visible : Visibility.Collapsed });
            var row = new WrapPanel { Margin = new Thickness(0, 12, 0, 12) }; CheckButton = new Button { Content = Updater.Busy ? "Looking\u2026" : "Check now", IsEnabled = !Updater.Busy, Margin = new Thickness(0, 0, 10, 0) }; CheckButton.Click += (s, e) => _ = Updater.Check(true); RestartButton = null;
            if (Updater.Ready) { RestartButton = new Button { Content = "Update now", Margin = new Thickness(0, 0, 10, 0) }; RestartButton.SetResourceReference(StyleProperty, "Primary"); RestartButton.Click += (s, e) => ((App)Application.Current).UpdateNow(); row.Children.Add(RestartButton); }
            row.Children.Add(CheckButton); if (Updater.Newer && !Updater.CanInstall) { var get = new Button { Content = "Open the download page" }; get.Click += (s, e) => Overlays.Parts.Open(Updater.Page + "/releases/latest"); row.Children.Add(get); } card.Children.Add(row);
            Toggle("Update automatically", "Looks for a new version every few hours and installs it when you are not using the PC.", nameof(Settings.AutoUpdate)); Follow(); if (Updater.Busy) watching.Start(); else watching.Stop();
            if (!string.IsNullOrWhiteSpace(u.Notes)) { Card(Updater.Newer ? "New in " + u.Latest : "What's new"); var n = WelcomeWindow.Write(u.Notes); n.Margin = new Thickness(0, 10, 0, 6); card.Children.Add(n); }
            Card("About"); Buttons(("Website", () => Overlays.Parts.Open(Updater.Site)), ("Source code", () => Overlays.Parts.Open(Updater.Page)), ("Terms", () => new Window { Title = "PillDock terms", Owner = this, Width = 620, Height = 640, WindowStartupLocation = WindowStartupLocation.CenterOwner, ShowInTaskbar = false, Background = Background, Foreground = Foreground, FontFamily = FontFamily, Resources = Look(), Content = new ScrollViewer { Padding = new Thickness(26, 20, 20, 20), VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = WelcomeWindow.Write(Terms.Text) } }.Show()));
        }
        void Again() { if (Nav.SelectedIndex == UpdatesPage) Nav_Changed(null, null); }
        void Follow()
        {
            var u = Updater.State; double done = Updater.Progress; if (filled?.Parent is Border b && b.ActualWidth > 0) filled.Width = b.ActualWidth * done;
            news.Text = Updater.Busy ? done > 0 ? $"Downloading the new version, {done:0%}" : "Asking GitHub for the newest version" : u.Error != null ? u.Error + ". It is tried again later." : Updater.Ready ? $"Version {u.Latest} is ready. It installs by itself when you step away, or right now if you like." : Updater.Newer && u.Skip == u.Latest ? $"Version {u.Latest} didn't start properly here, so PillDock went back to this one." : Updater.Newer ? $"Version {u.Latest} is out." + (Updater.CanInstall ? "" : Setup.OneFile ? " PillDock can't write to its folder, so please replace the file yourself." : " This copy was built from source, so it doesn't update itself.") : u.Checked == default ? "Not checked yet" : "You have the newest version. Last checked " + char.ToLower(Catalog.When(u.Checked)[0]) + Catalog.When(u.Checked).Substring(1) + ".";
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
            if (card.Children.Count > 0 || card.Parent is StackPanel) card.Children.Add(new Border { Height = 1, Background = (Brush)Resources["Line"] });
            card.Children.Add(row); AutomationProperties.SetName(control, title);
        }

        // Rows that only mean something while another setting is on, or off.
        void When(string property, bool on, Action rows)
        {
            var outer = card; var inner = new StackPanel(); outer.Children.Add(inner); card = inner; rows(); card = outer; inner.SetBinding(VisibilityProperty, new Binding(property) { Converter = new Same(v => (bool)v == on ? Visibility.Visible : Visibility.Collapsed, null) });
        }
        sealed class Same : IValueConverter
        {
            readonly Func<object, object> to, back; public Same(Func<object, object> to, Func<object, object> back) { this.to = to; this.back = back; }
            public object Convert(object v, Type t, object p, System.Globalization.CultureInfo c) => to(v); public object ConvertBack(object v, Type t, object p, System.Globalization.CultureInfo c) => back(v);
        }

        // The shapes of the dock or the status pill, each with a small drawing of itself at the edge of the screen.
        void Shapes(bool top)
        {
            var row = new System.Windows.Controls.Primitives.UniformGrid { Columns = 4, Margin = new Thickness(-4, 10, -4, 10) };
            foreach (DockShape shape in Enum.GetValues(typeof(DockShape)))
            {
                const double w = 104, h = 17, foot = 34; double side = shape switch { DockShape.Soft => 34, DockShape.Medium => 22, _ => 11 }, body = 44 + 2 * side; var ink = new SolidColorBrush(Color.FromRgb(226, 230, 238)); var fill = new SolidColorBrush(Color.FromArgb(52, 255, 255, 255));
                var draw = new DrawingGroup(); draw.Children.Add(new GeometryDrawing(Brushes.Transparent, null, new RectangleGeometry(new Rect(0, 0, w + 24, foot + 2)))); draw.Children.Add(new GeometryDrawing(null, new Pen(new SolidColorBrush(Color.FromRgb(92, 99, 114)), 1.4), new LineGeometry(new Point(0, foot + .7), new Point(w + 24, foot + .7)))); if (top) draw.Transform = new ScaleTransform(1, -1);
                if (shape == DockShape.Pill) draw.Children.Add(new GeometryDrawing(fill, new Pen(ink, 1.4), new RectangleGeometry(new Rect((w + 24 - 66) / 2, foot - h - 4, 66, h), h / 2, h / 2)));
                else { double left = (w + 24 - body) / 2; draw.Children.Add(new GeometryDrawing(fill, null, Glass.Slope.Hill(left, foot - h, body, h, side, 0, true))); draw.Children.Add(new GeometryDrawing(null, new Pen(ink, 1.4), Glass.Slope.Hill(left, foot - h, body, h, side, 0, false))); }
                for (int i = -1; i <= 1; i++) draw.Children.Add(new GeometryDrawing(ink, null, new EllipseGeometry(new Point((w + 24) / 2 + i * 12, foot - h / 2 - (shape == DockShape.Pill ? 4 : 0)), 2.6, 2.6)));
                string name = shape switch { DockShape.Pill => "Pill", DockShape.Soft => "Soft slope", DockShape.Medium => "Medium slope", _ => "Steep slope" };
                var face = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center }; face.Children.Add(new Image { Source = new DrawingImage(draw), Height = 38, Stretch = Stretch.Uniform }); face.Children.Add(new TextBlock { Text = name, FontSize = 12.5, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 5, 0, 1) });
                var r = new RadioButton { Content = face, GroupName = top ? "StatusShape" : "Shape", Margin = new Thickness(4, 0, 4, 0), HorizontalContentAlignment = HorizontalAlignment.Center }; AutomationProperties.SetName(r, name);
                r.SetBinding(RadioButton.IsCheckedProperty, new Binding(top ? nameof(Settings.StatusShape) : nameof(Settings.Shape)) { Converter = new Same(v => shape.Equals(v), v => (bool)v ? shape : Binding.DoNothing) }); row.Children.Add(r);
            }
            card.Children.Add(row);
        }

        void Toggle(string title, string hint, string property) { var c = new CheckBox(); c.SetBinding(CheckBox.IsCheckedProperty, new Binding(property)); Row(title, hint, c); }

        void Slide(string title, string property, double min, double max, string format, string hint = null)
        {
            var s = new Slider { Minimum = min, Maximum = max, Width = 200, SmallChange = (max - min) / 50, LargeChange = (max - min) / 10 }; s.SetBinding(Slider.ValueProperty, new Binding(property));
            var v = new TextBlock { Width = 62, TextAlignment = TextAlignment.Right, Foreground = (Brush)Resources["Quiet"], VerticalAlignment = VerticalAlignment.Center }; v.SetBinding(TextBlock.TextProperty, new Binding(property) { StringFormat = format });
            var both = new StackPanel { Orientation = Orientation.Horizontal }; both.Children.Add(s); both.Children.Add(v); Row(title, hint, both); AutomationProperties.SetName(s, title);
        }

        // Which taskbar there is: ours, the one from Windows in our glass, or the plain one.
        void Kind() => Choice("Use", settings.Taskbar switch { TaskbarKind.Dock => "PillDock's own dock takes the place of the Windows taskbar.", TaskbarKind.Glass => "The Windows taskbar with PillDock's glass.", _ => "The Windows taskbar as it comes." }, settings.Taskbar, v => { settings.Taskbar = v; Dispatcher.BeginInvoke(new Action(() => Nav_Changed(null, null))); }, v => v switch { TaskbarKind.Dock => "PillDock", TaskbarKind.Glass => Pc.GlassTaskbar ? "Windows in glass" : null, _ => "Plain Windows" });
        void TaskbarSettings() { Card(null); Buttons(("Windows taskbar settings", () => Process.Start(new ProcessStartInfo("ms-settings:taskbar") { UseShellExecute = true }))); }
        static string NoGlass => !Pc.Eleven ? "Glass for the Windows taskbar itself needs Windows 11. PillDock's own dock has the same glass and works here too."
            : "This PC has an ARM processor, and this PillDock is the one for Intel and AMD. Glass for the Windows taskbar comes with the ARM version, which the next update brings by itself.";

        void Choice<T>(string title, string hint, T now, Action<T> pick, Func<T, string> name = null) where T : struct, Enum
        {
            var bar = new StackPanel { Orientation = Orientation.Horizontal };
            foreach (T t in Enum.GetValues(typeof(T)))
            {
                string label = name == null ? t.ToString() : name(t); if (label == null) continue; // not on this PC
                var r = new RadioButton { Content = label, GroupName = typeof(T).Name, IsChecked = t.Equals(now) }; r.Checked += (s, e) => pick(t); bar.Children.Add(r);
            }
            Row(title, hint, new Border { Background = (Brush)Resources["Line"], CornerRadius = new CornerRadius(10), Padding = new Thickness(3), Child = bar });
        }

        // Do not disturb, with how long it still lasts.
        bool hears;
        void Hush()
        {
            if (!hears) { hears = true; Quiet.Changed += Heard; Closed += (s, e) => Quiet.Changed -= Heard; Quiet.Look(); }
            var c = new CheckBox { IsChecked = Quiet.On }; c.Click += (s, e) => _ = c.IsChecked == true ? Quiet.Begin(null) : Quiet.Stop(); Row("Do not disturb", Quiet.On ? Quiet.Words + ". New notifications wait quietly in the list." : "New notifications wait quietly in the list. Choose a time and it ends by itself.", c);
            var row = new WrapPanel { Margin = new Thickness(0, 0, 0, 10) }; foreach (var (name, brief, end) in Quiet.Choices) if (end() is DateTime) { var b = new Button { Content = brief, Margin = new Thickness(0, 0, 8, 0) }; AutomationProperties.SetName(b, "Do not disturb: " + name); b.Click += (s, e) => _ = Quiet.Begin(end()); row.Children.Add(b); } card.Children.Add(row);
        }
        void Heard() { if (Nav.SelectedIndex == 1) Nav_Changed(null, null); }

        void StartWithWindows()
        {
            var c = new CheckBox { IsChecked = Startup.Enabled }; c.Click += (s, e) => { Startup.Enabled = c.IsChecked == true; c.IsChecked = Startup.Enabled; };
            Row("Start with Windows", null, c);
        }

        // This changes how Windows opens folders, so it is only done when somebody asks for it here.
        void DefaultFiles()
        {
            bool here = Setup.Installed; var c = new CheckBox { IsChecked = Files.Default.On, IsEnabled = here || Files.Default.On }; c.Click += (s, e) => { try { Files.Default.Set(c.IsChecked == true); } catch (Exception ex) when (ex is UnauthorizedAccessException || ex is System.IO.IOException || ex is System.Security.SecurityException) { Log.Error("default", ex); } c.IsChecked = Files.Default.On; };
            Row("Open all folders in PillDock Files", here ? "Also Win+E, the Recycle Bin and “show in folder” in other programs. Off brings File Explorer back." : "Only for an installed PillDock.", c);
        }

        void Buttons(params (string text, Action run)[] all)
        {
            var row = new WrapPanel { Margin = new Thickness(0, 10, 0, 10) };
            foreach (var (text, run) in all) { var b = new Button { Content = text, Margin = new Thickness(0, 0, 10, 0) }; b.Click += (s, e) => { run(); if (IsLoaded) Nav_Changed(null, null); }; row.Children.Add(b); }
            card.Children.Add(row);
        }
    }
}
