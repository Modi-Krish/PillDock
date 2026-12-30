using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;
using PillDock.Glass;
using PillDock.Overlays;
using Corner = PillDock.Overlays.Shape;

namespace PillDock.Files
{
    // One window of PillDock Files: tabs and the way here along the top, places on the left, and one or two folders side by side.
    sealed partial class FilesWindow
    {
        sealed class Tab { public FolderView A, B, Front; public Grid Box; public Button Head; public TextBlock Name; }

        readonly GlassWindow window; readonly Border root; readonly GlassLook look; readonly bool dark; readonly List<Tab> tabs = new List<Tab>(); Tab tab; readonly Stack<string> closed = new Stack<string>();
        readonly StackPanel heads = new StackPanel { Orientation = Orientation.Horizontal }, crumbs = new StackPanel { Orientation = Orientation.Horizontal }, places = new StackPanel(), pins = new StackPanel(), drives = new StackPanel(), jobs = new StackPanel(); readonly TextBlock pinsTitle; readonly ScrollViewer way; readonly TextBox address, search; readonly TextBlock searchHint; readonly Grid stage = new Grid(), cards = new Grid(); readonly DockPanel tabRow, bar;
        readonly Button back, forward, up, full, two; readonly Dictionary<Shape, Button> shapes = new Dictionary<Shape, Button>(); readonly DispatcherTimer tick = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(200) }; Peek peek; bool shut;

        public static readonly List<FilesWindow> All = new List<FilesWindow>(); public event Action Closed, Arrived;
        public Memory Memory { get; } public GlassWindow Window => window; public FolderView View => tab?.Front; public ListBox List => View.List; public string Folder => View.Place; public int Count => View.Count; public string Note => View.Note; public int TabCount => tabs.Count; public Peek Peek => peek; public bool Dark => dark; public GlassLook Look0 => look;

        public FilesWindow(Settings settings, Memory memory, IEnumerable<string> start)
        {
            Memory = memory; dark = settings.Theme == GlassTheme.Adaptive ? !LightApps() : settings.Theme == GlassTheme.Dark;
            // A little more body than the panels have: a whole page of file names must stay easy to read over any picture.
            look = new GlassLook { Transparency = settings.Transparency * .6, Blur = Math.Max(settings.Blur, 60), Shadow = settings.Shadow, Border = settings.Border, Dark = dark };
            root = new Border { Background = new SolidColorBrush(Color.FromArgb(1, 128, 128, 128)), CornerRadius = new CornerRadius(22), UseLayoutRounding = true }; Dress(root, dark);

            // ---- along the top
            Button Round(string glyph, string name, Action click) { var b = Parts.Button("Round", glyph, name, click); b.FontSize = 13; b.ToolTip = name; b.Focusable = false; b.Margin = new Thickness(1, 0, 1, 0); return b; }
            back = Round("\uE72B", "Back", () => View.Back()); forward = Round("\uE72A", "Forward", () => View.Forward()); up = Round("\uE74A", "Up", () => View.Up());
            way = new ScrollViewer { Content = crumbs, HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled, Focusable = false, HorizontalAlignment = HorizontalAlignment.Left };
            TextBox Field(string name) { var t = new TextBox { Height = 34, Padding = new Thickness(13, 0, 13, 0), Background = Brushes.Transparent }; t.SetResourceReference(FrameworkElement.StyleProperty, "Field"); t.SetResourceReference(TextBox.CaretBrushProperty, "Ink"); t.SetResourceReference(TextBox.SelectionBrushProperty, "Accent"); AutomationProperties.SetName(t, name); return t; }
            address = Field("Address"); address.Visibility = Visibility.Collapsed; address.LostKeyboardFocus += (s, e) => EndEdit(); var inside = new Grid(); inside.Children.Add(way); inside.Children.Add(address);
            var capsule = new Border { CornerRadius = new CornerRadius(17), Height = 34, Margin = new Thickness(6, 0, 8, 0), Padding = new Thickness(5, 0, 5, 0), Child = inside }.Colour(Border.BackgroundProperty, "Tile"); capsule.MouseLeftButtonDown += (s, e) => { Edit(); e.Handled = true; };
            search = Field("Search"); searchHint = Parts.Text("Search", 12.5, false, "Quiet"); searchHint.Margin = new Thickness(14, 0, 0, 1); searchHint.IsHitTestVisible = false; var glass = new Grid { Width = 150 }; glass.Children.Add(searchHint); glass.Children.Add(search); var lens = Parts.Symbol("\uE721", 12, "Quiet"); lens.HorizontalAlignment = HorizontalAlignment.Right; lens.Margin = new Thickness(0, 0, 13, 0); lens.IsHitTestVisible = false; glass.Children.Add(lens);
            var finder = new Border { CornerRadius = new CornerRadius(17), Height = 34, Child = glass, Margin = new Thickness(0, 0, 6, 0) }.Colour(Border.BackgroundProperty, "Tile"); search.TextChanged += (s, e) => { searchHint.Visibility = search.Text.Length > 0 ? Visibility.Collapsed : Visibility.Visible; if (search.IsKeyboardFocused) View.Narrow(search.Text); };
            var tools = new StackPanel { Orientation = Orientation.Horizontal }; tools.Children.Add(finder); foreach (var (k, glyph, name) in new[] { (Shape.List, "\uE8FD", "List"), (Shape.Pictures, "\uE80A", "Pictures"), (Shape.Space, "\uE9D9", "What takes the space") }) tools.Children.Add(shapes[k] = Round(glyph, name, () => { View.Shapes(k); Shown(); })); tools.Children.Add(two = Round("\uE89F", "Two folders side by side", Split));
            var steps = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(10, 0, 0, 0) }; steps.Children.Add(back); steps.Children.Add(forward); steps.Children.Add(up);
            Brush barely = new SolidColorBrush(Color.FromArgb(1, 128, 128, 128)); bar = GlassWindow.Drags(new DockPanel { Height = 54, Background = barely }); DockPanel.SetDock(steps, Dock.Left); DockPanel.SetDock(tools, Dock.Right); bar.Children.Add(steps); bar.Children.Add(tools); bar.Children.Add(new Border { Background = Brushes.Transparent, Child = capsule });
            var plus = Round("\uE710", "New tab", () => NewTab(Places.Home, true)); plus.FontSize = 11; tabRow = GlassWindow.Drags(new DockPanel { Height = 44, Background = barely, Visibility = Visibility.Collapsed }); heads.Margin = new Thickness(12, 7, 0, 0); DockPanel.SetDock(heads, Dock.Left); tabRow.Children.Add(heads); plus.HorizontalAlignment = HorizontalAlignment.Left; plus.Margin = new Thickness(2, 7, 0, 0); tabRow.Children.Add(plus);
            var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Height = 54, Margin = new Thickness(0, 0, 10, 0) }; full = Round("\uE922", "Maximise", () => window.ToggleFull()); buttons.Children.Add(Round("\uE921", "Minimise", () => window.Minimise())); buttons.Children.Add(full); buttons.Children.Add(Round("\uE8BB", "Close", () => window.Close())); foreach (Button b in buttons.Children) b.FontSize = 10;

            // ---- places
            foreach (var (name, glyph, path) in Places.Own()) places.Children.Add(Place(Line(glyph, name), name, path, 34)); places.Children.Add(Place(Line("\uE74D", "Recycle Bin"), "Recycle Bin", Bin.Place, 34));
            TextBlock Title(string s) { var t = Parts.Text(s, 11.5, true, "Quiet"); t.Margin = new Thickness(12, 14, 0, 5); return t; }
            var side = new StackPanel { Margin = new Thickness(10, 2, 8, 10) }; side.Children.Add(places); side.Children.Add(pinsTitle = Title("Pinned")); side.Children.Add(pins); side.Children.Add(Title("Drives")); side.Children.Add(drives); jobs.Margin = new Thickness(10, 0, 8, 10);
            var left = new DockPanel(); DockPanel.SetDock(jobs, Dock.Bottom); left.Children.Add(jobs); left.Children.Add(new ScrollViewer { Content = side, VerticalScrollBarVisibility = ScrollBarVisibility.Hidden, Focusable = false });

            stage.Margin = new Thickness(0, 0, 10, 10); var body = new Grid(); body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(196) }); body.ColumnDefinitions.Add(new ColumnDefinition()); Grid.SetColumn(stage, 1); body.Children.Add(left); body.Children.Add(stage);
            var whole = new DockPanel(); DockPanel.SetDock(tabRow, Dock.Top); DockPanel.SetDock(bar, Dock.Top); whole.Children.Add(tabRow); whole.Children.Add(bar); whole.Children.Add(body); var layers = new Grid(); layers.Children.Add(whole); layers.Children.Add(buttons); cards.Visibility = Visibility.Collapsed; layers.Children.Add(cards); root.Child = layers;
            root.PreviewKeyDown += Keys; root.PreviewMouseDown += (s, e) => { if (e.ChangedButton == MouseButton.XButton1) { View.Back(); e.Handled = true; } else if (e.ChangedButton == MouseButton.XButton2) { View.Forward(); e.Handled = true; } };

            window = new GlassWindow("Files", root, look) { Smallest = new Size(640, 400) }; window.Closing += Remember; window.Closed += Shut; window.Heard += Heard;
            window.StateChanged += () => { full.Content = window.Full ? "\uE923" : "\uE922"; full.ToolTip = window.Full ? "Restore" : "Maximise"; };
            var d = Display.All().First(x => x.Primary); int w0 = (int)Math.Min(1100 * window.Scale, d.Bounds.Width * .86), h0 = (int)Math.Min(700 * window.Scale, d.Bounds.Height * .78), x0 = d.Bounds.Left + (d.Bounds.Width - w0) / 2, y0 = d.Bounds.Top + (d.Bounds.Height - h0) / 2 - (int)(16 * window.Scale);
            if (Memory.Window is { Length: 4 } m && m[2] >= 400 && m[3] >= 300 && Display.All().Any(s => m[0] + 60 < s.Bounds.Right && m[0] + m[2] - 60 > s.Bounds.Left && m[1] >= s.Bounds.Top - 10 && m[1] + 60 < s.Bounds.Bottom)) (x0, y0, w0, h0) = (m[0], m[1], m[2], m[3]); int shift = All.Count * (int)(28 * window.Scale); window.Place(x0 + shift, y0 + shift, w0, h0);
            All.Add(this); tick.Tick += (s, e) => Progress(); Jobs.Changed += Progress; Pinned(); LoadDrives(); var go = start?.Where(p => !string.IsNullOrWhiteSpace(p)).ToList() ?? new List<string>(); if (go.Count == 0) go.Add(Places.Home); foreach (var p in go) NewTab(p, true);
        }

        public void Show(bool activate = true) { if (activate) Prove(); window.Show(activate); }
        // Files can also run without the dock, so it has to find out by itself whether Windows shows anything through the glass. It looks at the empty end of the sidebar.
        async void Prove()
        {
            Backdrop.Changed -= Redress; Backdrop.Changed += Redress; if (!Backdrop.Unknown) return; var a = window.Area; double s = window.Scale; var row = new RECT(a.Left + (int)(24 * s), a.Bottom - (int)(40 * s), a.Left + (int)(180 * s), a.Bottom - (int)(38 * s));
            var before = Backdrop.Strip(row); await System.Threading.Tasks.Task.Delay(900); var b = window.Area; if (!All.Contains(this) || Native.GetForegroundWindow() != window.Handle || a.Left != b.Left || a.Top != b.Top || a.Bottom != b.Bottom) return; Backdrop.Judge(before, null, Backdrop.Strip(row), window.Sheet.Own, window.Sheet.Clear);
        }
        void Redress() => window.Restyle(look);
        public void Focus() { if (Native.IsIconic(window.Handle)) Native.ShowWindowAsync(window.Handle, 9); Native.SetForegroundWindow(window.Handle); }

        public static void Dress(FrameworkElement e, bool dark)
        {
            e.Resources.MergedDictionaries.Add((ResourceDictionary)Application.LoadComponent(new Uri("/PillDock;component/Files/UI/Files.xaml", UriKind.Relative))); Parts.Colours(e.Resources, dark);
            var accent = ((SolidColorBrush)e.Resources["Accent"]).Color; SolidColorBrush Of(byte a, Color c) => new SolidColorBrush(Color.FromArgb(a, c.R, c.G, c.B));
            e.Resources["Pick"] = Of((byte)(dark ? 74 : 56), accent); e.Resources["PickEdge"] = Of((byte)(dark ? 120 : 110), accent); e.Resources["Plate"] = dark ? Of(70, Colors.Black) : Of(120, Colors.White); e.Resources["Card"] = dark ? Of(250, Color.FromRgb(36, 38, 46)) : Of(252, Color.FromRgb(249, 250, 253));
            TextElement.SetFontFamily(e, new FontFamily("Segoe UI Variable Text, Segoe UI")); TextElement.SetFontSize(e, 13); e.SetResourceReference(TextElement.ForegroundProperty, "Ink");
        }
        internal static bool LightApps() { using var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"); return k?.GetValue("AppsUseLightTheme") is not int n || n != 0; }
        public static T Find<T>(DependencyObject o) where T : DependencyObject { if (o is T t) return t; for (int i = 0; i < VisualTreeHelper.GetChildrenCount(o); i++) if (Find<T>(VisualTreeHelper.GetChild(o, i)) is T f) return f; return null; }
        public static T Within<T>(object o) where T : DependencyObject { for (var e = o as DependencyObject; e != null; e = e is Visual ? VisualTreeHelper.GetParent(e) : LogicalTreeHelper.GetParent(e)) if (e is T t) return t; return null; }
        public static string TitleOf(string p) => p == Bin.Place ? "Recycle Bin" : Names.Same(p, Places.Home) ? "Home" : Path.GetFileName(p) is { Length: > 0 } n ? n : p.TrimEnd('\\');

        // ---- tabs

        FolderView Make(Tab t) { var v = new FolderView(this); v.Went += () => { if (tab == t && t.Front == v) Shown(); Named(t); }; v.Arrived += () => { if (tab == t && t.Front == v) Arrived?.Invoke(); }; v.Chosen += () => { if (tab == t && t.Front == v) peek?.Follow(v); }; return v; }
        public void NewTab(string path, bool front, string select = null)
        {
            var t = new Tab { Box = new Grid() }; t.A = t.Front = Make(t); t.Box.Children.Add(t.A); t.Name = Parts.Text("", 12.5); t.Name.MaxWidth = 130; var cross = Parts.Button("Round", "\uE711", "Close tab", () => Close(t)); cross.Width = cross.Height = 20; cross.FontSize = 8; cross.Focusable = false; cross.Margin = new Thickness(8, 0, -6, 0); var row = new StackPanel { Orientation = Orientation.Horizontal }; row.Children.Add(t.Name); row.Children.Add(cross);
            t.Head = Parts.Button("Row", row, "Tab", () => Front(t)); t.Head.Height = 30; t.Head.Padding = new Thickness(14, 0, 12, 0); t.Head.Margin = new Thickness(0, 0, 5, 0); t.Head.Focusable = false; Corner.SetCorner(t.Head, new CornerRadius(15)); t.Head.PreviewMouseDown += (s, e) => { if (e.ChangedButton == MouseButton.Middle) { Close(t); e.Handled = true; } };
            Droppable(t.Head, () => t.Front.CanChange ? t.Front.Place : null, () => Front(t)); tabs.Add(t); heads.Children.Add(t.Head); if (front || tab == null) Front(t); t.A.Go(path, select); Tabs();
        }
        void Named(Tab t) { t.Name.Text = t.Front.Query != null ? "Search" : TitleOf(t.Front.Place ?? ""); AutomationProperties.SetName(t.Head, t.Name.Text); }
        void Front(Tab t)
        {
            if (tab == t || !tabs.Contains(t)) return; tab = t; stage.Children.Clear(); stage.Children.Add(t.Box); foreach (var x in tabs) if (x == t) x.Head.SetResourceReference(Control.BackgroundProperty, "Tile"); else x.Head.Background = Brushes.Transparent; if (t.Front.Place != null) { Shown(); if (!t.Front.InBin) t.Front.Refresh(); t.Front.List.Focus(); }
        }
        public void Front(FolderView v) { var t = tabs.Find(x => x.A == v || x.B == v); if (t == null || t.Front == v) return; t.Front = v; Edges(t); Shown(); }
        void Edges(Tab t) { foreach (var v in new[] { t.A, t.B }) if (v == null) continue; else if (t.B != null && v == t.Front) v.SetResourceReference(Border.BorderBrushProperty, "PickEdge"); else v.BorderBrush = Brushes.Transparent; }
        void Close(Tab t)
        {
            if (tabs.Count == 1) { window.Close(); return; } int at = tabs.IndexOf(t); closed.Push(t.A.Place); t.A.Leave(); t.B?.Leave(); tabs.Remove(t); heads.Children.Remove(t.Head); if (tab == t) { tab = null; Front(tabs[Math.Min(at, tabs.Count - 1)]); } Tabs();
        }
        void Tabs() { bool some = tabs.Count > 1; tabRow.Visibility = some ? Visibility.Visible : Visibility.Collapsed; bar.Margin = new Thickness(0, 0, some ? 8 : 122, 0); }
        public FolderView Other(FolderView v) { var t = tabs.Find(x => x.A == v || x.B == v); return t?.B == null ? null : t.A == v ? t.B : t.A; }

        // A second folder beside the first.
        public void Split()
        {
            var t = tab; t.Box.ColumnDefinitions.Clear(); t.Box.Children.Clear(); if (t.B != null) { var gone = t.Front == t.B ? t.A : t.B; t.A = t.Front; t.B = null; gone.Leave(); Grid.SetColumn(t.A, 0); t.A.Margin = new Thickness(0); t.Box.Children.Add(t.A); Edges(t); Shown(); return; }
            t.B = Make(t); t.Box.ColumnDefinitions.Add(new ColumnDefinition()); t.Box.ColumnDefinitions.Add(new ColumnDefinition()); Grid.SetColumn(t.B, 1); t.B.Margin = new Thickness(8, 0, 0, 0); t.Box.Children.Add(t.A); t.Box.Children.Add(t.B); t.Front = t.B; t.B.Go(t.A.InArchive || t.A.InBin ? Places.Home : t.A.Place); Edges(t); Shown();
        }

        // ---- the way here

        void Shown()
        {
            var v = View; crumbs.Children.Clear(); var parts = new List<(string name, string path)>();
            if (v.InBin) parts.Add(("Recycle Bin", Bin.Place)); else for (var p = v.Place; p != null; p = Path.GetDirectoryName(p)) { parts.Add((TitleOf(p), p)); if (Names.Same(p, Places.Home)) break; }
            parts.Reverse(); if (v.Query != null) parts.Add(($"“{v.Query}”", null));
            for (int i = 0; i < parts.Count; i++)
            {
                var (name, path) = parts[i]; bool last = i == parts.Count - 1; if (i > 0) { var c = Parts.Symbol("\uE76C", 8, "Quiet"); c.Margin = new Thickness(1, 1, 1, 0); crumbs.Children.Add(c); }
                var b = Parts.Button("Row", Parts.Text(name, 13, last, last ? "Ink" : "Quiet"), name, () => { if (path != null) View.Go(path); }); b.Height = 26; b.MaxWidth = 260; b.Padding = new Thickness(9, 0, 9, 1); b.Focusable = false; Corner.SetCorner(b, new CornerRadius(13)); Droppable(b, () => path == Bin.Place ? null : path); crumbs.Children.Add(b);
            }
            way.UpdateLayout(); way.ScrollToRightEnd(); back.IsEnabled = v.CanBack || v.Query != null; forward.IsEnabled = v.CanForward; up.IsEnabled = v.Above != null; window.Title = TitleOf(v.Place) + " - Files"; if (!search.IsKeyboardFocused || v.Query == null && v.Filter.Length == 0) { search.Text = v.Query ?? v.Filter; }
            foreach (var (k, b) in shapes) if (k == v.View) b.SetResourceReference(Control.BackgroundProperty, "Tile"); else b.Background = Brushes.Transparent; if (tab.B != null) two.SetResourceReference(Control.BackgroundProperty, "Tile"); else two.Background = Brushes.Transparent; shapes[Shape.Space].IsEnabled = v.CanChange; MarkPlace();
        }
        void MarkPlace() { foreach (Button b in places.Children.Cast<Button>().Concat(pins.Children.Cast<Button>()).Concat(drives.Children.Cast<Button>())) if (Names.Same((string)b.Tag, View?.Place)) b.SetResourceReference(Control.BackgroundProperty, "Tile"); else b.Background = Brushes.Transparent; }
        void Edit() { address.Text = View.InBin ? "" : View.Place; way.Visibility = Visibility.Collapsed; address.Visibility = Visibility.Visible; address.Focus(); address.SelectAll(); }
        void EndEdit() { if (address.Visibility != Visibility.Visible) return; address.Visibility = Visibility.Collapsed; way.Visibility = Visibility.Visible; }
        // ---- the sidebar

        static StackPanel Line(string glyph, string name) { var row = new StackPanel { Orientation = Orientation.Horizontal }; var g = Parts.Symbol(glyph, 14); g.Width = 20; g.Margin = new Thickness(0, 0, 9, 0); row.Children.Add(g); var t = Parts.Text(name); t.MaxWidth = 118; row.Children.Add(t); return row; }
        Button Place(object content, string name, string path, double tall)
        {
            var b = Parts.Button("Row", content, name, () => View.Go(path)); b.Tag = path; b.Height = tall; b.Padding = new Thickness(12, 0, 8, 0); b.Margin = new Thickness(0, 1, 0, 1); b.Focusable = false; Corner.SetCorner(b, new CornerRadius(12)); b.PreviewMouseDown += (s, e) => { if (e.ChangedButton == MouseButton.Middle) { NewTab(path, false); e.Handled = true; } };
            Droppable(b, () => path); b.PreviewMouseRightButtonUp += (s, e) => { e.Handled = true; var m = new ContextMenu(); m.Items.Add(MenuHost.Item("Open in a new tab", () => NewTab(path, true), "\uE8A7")); if (IsPinned(path)) m.Items.Add(MenuHost.Item("Take off the sidebar", () => Pin(path), "\uE77A")); if (path == Bin.Place) m.Items.Add(MenuHost.Item("Empty the Recycle Bin", () => EmptyBin(-1), "\uE74D")); Open(m); }; return b;
        }
        public bool IsPinned(string path) => Memory.Pins.Any(p => Names.Same(p, path));
        public void Pin(string path) { if (Memory.Pins.RemoveAll(p => Names.Same(p, path)) == 0) Memory.Pins.Add(path); Memory.Save(); foreach (var w in All) w.Pinned(); }
        void Pinned() { pins.Children.Clear(); foreach (var p in Memory.Pins) pins.Children.Add(Place(Line("\uE8B7", TitleOf(p)), TitleOf(p), p, 34)); pinsTitle.Visibility = Memory.Pins.Count > 0 ? Visibility.Visible : Visibility.Collapsed; if (tab != null) MarkPlace(); }

        async void LoadDrives()
        {
            var found = await Task.Run(Places.Drives); if (shut) return; drives.Children.Clear();
            foreach (var (name, path, size, free, loose) in found)
            {
                double used = size > 0 ? 1 - (double)free / size : 0; var use = new Grid { Height = 4, Margin = new Thickness(0, 5, 0, 0) }; use.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(used, GridUnitType.Star) }); use.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1 - used, GridUnitType.Star) });
                var behind = new Border { CornerRadius = new CornerRadius(2) }.Colour(Border.BackgroundProperty, "Track"); Grid.SetColumnSpan(behind, 2); use.Children.Add(behind); use.Children.Add(new Border { CornerRadius = new CornerRadius(2) }.Colour(Border.BackgroundProperty, "Accent"));
                var text = new StackPanel(); text.Children.Add(Parts.Text($"{name} ({path.TrimEnd('\\')})", 12.5)); text.Children.Add(use); object content = text;
                if (loose) { var row = new DockPanel(); var let = Parts.Button("Round", "\uF847", "Eject", () => Eject(path, name)); let.Width = let.Height = 28; let.FontSize = 12; let.ToolTip = "Eject"; let.Focusable = false; let.Margin = new Thickness(6, 0, -4, 0); DockPanel.SetDock(let, Dock.Right); row.Children.Add(let); row.Children.Add(text); content = row; }
                var b = Place(content, name, path, 44); b.ToolTip = $"{Say.Size(free)} free of {Say.Size(size)}"; drives.Children.Add(b);
            }
            MarkPlace();
        }
        async void Eject(string drive, string name)
        {
            foreach (var w in All) foreach (var t in w.tabs) foreach (var v in new[] { t.A, t.B }) if (v?.Place != null && Names.Inside(v.Place, drive)) v.Go(Places.Home); peek?.Close();
            await Task.Delay(300); bool gone = await ShellHelp.Eject(drive); LoadDrives(); if (!gone) Explain($"“{name}” is still in use", "Windows can't let go of this drive yet. Close whatever has a file from it open, then try again."); else Explain("You can pull it out now", $"“{name}” is safely disconnected.");
        }
        void Heard(uint msg, IntPtr w, IntPtr l)
        {
            if (msg == 0x219 && (int)w is 0x8000 or 0x8004 or 7) LoadDrives(); // a drive has come or gone
            else if (msg == 6 && ((long)w & 0xFFFF) != 0) View?.Soon();
        }

        // ---- the keyboard

        void Keys(object s, KeyEventArgs e)
        {
            var with = Keyboard.Modifiers; bool ctrl = with == ModifierKeys.Control, alt = with == ModifierKeys.Alt, none = with == ModifierKeys.None, both = with == (ModifierKeys.Control | ModifierKeys.Shift); var key = e.Key == Key.System ? e.SystemKey : e.Key; e.Handled = true;
            if (cards.Visibility == Visibility.Visible) { e.Handled = CardKey(key); return; }
            if (address.IsKeyboardFocused)
            {
                if (key == Key.Enter) { var to = Environment.ExpandEnvironmentVariables(address.Text.Trim().Trim('"')); EndEdit(); List.Focus(); if (Path.IsPathFullyQualified(to)) View.Go(to.Length > 3 ? to.TrimEnd('\\') : to); else if (to.Length > 0) Explain("That isn't a place", "Type a whole path, such as C:\\Users."); }
                else if (key == Key.Escape) { EndEdit(); List.Focus(); } else e.Handled = false; return;
            }
            if (search.IsKeyboardFocused)
            {
                if (key == Key.Enter) { View.Search(search.Text); List.Focus(); } else if (key == Key.Escape) { search.Text = ""; List.Focus(); if (View.Query != null) View.EndSearch(); else View.Narrow(""); } else if (key == Key.Down) List.Focus(); else e.Handled = false; return;
            }
            if ((none && key == Key.Back && !View.Renaming) || (alt && key == Key.Left)) View.Back(); else if (alt && key == Key.Right) View.Forward(); else if (alt && key == Key.Up) View.Up();
            else if ((ctrl && key == Key.L) || (alt && key == Key.D)) Edit(); else if ((ctrl && key == Key.F) || (none && key == Key.F3)) { search.Focus(); search.SelectAll(); } else if ((none && key == Key.F5) || (ctrl && key == Key.R)) View.Refresh(); else if (ctrl && key == Key.H) FlipHidden();
            else if (ctrl && key == Key.T) NewTab(Places.Home, true); else if (ctrl && key == Key.W) Close(tab); else if (both && key == Key.T) { if (closed.Count > 0) NewTab(closed.Pop(), true); } else if (key == Key.Tab && (ctrl || both)) Front(tabs[(tabs.IndexOf(tab) + (both ? tabs.Count - 1 : 1)) % tabs.Count]); else if (ctrl && key == Key.N) FilesApp.Open(new[] { View.InBin ? Places.Home : View.Place }, true);
            else if (both && key == Key.D1) { View.Shapes(Shape.List); Shown(); } else if (both && key == Key.D2) { View.Shapes(Shape.Pictures); Shown(); } else if (both && key == Key.D) Split(); else if (none && key == Key.F6 && tab.B != null) { Front(tab.Front == tab.A ? tab.B : tab.A); List.Focus(); } else if (ctrl && key == Key.Z && !View.Renaming) TakeBack();
            else e.Handled = View.Press(key, with);
        }
        public void FlipHidden() { Memory.Hidden = !Memory.Hidden; foreach (var t in tabs) { t.A.Refresh(); t.B?.Refresh(); } }
        public void Open(ContextMenu m) { MenuHost.Dress(m, dark); m.Placement = System.Windows.Controls.Primitives.PlacementMode.MousePoint; m.PlacementTarget = root; m.IsOpen = true; MenuHost.Current = m; }

        // ---- the end

        public List<string> Places_() => tabs.Where(t => t.A.Place != null).Select(t => t.A.Place).ToList();
        void Shut()
        {
            Backdrop.Changed -= Redress;
            if (shut) return; shut = true; tick.Stop(); Jobs.Changed -= Progress; peek?.Close(); Memory.Tabs = Places_(); Memory.Tab = tabs.IndexOf(tab); Memory.Save(); foreach (var t in tabs) { t.A.Leave(); t.B?.Leave(); } All.Remove(this); Closed?.Invoke();
        }
        public void Remember() { if (!window.Full && !Native.IsIconic(window.Handle)) { var a = window.Area; Memory.Window = new[] { a.Left, a.Top, a.Width, a.Height }; } }
    }

    // Lets a list glide to where the wheel sends it instead of jumping.
    sealed class Glide
    {
        readonly ScrollViewer view; double goal; bool moving; TimeSpan last;
        public static void Attach(ScrollViewer v) { if (v.Tag is Glide) return; v.Tag = new Glide(v); }
        Glide(ScrollViewer v) { view = v; v.PreviewMouseWheel += Wheel; v.ScrollChanged += (s, e) => { if (moving && e.ExtentHeightChange != 0) goal = Math.Clamp(goal, 0, view.ScrollableHeight); }; }

        void Wheel(object s, MouseWheelEventArgs e)
        {
            if (!SystemParameters.ClientAreaAnimation) return; // animations are off in Windows
            e.Handled = true; goal = Math.Clamp((moving ? goal : view.VerticalOffset) - e.Delta * .9, 0, view.ScrollableHeight);
            if (!moving) { moving = true; last = TimeSpan.Zero; CompositionTarget.Rendering += Step; }
        }
        void Step(object s, EventArgs e)
        {
            var now = ((RenderingEventArgs)e).RenderingTime; if (now == last) return; double ms = last == TimeSpan.Zero ? 16 : Math.Min(50, (now - last).TotalMilliseconds); last = now;
            double at = view.VerticalOffset, left = goal - at; if (Math.Abs(left) < .6 || Mouse.LeftButton == MouseButtonState.Pressed) { if (Math.Abs(left) < .6) view.ScrollToVerticalOffset(goal); moving = false; CompositionTarget.Rendering -= Step; return; }
            view.ScrollToVerticalOffset(at + left * (1 - Math.Exp(-ms / 70)));
        }
    }
}
