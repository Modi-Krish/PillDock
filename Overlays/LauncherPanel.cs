using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace PillDock.Overlays
{
    // Start and Search in glass. Both have the search field on top; they differ in what is shown before you type.
    sealed class LauncherPanel : Grid
    {
        public const double Wide = 700;
        const int Columns = 7;

        readonly Settings settings; readonly bool searching; readonly Func<bool> dark; readonly Action done;
        readonly TextBox box; readonly TextBlock hint; readonly Button wipe; readonly StackPanel page = new StackPanel { Margin = new Thickness(0, 0, 6, 4) }; readonly ScrollViewer scroll;
        readonly DispatcherTimer files = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(140) };
        readonly List<(Button row, Entry entry)> found = new List<(Button, Entry)>(); StackPanel fileRows; int chosen, homeApps; bool allPins; Point rest; // where the pointer was when the results came up

        // For the self-test.
        public TextBox Box => box; public IReadOnlyList<(Button row, Entry entry)> Found => found; public int Chosen => chosen; public int Pins { get; private set; } public int Listed { get; private set; } public ScrollViewer Scroll => scroll; public Button Power { get; private set; } public PhoneSide Phone { get; private set; } public Button PhoneButton { get; private set; }

        public LauncherPanel(Settings settings, bool searching, double height, Func<bool> dark, Action done, PhoneCard phone = null, Action<double> widen = null)
        {
            ColumnDefinitions.Add(new ColumnDefinition()); ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            this.settings = settings; this.searching = searching; this.dark = dark; this.done = done; Height = height;
            RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); RowDefinitions.Add(new RowDefinition()); RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            box = new TextBox { BorderThickness = new Thickness(0), Background = Brushes.Transparent, FontSize = 14.5, VerticalContentAlignment = VerticalAlignment.Center, FocusVisualStyle = null, MaxLength = 200 }.Colour(Control.ForegroundProperty, "Ink").Colour(TextBoxBase.CaretBrushProperty, "Ink").Colour(TextBoxBase.SelectionBrushProperty, "Accent");
            System.Windows.Automation.AutomationProperties.SetName(box, "Search");
            hint = Parts.Text("Search apps, settings and files", 14.5, false, "Quiet"); hint.IsHitTestVisible = false; hint.Margin = new Thickness(3, 0, 0, 0);
            var glass = Parts.Symbol("\uE721", 16); glass.Margin = new Thickness(18, 0, 12, 0); wipe = Parts.Button("Round", "\uE711", "Clear", () => { box.Clear(); box.Focus(); }); wipe.FontSize = 11; wipe.Margin = new Thickness(0, 0, 7, 0);
            var field = new DockPanel(); DockPanel.SetDock(glass, Dock.Left); DockPanel.SetDock(wipe, Dock.Right); field.Children.Add(glass); field.Children.Add(wipe); var middle = new Grid(); middle.Children.Add(hint); middle.Children.Add(box); field.Children.Add(middle);
            var top = new DockPanel { Margin = new Thickness(18, 18, 18, 8) }; Children.Add(top);
            if (phone != null)
            {
                // Shows or hides the phone; Start remembers which.
                void Side(bool on) { if (on) { Phone = new PhoneSide(phone, dark, done); SetColumn(Phone, 1); SetRowSpan(Phone, 3); Children.Add(Phone); } else if (Phone != null) { Children.Remove(Phone); Phone = null; } PhoneButton.SetResourceReference(Control.BackgroundProperty, on ? "TileOver" : "Tile"); PhoneButton.ToolTip = on ? "Hide the phone" : "Show the phone"; }
                PhoneButton = Parts.Button("Round", "\uE8EA", "Linked phone", () => { settings.ShowPhone = !settings.ShowPhone; phone = LinkedPhone.Read() ?? phone; Side(settings.ShowPhone); widen?.Invoke(settings.ShowPhone ? Wide + PhoneSide.Wide : Wide); box.Focus(); }); PhoneButton.Width = PhoneButton.Height = 46; Shape.SetCorner(PhoneButton, new CornerRadius(23)); PhoneButton.Margin = new Thickness(8, 0, 0, 0); DockPanel.SetDock(PhoneButton, Dock.Right); top.Children.Add(PhoneButton); Side(settings.ShowPhone);
            }
            top.Children.Add(new Border { Height = 46, CornerRadius = new CornerRadius(23), Child = field }.Colour(Border.BackgroundProperty, "Tile"));

            scroll = new ScrollViewer { Content = page, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false, Margin = new Thickness(18, 0, 10, 0) }; SetRow(scroll, 1); Children.Add(scroll);
            var foot = Foot(); SetRow(foot, 2); Children.Add(foot);

            files.Tick += (s, e) => { files.Stop(); ShowFiles(box.Text); };
            box.TextChanged += (s, e) => Typed(); PreviewKeyDown += Keys;
            Catalog.Changed += AppsChanged; Loaded += (s, e) => Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(() => Keyboard.Focus(box)));
            Unloaded += (s, e) => { Catalog.Changed -= AppsChanged; files.Stop(); };
            Typed(); _ = Catalog.Refresh(); Warm(settings, Home);
        }

        // Brings the user's Windows Start pins over the first time; after that PillDock keeps its own.
        static bool warming;
        public static async void Warm(Settings s, Action pinsReady = null)
        {
            if (Catalog.Apps.Count == 0) await Catalog.Refresh();
            if (s.StartPins != null || warming || Catalog.Apps.Count == 0) return;
            warming = true; var pins = await Catalog.WindowsPins(); warming = false;
            s.StartPins = pins.Count > 0 ? pins : Catalog.Apps.OrderByDescending(a => a.Uses).Take(2 * Columns).Select(a => a.Id).ToList(); pinsReady?.Invoke();
        }

        void AppsChanged() => Dispatcher.BeginInvoke(new Action(() => { if (IsLoaded && Catalog.Apps.Count != homeApps) Home(); }));

        // ---- building blocks

        static FrameworkElement Icon(Entry e, double size)
        {
            if (e.Kind == EntryKind.Setting || e.Kind == EntryKind.Web) return new Border { Width = size, Height = size, CornerRadius = new CornerRadius(size / 2), Child = Parts.Symbol(e.Kind == EntryKind.Web ? "\uE774" : "\uE713", size * .5) }.Colour(Border.BackgroundProperty, "Track");
            var holder = new Grid { Width = size, Height = size }; var i = new Image(); RenderOptions.SetBitmapScalingMode(i, BitmapScalingMode.HighQuality); holder.Children.Add(i);
            Icons.Get(e.Open, b => { if (b != null) i.Source = b; else holder.Children.Add(Parts.Symbol(e.Kind == EntryKind.File ? "\uE8A5" : "\uECAA", size * .7)); }, 96); return holder;
        }

        Button Tile(Entry e)
        {
            var name = Parts.Text(e.Name, 11.5); name.TextAlignment = TextAlignment.Center; name.TextWrapping = TextWrapping.Wrap; name.MaxHeight = 32; name.Margin = new Thickness(2, 7, 2, 0);
            var s = new StackPanel(); s.Children.Add(Icon(e, 40)); s.Children.Add(name); var b = Clickable(s, e); b.Height = 92; b.Padding = new Thickness(3, 10, 3, 0); b.VerticalContentAlignment = VerticalAlignment.Top; return b;
        }

        Button Line(Entry e, double icon = 30, bool detail = true, double height = 50)
        {
            var words = new StackPanel { Margin = new Thickness(11, 0, 4, 1), VerticalAlignment = VerticalAlignment.Center }; words.Children.Add(Parts.Text(e.Name, 12.5, false)); if (detail) words.Children.Add(Parts.Text(e.Detail, 11.5, false, "Quiet"));
            var pic = Icon(e, icon); DockPanel.SetDock(pic, Dock.Left); var d = new DockPanel(); d.Children.Add(pic); d.Children.Add(words); var b = Clickable(d, e); b.Height = height; b.Padding = new Thickness(10, 0, 8, 0); return b;
        }

        Button Clickable(object content, Entry e)
        {
            var b = Parts.Button("Row", content, e.Name, () => Open(e)); b.Focusable = true;
            if (e.Kind == EntryKind.App) { b.ContextMenu = new ContextMenu(); b.ContextMenuOpening += (s, a) => b.ContextMenu = MenuFor(e); }
            return b;
        }

        internal ContextMenu MenuFor(Entry e)
        {
            var m = new ContextMenu(); MenuHost.Dress(m, dark()); m.Items.Add(MenuHost.Item("Open", () => Open(e), "\uE8A7"));
            if (!e.Packaged) m.Items.Add(MenuHost.Item("Run as administrator", () => { done(); Admin(e); }, "\uE7EF"));
            m.Items.Add(new Separator()); var pins = settings.StartPins ??= new List<string>(); int at = pins.IndexOf(e.Id);
            void Changed() { settings.StartPinsEdited(); if (box.Text.Length == 0) Home(); }
            if (at < 0) m.Items.Add(MenuHost.Item("Pin to Start", () => { pins.Add(e.Id); Changed(); }, "\uE718"));
            else
            {
                if (at > 0) m.Items.Add(MenuHost.Item("Move to front", () => { pins.RemoveAt(at); pins.Insert(0, e.Id); Changed(); }, "\uE76B"));
                m.Items.Add(MenuHost.Item("Unpin from Start", () => { pins.RemoveAt(at); Changed(); }, "\uE77A"));
            }
            var dock = settings.Pins.FirstOrDefault(p => string.Equals(p.Aumid, e.Id, StringComparison.OrdinalIgnoreCase) || (e.Target != null && string.Equals(p.Path, e.Target, StringComparison.OrdinalIgnoreCase)));
            if (dock == null) m.Items.Add(MenuHost.Item("Pin to dock", () => { settings.Pins.Add(new Pin { Name = e.Name, Path = e.Target, Aumid = e.Id }); settings.PinsEdited(); }, "\uE90E"));
            else m.Items.Add(MenuHost.Item("Unpin from dock", () => { settings.Pins.Remove(dock); settings.PinsEdited(); }, "\uE77A"));
            return m;
        }

        void Open(Entry e) { done(); Parts.Open(e.Open); }
        static void Admin(Entry e)
        {
            try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(e.Target ?? e.Open) { UseShellExecute = true, Verb = "runas" })?.Dispose(); }
            catch (System.ComponentModel.Win32Exception ex) { if (ex.NativeErrorCode != 1223) Log.Error("admin " + e.Id, ex); } // 1223: the user said no
        }

        static void Head(Panel into, string title, Button more = null)
        {
            var d = new DockPanel { Margin = new Thickness(10, into.Children.Count == 0 ? 6 : 16, 4, 6), Height = 30 }; if (more != null) { more.VerticalAlignment = VerticalAlignment.Center; DockPanel.SetDock(more, Dock.Right); d.Children.Add(more); }
            d.Children.Add(Parts.Text(title, 14, true)); into.Children.Add(d);
        }
        static UniformGrid Grid(IEnumerable<FrameworkElement> items, int columns) { var g = new UniformGrid { Columns = columns, VerticalAlignment = VerticalAlignment.Top }; foreach (var i in items) g.Children.Add(i); return g; }

        // ---- before typing

        void Home()
        {
            if (box.Text.Length > 0) return;
            page.Children.Clear(); found.Clear(); Pins = Listed = 0; var apps = Catalog.Apps; homeApps = apps.Count;
            if (apps.Count == 0) { var wait = Parts.Text("Finding your apps", 13, false, "Quiet"); wait.HorizontalAlignment = HorizontalAlignment.Center; wait.Margin = new Thickness(0, 40, 0, 0); page.Children.Add(wait); return; }
            if (searching) SearchHome(apps); else StartHome(apps);
        }

        void StartHome(List<Entry> apps)
        {
            var pins = (settings.StartPins ?? new List<string>()).Select(id => apps.FirstOrDefault(a => a.Id.Equals(id, StringComparison.OrdinalIgnoreCase))).Where(a => a != null).ToList(); Pins = pins.Count;
            var more = pins.Count > 2 * Columns ? Parts.Button("Text", allPins ? "Show less" : "Show all", "Show all pinned apps", () => { allPins = !allPins; double at = scroll.VerticalOffset; Home(); scroll.ScrollToVerticalOffset(at); }) : null;
            Head(page, "Pinned", more); page.Children.Add(Grid(pins.Take(allPins ? int.MaxValue : 2 * Columns).Select(Tile), Columns));
            if (pins.Count == 0) { var none = Parts.Text("Right-click any app to pin it here", 12.5, false, "Quiet"); none.Margin = new Thickness(10, 0, 0, 6); page.Children.Add(none); }

            var fresh = apps.Where(a => a.Added != null).OrderByDescending(a => a.Added).Take(3).Select(a => new Entry { Kind = a.Kind, Id = a.Id, Name = a.Name, Target = a.Target, Detail = "Recently added" }).ToList();
            var recent = new StackPanel(); page.Children.Add(recent); FillRecent(recent, "Recommended", fresh, 6, 3);

            // The long list comes a moment later, so the panel itself opens at once.
            var all = new StackPanel(); page.Children.Add(all);
            Dispatcher.BeginInvoke(DispatcherPriority.ContextIdle, new Action(() =>
            {
                if (!page.Children.Contains(all)) return;
                Head(all, "All apps");
                foreach (var g in apps.GroupBy(a => char.IsLetter(a.Name[0]) ? char.ToUpper(a.Name[0]).ToString() : "#"))
                {
                    var letter = Parts.Text(g.Key, 12, true, "Quiet"); letter.Margin = new Thickness(11, 8, 0, 2); all.Children.Add(letter); all.Children.Add(Grid(g.Select(a => Line(a, 26, false, 42)), 3)); Listed += g.Count();
                }
            }));
        }

        async void FillRecent(StackPanel into, string title, List<Entry> first, int most, int columns)
        {
            var list = first.Concat(await Catalog.RecentFiles(most - first.Count)).ToList(); if (list.Count == 0 || !IsHome) return;
            Head(into, title); into.Children.Add(Grid(list.Select(e => Line(e)), columns));
        }
        bool IsHome => box.Text.Length == 0;

        void SearchHome(List<Entry> apps)
        {
            Head(page, "Top apps"); page.Children.Add(Grid(apps.OrderByDescending(a => a.Uses).ThenByDescending(a => a.LastUsed).Take(Columns).Select(Tile), Columns));
            var left = new StackPanel(); var right = new StackPanel { Margin = new Thickness(6, 0, 0, 0) }; var two = new UniformGrid { Columns = 2, Margin = new Thickness(0, 4, 0, 0) }; two.Children.Add(left); two.Children.Add(right); page.Children.Add(two);
            Head(left, "Recent apps"); foreach (var a in apps.Where(a => a.LastUsed > default(DateTime)).OrderByDescending(a => a.LastUsed).Take(5)) left.Children.Add(Line(new Entry { Kind = a.Kind, Id = a.Id, Name = a.Name, Target = a.Target, Detail = Catalog.When(a.LastUsed) }));
            FillRecent(right, "Recent files", new List<Entry>(), 5, 1);
            Head(page, "Settings"); var chips = new WrapPanel { Margin = new Thickness(4, 0, 0, 8) };
            foreach (var n in new[] { "Windows Update", "Display", "Installed apps", "Storage", "Bluetooth & devices" }) { var e = Catalog.Settings.First(x => x.Name == n); var c = Parts.Button("Text", n, n, () => Open(e)); c.Margin = new Thickness(4); c.Padding = new Thickness(15, 8, 15, 8); chips.Children.Add(c); }
            page.Children.Add(chips); Listed = apps.Count;
        }

        // ---- results

        void Typed()
        {
            hint.Visibility = box.Text.Length == 0 ? Visibility.Visible : Visibility.Hidden; wipe.Visibility = box.Text.Length == 0 ? Visibility.Hidden : Visibility.Visible; files.Stop(); scroll.ScrollToTop();
            string q = box.Text.Trim(); if (q.Length == 0) { if (box.Text.Length == 0) Home(); return; }
            rest = Mouse.GetPosition(this); page.Children.Clear(); found.Clear(); chosen = 0; var hits = Catalog.Find(q);
            var web = new Entry { Kind = EntryKind.Web, Id = "https://www.google.com/search?q=" + Uri.EscapeDataString(q), Name = q, Detail = "Search the web" };
            if (hits.Count > 0) { Head(page, "Best match"); Add(page, hits[0], true); }
            void Group(string title, EntryKind k, int most) { var g = hits.Skip(1).Where(h => h.Kind == k).Take(most).ToList(); if (g.Count == 0) return; Head(page, title); foreach (var e in g) Add(page, e); }
            Group("Apps", EntryKind.App, 5); Group("Settings", EntryKind.Setting, 3); Head(page, "Web"); Add(page, web);
            fileRows = new StackPanel(); page.Children.Add(fileRows); Choose(0); if (q.Length > 1) files.Start();
        }

        void Add(Panel into, Entry e, bool best = false) { var b = Line(e, best ? 40 : 30, true, best ? 66 : 50); found.Add((b, e)); into.Children.Add(b); b.MouseMove += (s, a) => { var at = a.GetPosition(this); if ((at - rest).Length < 3) return; rest = at; Choose(found.FindIndex(f => f.row == b)); }; }

        async void ShowFiles(string q)
        {
            var hits = await Catalog.FindFiles(q, 8); if (box.Text != q || hits.Count == 0 || fileRows.Children.Count > 0) return;
            Head(fileRows, "Files"); foreach (var e in hits) Add(fileRows, e); Choose(chosen);
        }

        void Choose(int i)
        {
            if (found.Count == 0) return; chosen = Math.Clamp(i, 0, found.Count - 1);
            for (int n = 0; n < found.Count; n++) if (n == chosen) found[n].row.SetResourceReference(Control.BackgroundProperty, "TileOver"); else found[n].row.Background = Brushes.Transparent;
        }

        void Keys(object sender, KeyEventArgs e)
        {
            if (found.Count > 0 && (e.Key == Key.Down || e.Key == Key.Up)) { Choose(chosen + (e.Key == Key.Down ? 1 : -1)); found[chosen].row.BringIntoView(); e.Handled = true; }
            else if (found.Count > 0 && e.Key == Key.Enter && box.IsKeyboardFocused) { Open(found[chosen].entry); e.Handled = true; }
        }
        protected override void OnPreviewTextInput(TextCompositionEventArgs e) { if (!box.IsKeyboardFocused && e.Text.Length > 0 && !char.IsControl(e.Text[0]) && e.Text != " ") { box.Focus(); box.AppendText(e.Text); box.CaretIndex = box.Text.Length; e.Handled = true; } base.OnPreviewTextInput(e); }

        // ---- account and power

        FrameworkElement Foot()
        {
            var d = new DockPanel { Margin = new Thickness(20, 8, 20, 14), LastChildFill = false }; FrameworkElement face;
            try { face = Account.Picture is string p ? new Ellipse { Width = 34, Height = 34, Fill = new ImageBrush(Photo(p)) { Stretch = Stretch.UniformToFill } } : null; } catch (Exception ex) when (ex is System.IO.IOException || ex is NotSupportedException) { face = null; }
            face ??= new Border { Width = 34, Height = 34, CornerRadius = new CornerRadius(17), Child = Parts.Symbol("\uE77B", 16) }.Colour(Border.BackgroundProperty, "Track");
            var name = Parts.Text(Account.Name, 13); name.Margin = new Thickness(10, 0, 6, 0); var who = new StackPanel { Orientation = Orientation.Horizontal }; who.Children.Add(face); who.Children.Add(name);
            var me = Parts.Button("Row", who, "Your account", () => { done(); Parts.Open("ms-settings:yourinfo"); }); me.Height = 44; me.Padding = new Thickness(6, 0, 8, 0); d.Children.Add(me);
            Power = Parts.Button("Round", "\uE7E8", "Power", () => { }); Power.VerticalAlignment = VerticalAlignment.Center; DockPanel.SetDock(Power, Dock.Right); d.Children.Add(Power);
            Power.Click += (s, e) =>
            {
                var m = new ContextMenu { PlacementTarget = Power, Placement = PlacementMode.Top, HorizontalOffset = -150 }; MenuHost.Dress(m, dark());
                void Way(string text, string glyph, Action go) => m.Items.Add(MenuHost.Item(text, () => { done(); go(); }, glyph));
                Way("Lock", "\uE72E", Account.Lock); Way("Sleep", "\uE708", Account.Sleep); Way("Sign out", "\uF3B1", Account.SignOut); m.Items.Add(new Separator()); Way("Restart", "\uE777", Account.Restart); Way("Shut down", "\uE7E8", Account.TurnOff); m.IsOpen = true; MenuHost.Current = m;
            };
            var gear = Parts.Button("Round", "\uE713", "Windows settings", () => { done(); Parts.Open("ms-settings:"); }); gear.VerticalAlignment = VerticalAlignment.Center; DockPanel.SetDock(gear, Dock.Right); d.Children.Add(gear); return d;
        }
        static BitmapImage Photo(string path) { var b = new BitmapImage(); b.BeginInit(); b.CacheOption = BitmapCacheOption.OnLoad; b.DecodePixelWidth = 96; b.UriSource = new Uri(path); b.EndInit(); b.Freeze(); return b; }
    }
}
