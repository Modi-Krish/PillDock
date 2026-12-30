using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using PillDock.Files;
using PillDock.Glass;

namespace PillDock.Overlays
{
    // The settings of Windows on our glass, in a light version: what one changes now and then is changed right here, and for the rest it opens the page of
    // Windows. It asks Windows how things are whenever a page opens and keeps nothing itself.
    sealed partial class PcSettings : IDisposable
    {
        static PcSettings open; public static PcSettings Open => open;
        public static void Show(Settings s, SystemInfo info, string page = "home") { if (open == null) { open = new PcSettings(s, info); open.Go(page); open.window.Show(); } else { if (Native.IsIconic(open.window.Handle)) Native.ShowWindowAsync(open.window.Handle, 9); Native.SetForegroundWindow(open.window.Handle); if (page != "home") open.Go(page); } }

        // Pages of Windows that have one of ours in their place. The others stay with Windows.
        static readonly Dictionary<string, string> takes = new Dictionary<string, string> { [""] = "home", ["about"] = "home", ["display"] = "display", ["sound"] = "sound", ["network-wifi"] = "network", ["network-status"] = "network", ["bluetooth"] = "bluetooth", ["personalization"] = "looks", ["personalization-background"] = "looks", ["colors"] = "looks", ["appsfeatures"] = "apps", ["powersleep"] = "power", ["storagesense"] = "storage", ["mousetouchpad"] = "mouse", ["typing"] = "mouse", ["dateandtime"] = "time", ["easeofaccess"] = "access", ["privacy"] = "privacy", ["windowsupdate"] = "update" };
        public static string Takes(string uri) => uri != null && uri.StartsWith("ms-settings:", StringComparison.OrdinalIgnoreCase) && takes.TryGetValue(uri[12..].ToLowerInvariant(), out var page) ? page : null;

        static readonly (string key, string glyph, string title, string about)[] list =
        {
            ("home", "\uE80F", "Home", "this pc name version processor memory"), ("display", "\uE7F4", "Display", "screen brightness resolution refresh rate hz night light"), ("sound", "\uE767", "Sound", "volume speaker headphones output mute"),
            ("network", "\uE701", "Wi-Fi & network", "internet wireless password"), ("bluetooth", "\uE702", "Bluetooth", "devices headphones pair connect"), ("looks", "\uE771", "Personalisation", "dark mode light wallpaper background transparency animation"),
            ("apps", "\uE71D", "Apps", "programs uninstall remove installed startup default"), ("power", "\uE83F", "Power & battery", "sleep screen off energy saver performance"), ("storage", "\uEDA2", "Storage", "drive disk space clean up"),
            ("mouse", "\uE962", "Mouse & keyboard", "pointer speed scroll touchpad typing repeat"), ("time", "\uE823", "Time & language", "clock 24 hours date region"), ("access", "\uE776", "Accessibility", "captions magnifier text size animation"),
            ("privacy", "\uE72E", "Privacy & security", "camera microphone location defender"), ("update", "\uE895", "Windows Update", "updates restart version"),
        };

        readonly Settings settings; readonly SystemInfo info; readonly GlassWindow window; readonly Border root; readonly TextBlock title = Parts.Text("", 22, true); readonly ScrollViewer scroll; readonly TextBox search = new TextBox(); readonly Dictionary<string, Button> nav = new Dictionary<string, Button>(); bool dark, shut; string at;
        // For the self-test.
        public GlassWindow Window => window; public FrameworkElement Root => root; public string At => at; public string Title => title.Text; public Panel Page => scroll.Content as Panel; public ScrollViewer Scroll => scroll; public TextBox Search => search; public List<(string name, Button row)> Found { get; } = new List<(string, Button)>(); public static IEnumerable<string> Keys => list.Select(l => l.key); public bool Dark => dark;

        internal PcSettings(Settings settings, SystemInfo info)
        {
            this.settings = settings; this.info = info; dark = SettingsWindow.WantsDark(settings); root = new Border { Background = Barely(), CornerRadius = new CornerRadius(22), UseLayoutRounding = true }; FilesWindow.Dress(root, dark); Lighter(); window = new GlassWindow("Settings", root, SettingsWindow.Glazed(settings, dark)) { Smallest = new Size(760, 480) };
            Button Round(string glyph, string name, Action click) { var b = Parts.Button("Round", glyph, name, click); b.FontSize = 13; b.ToolTip = name; b.Focusable = false; b.Margin = new Thickness(1, 0, 1, 0); return b; }
            var full = Round("\uE922", "Maximise", () => window.ToggleFull()); window.StateChanged += () => { full.Content = window.Full ? "\uE923" : "\uE922"; full.ToolTip = window.Full ? "Restore" : "Maximise"; };
            var other = Round("\uE8A7", "Open the settings of Windows", () => Parts.Open("ms-settings:")); other.Margin = new Thickness(0, 0, 10, 0); var buttons = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0) }; foreach (var b in new[] { other, Round("\uE921", "Minimise", () => window.Minimise()), full, Round("\uE8BB", "Close", () => window.Close()) }) buttons.Children.Add(b);
            title.Margin = new Thickness(9, 0, 0, 0); var bar = GlassWindow.Drags(new DockPanel { Height = 58, Background = Barely() }); DockPanel.SetDock(buttons, Dock.Right); bar.Children.Add(buttons); bar.Children.Add(title);

            // Who this is, a search field, and the pages.
            var side = new DockPanel { Width = 226, Margin = new Thickness(12, 0, 6, 12) }; var who = GlassWindow.Drags(new DockPanel { Height = 66, Background = Barely(), Margin = new Thickness(8, 0, 0, 0) }); var face = Face(38); DockPanel.SetDock(face, Dock.Left); who.Children.Add(face);
            var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(11, 0, 0, 0) }; words.Children.Add(Parts.Text(Account.Name, 13.5, true)); words.Children.Add(Parts.Text(Machine, 11.5, false, "Quiet")); who.Children.Add(words); DockPanel.SetDock(who, Dock.Top); side.Children.Add(who);
            search.SetResourceReference(FrameworkElement.StyleProperty, "Field"); search.SetResourceReference(TextBoxBase.CaretBrushProperty, "Ink"); AutomationProperties.SetName(search, "Find a setting"); var hint = Parts.Text("Find a setting", 13, false, "Quiet"); hint.Margin = new Thickness(16, 0, 0, 1); hint.IsHitTestVisible = false; var glass = Parts.Symbol("\uE721", 13, "Quiet"); glass.HorizontalAlignment = HorizontalAlignment.Right; glass.Margin = new Thickness(0, 0, 14, 0); glass.IsHitTestVisible = false;
            var field = new Grid { Margin = new Thickness(0, 0, 0, 10) }; field.Children.Add(search); field.Children.Add(hint); field.Children.Add(glass); DockPanel.SetDock(field, Dock.Top); side.Children.Add(field); search.TextChanged += (s, e) => { hint.Visibility = search.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed; Look(); };
            var rows = new StackPanel(); foreach (var (key, glyph, name, _) in list) { var row = new StackPanel { Orientation = Orientation.Horizontal }; row.Children.Add(new Border { Width = 24, Child = Parts.Symbol(glyph, 15) }); var t = Parts.Text(name, 13); t.Margin = new Thickness(10, 0, 0, 1); row.Children.Add(t); var b = Parts.Button("Row", row, name, () => { search.Clear(); Go(key); }); b.Height = 36; b.Padding = new Thickness(10, 0, 8, 0); b.Margin = new Thickness(0, 0, 4, 2); Shape.SetCorner(b, new CornerRadius(13)); nav[key] = b; rows.Children.Add(b); }
            side.Children.Add(new ScrollViewer { Content = rows, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false });

            scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false, Margin = new Thickness(4, 0, 8, 10), Padding = new Thickness(0, 0, 8, 6) }; var right = new DockPanel(); DockPanel.SetDock(bar, Dock.Top); right.Children.Add(bar); right.Children.Add(scroll); var all = new DockPanel(); DockPanel.SetDock(side, Dock.Left); all.Children.Add(side); all.Children.Add(right); root.Child = all;
            root.PreviewKeyDown += Pressed; settings.PropertyChanged += Restyle; window.Closed += Dispose;
            var d = Display.All().First(x => x.Primary); int w = (int)Math.Min(1000 * window.Scale, d.Bounds.Width * .92), h = (int)Math.Min(720 * window.Scale, d.Bounds.Height * .82); window.Place(d.Bounds.Left + (d.Bounds.Width - w) / 2, d.Bounds.Top + (d.Bounds.Height - h) / 2 - (int)(10 * window.Scale), w, h);
        }
        static Brush Barely() => new SolidColorBrush(Color.FromArgb(1, 128, 128, 128)); internal static string Named; static string Machine => Named ?? Environment.MachineName; // in pictures another one

        static FrameworkElement Face(double side)
        {
            if (Account.Called == null && Account.Picture is string p) try { return new System.Windows.Shapes.Ellipse { Width = side, Height = side, Fill = new ImageBrush(LauncherPanel.Photo(p)) { Stretch = Stretch.UniformToFill } }; } catch (Exception ex) when (ex is System.IO.IOException || ex is NotSupportedException) { }
            return new Border { Width = side, Height = side, CornerRadius = new CornerRadius(side / 2), Child = Parts.Symbol("\uE77B", side * .45) }.Colour(Border.BackgroundProperty, "Track");
        }

        // ---- its glass, which is the one of PillDock's own settings

        void Lighter() { Parts.Colours(root.Resources, dark); if (!dark) root.Resources["Tile"] = new SolidColorBrush(Color.FromArgb(128, 255, 255, 255)); }
        void Restyle(object s, System.ComponentModel.PropertyChangedEventArgs e) { if (e.PropertyName is nameof(Settings.OwnTheme) or nameof(Settings.Transparency) or nameof(Settings.Blur) or nameof(Settings.Shadow) or nameof(Settings.Border)) Restyle(); }
        void Restyle() { if (shut) return; bool now = SettingsWindow.WantsDark(settings); if (now != dark) { dark = now; Lighter(); } window.Restyle(SettingsWindow.Glazed(settings, dark)); }

        // ---- going from page to page

        public void Go(string page)
        {
            if (!nav.ContainsKey(page)) page = "home"; bool first = at == null; at = page; Found.Clear(); foreach (var (key, b) in nav) if (key == page) b.SetResourceReference(Control.BackgroundProperty, "TileOver"); else b.Background = Brushes.Transparent;
            title.Text = list.First(l => l.key == page).title; Put(Make(page), !first);
        }
        // A page exists only while it is seen.
        void Put(StackPanel page, bool slide)
        {
            scroll.Content = page; scroll.ScrollToTop(); if (!slide) return; var move = new TranslateTransform(); page.RenderTransform = move; var time = TimeSpan.FromMilliseconds(220 / Motion.Speed);
            move.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(12, 0, time) { EasingFunction = new CubicEase() }); page.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, time));
        }
        void Pressed(object s, KeyEventArgs e)
        {
            if (e.Key == Key.Escape) { e.Handled = true; if (search.Text.Length > 0) search.Clear(); else window.Close(); }
            else if (e.Key == Key.F && Keyboard.Modifiers == ModifierKeys.Control) { e.Handled = true; search.Focus(); search.SelectAll(); }
            else if (e.Key == Key.Enter && search.IsKeyboardFocused && Found.Count > 0) { e.Handled = true; Found[0].row.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent, Found[0].row)); }
        }

        // Our own pages first, then every page Windows has.
        void Look()
        {
            string q = search.Text.Trim(); if (q.Length == 0) { if (title.Text == "Search") Go(at ?? "home"); return; } title.Text = "Search"; Found.Clear(); foreach (var b in nav.Values) b.Background = Brushes.Transparent; var words = q.Split(' ', StringSplitOptions.RemoveEmptyEntries); var page = new StackPanel();
            bool Fits(string text) => words.All(w => text.Split(' ', ',', '&', '-').Any(p => p.StartsWith(w, StringComparison.CurrentCultureIgnoreCase)));
            var ours = list.Where(l => Fits(l.title + " " + l.about)).OrderByDescending(l => Fits(l.title)).ToList(); var windows = Catalog.Settings.Where(e => Takes(e.Id) == null && Fits(e.Name + " " + e.Target)).Take(10).ToList();
            if (ours.Count > 0) { Card(page, null); foreach (var (key, glyph, name, _) in ours) Add(name, glyph, null, () => { search.Clear(); Go(key); }); } if (windows.Count > 0) { Card(page, "In the settings of Windows"); foreach (var e in windows) Add(e.Name, "\uE713", "\uE8A7", () => Parts.Open(e.Id)); }
            if (Found.Count == 0) page.Children.Add(Say($"Nothing is called “{q}”.")); Put(page, false);
            void Add(string name, string glyph, string mark, Action go) { var b = Way(name, null, glyph, mark, go); Found.Add((name, b)); }
        }

        public void Dispose() { if (shut) return; shut = true; if (open == this) open = null; settings.PropertyChanged -= Restyle; if (undo?.IsEnabled == true) { undo.Stop(); ((Action)undo.Tag)(); } scroll.Content = null; window.Dispose(); } // closing without an answer means no

        // ---- building blocks

        StackPanel card; // the one rows are added to
        void Card(StackPanel page, string name)
        {
            if (name != null) { var t = Parts.Text(name, 13, true); t.Margin = new Thickness(9, page.Children.Count == 0 ? 2 : 16, 0, 7); page.Children.Add(t); } card = new StackPanel();
            page.Children.Add(new Border { CornerRadius = new CornerRadius(20), Padding = new Thickness(6, 5, 6, 5), Margin = new Thickness(4, name == null && page.Children.Count > 0 ? 10 : 0, 4, 0), Child = card }.Colour(Border.BackgroundProperty, "Tile"));
        }
        static TextBlock Quiet0(string s, double size = 12) { var t = Parts.Text(s, size, false, "Quiet"); t.TextWrapping = TextWrapping.Wrap; return t; }
        static TextBlock Say(string s) { var t = Quiet0(s, 12.5); t.Margin = new Thickness(10, 8, 10, 0); return t; }
        void Rule() { if (card.Children.Count > 0) card.Children.Add(new Border { Height = 1, Margin = new Thickness(12, 0, 12, 0) }.Colour(Border.BackgroundProperty, "Line")); }

        // A name, a word about it, and what changes it.
        TextBlock Row(string name, string about, FrameworkElement control, string glyph = null)
        {
            Rule(); var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 18, 1) }; words.Children.Add(Parts.Text(name, 13.5)); var more = Quiet0(about ?? ""); more.Margin = new Thickness(0, 1, 0, 0); more.Visibility = about == null ? Visibility.Collapsed : Visibility.Visible; words.Children.Add(more);
            var row = new DockPanel { Margin = new Thickness(12, 10, 12, 10), MinHeight = 28 }; if (glyph != null) { var g = new Border { Width = 36, Child = Parts.Symbol(glyph, 16) }; ((TextBlock)g.Child).HorizontalAlignment = HorizontalAlignment.Left; DockPanel.SetDock(g, Dock.Left); row.Children.Add(g); } if (control != null) { control.VerticalAlignment = VerticalAlignment.Center; DockPanel.SetDock(control, Dock.Right); row.Children.Add(control); AutomationProperties.SetName(control, name); }
            row.Children.Add(words); card.Children.Add(row); return more;
        }
        // Switches show what Windows says afterwards, not what was wished for.
        ToggleButton Flip(string name, string about, Func<bool> get, Action<bool> set, string glyph = null)
        {
            var b = new ToggleButton { IsChecked = get() }; b.SetResourceReference(FrameworkElement.StyleProperty, "Switch"); b.Click += async (s, e) => { set(b.IsChecked == true); await System.Threading.Tasks.Task.Delay(80); b.IsChecked = get(); }; Row(name, about, b, glyph); return b;
        }
        PanelSlider Slide(string name, string about, int min, int max, Func<int> get, Action<int> set, Func<int, string> say)
        {
            var s = new PanelSlider(name) { Width = 210, Maximum = max - min, SmallChange = 1, LargeChange = Math.Max(1, (max - min) / 5) }; var v = Parts.Text(say(get()), 12.5, false, "Quiet"); v.Width = 58; v.TextAlignment = TextAlignment.Right; s.Report(get() - min); var apply = new Latest(set); s.Moved += x => { v.Text = say(x + min); apply.Set(x + min); };
            var both = new StackPanel { Orientation = Orientation.Horizontal }; both.Children.Add(s); both.Children.Add(v); Row(name, about, both); return s;
        }
        // A few choices side by side.
        List<Button> Pick(string name, string about, string[] names, Func<int> get, Action<int> set)
        {
            var all = new List<Button>(); var bar = new StackPanel { Orientation = Orientation.Horizontal }; void Show() { int n = get(); for (int i = 0; i < all.Count; i++) { if (i == n) all[i].SetResourceReference(Control.BackgroundProperty, dark ? "TileOver" : "Tile"); else all[i].Background = Brushes.Transparent; all[i].FontWeight = i == n ? FontWeights.SemiBold : FontWeights.Normal; } }
            for (int i = 0; i < names.Length; i++) { int me = i; var b = Parts.Button("Text", names[i], name + ": " + names[i], async () => { set(me); await System.Threading.Tasks.Task.Delay(80); Show(); }); b.Padding = new Thickness(13, 5, 13, 6); Shape.SetCorner(b, new CornerRadius(14)); all.Add(b); bar.Children.Add(b); }
            Show(); Row(name, about, new Border { CornerRadius = new CornerRadius(17), Padding = new Thickness(3), Child = bar }.Colour(Border.BackgroundProperty, "Track")); return all;
        }
        // One of many, from a menu that drops down.
        Button Drop(string name, string about, Func<string> now, Func<IEnumerable<(string name, bool on, Action pick)>> all)
        {
            var text = Parts.Text(now(), 12.5); var arrow = Parts.Symbol("\uE70D", 9, "Quiet"); arrow.Margin = new Thickness(9, 1, 0, 0); var both = new StackPanel { Orientation = Orientation.Horizontal }; both.Children.Add(text); both.Children.Add(arrow); Button b = null;
            b = Parts.Button("Text", both, name, () =>
            {
                var m = new ContextMenu { PlacementTarget = b, Placement = PlacementMode.Bottom, HorizontalOffset = -14, VerticalOffset = -8 }; MenuHost.Dress(m, dark); foreach (var (n, on, pick) in all()) m.Items.Add(MenuHost.Item(n, () => { pick(); text.Text = now(); }, on ? "\uE73E" : null)); m.IsOpen = true; MenuHost.Current = m;
            }); b.SetResourceReference(Control.BackgroundProperty, "Track"); b.Padding = new Thickness(13, 6, 12, 7); Row(name, about, b); return b;
        }
        // A row that leads somewhere, with a sign when that is a page of Windows.
        Button Way(string name, string about, string glyph, string mark, Action go)
        {
            Rule(); var row = new DockPanel(); var g = new Border { Width = 36, Child = Parts.Symbol(glyph, 16) }; ((TextBlock)g.Child).HorizontalAlignment = HorizontalAlignment.Left; DockPanel.SetDock(g, Dock.Left); row.Children.Add(g); var m = Parts.Symbol(mark ?? "\uE76C", 11, "Quiet"); DockPanel.SetDock(m, Dock.Right); row.Children.Add(m);
            var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 1) }; words.Children.Add(Parts.Text(name, 13.5)); if (about != null) { var t = Quiet0(about); t.Margin = new Thickness(0, 1, 0, 0); words.Children.Add(t); } row.Children.Add(words);
            var b = Parts.Button("Row", row, name, go); b.MinHeight = about == null ? 42 : 52; b.Padding = new Thickness(12, 6, 14, 6); Shape.SetCorner(b, new CornerRadius(15)); card.Children.Add(b); return b;
        }
        void More(StackPanel page, params (string glyph, string name, string to)[] all) { Card(page, "More in Windows"); foreach (var (glyph, name, to) in all) Way(name, null, glyph, "\uE8A7", () => Parts.Open("ms-settings:" + to)); }
        Button Act(string text, Action go, bool main = false) { var b = Parts.Button(main ? "Main" : "Text", text, text, go); if (!main) b.SetResourceReference(Control.BackgroundProperty, "Track"); b.Padding = new Thickness(14, 6, 14, 7); return b; }
        // For what goes on only while the page is seen.
        static void While(FrameworkElement page, Action begin, Action end) { page.Loaded += (s, e) => begin(); page.Unloaded += (s, e) => end(); }
    }
}
