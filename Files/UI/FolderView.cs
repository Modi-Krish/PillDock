using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using PillDock.Overlays;

namespace PillDock.Files
{
    // One folder on the screen: its list, what can be done with it, and the way that led here. A window shows one or two of them per tab.
    sealed class FolderView : Border
    {
        readonly FilesWindow host; readonly ListBox list = new ListBox(); readonly TextBlock status, note, bannerText; readonly Border banner, capsule, band; readonly StackPanel bannerButtons, actions; readonly Dictionary<Column, TextBlock> arrows = new Dictionary<Column, TextBlock>(); readonly Grid head;
        readonly Stack<string> before = new Stack<string>(), after = new Stack<string>(); readonly DispatcherTimer again = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(260) }; readonly TranslateTransform capsuleAt = new TranslateTransform(0, 12);
        FileItem[] entries = Array.Empty<FileItem>(); CancellationTokenSource reading, weighing; FileSystemWatcher watch; string filter = ""; DateTime lastRead; FileItem renaming, target; int fits = -1;
        // Whether the files in the list are really those of this place. Not so from the moment one leaves for another folder until that one has been read, and not while searching.
        bool settled; string word, marking; System.Collections.ObjectModel.ObservableCollection<FileItem> found; // what to say instead of files; what to mark once they are there; what a running search has found so far

        public string Place { get; private set; } public string Query { get; private set; } public Shape View { get; private set; } public Column By { get; private set; } public bool Down { get; private set; }
        public bool InBin => Place == Bin.Place; public bool InArchive { get; private set; } public bool Gone { get; private set; }
        public bool CanChange => !InBin && !InArchive; public bool CanBack => before.Count > 0; public bool CanForward => after.Count > 0; public string Filter => filter;
        public ListBox List => list; public int Count => entries.Length; public string Note => note.Text; public string Status => status.Text;
        public event Action Arrived, Went, Chosen; // a folder is on the screen; the place has changed; the selection has changed

        public FolderView(FilesWindow host)
        {
            this.host = host; View = host.Memory.View == Shape.Space ? Shape.List : host.Memory.View; By = host.Memory.By; Down = host.Memory.Down; CornerRadius = new CornerRadius(16); this.Colour(BackgroundProperty, "Plate"); BorderThickness = new Thickness(1.5); BorderBrush = Brushes.Transparent;
            AutomationProperties.SetName(list, "Files"); list.SelectionMode = SelectionMode.Extended; list.AllowDrop = true; list.SelectionChanged += (s, e) => Chose();
            list.PreviewMouseLeftButtonDown += Pressed; list.PreviewMouseMove += Moved;
            // A list box holds on to the mouse after a click and then chooses whatever row the pointer passes. Dragging would take along the wrong file.
            list.AddHandler(MouseLeftButtonDownEvent, new MouseButtonEventHandler((s, e) => { if (!framing && list.IsMouseCaptured) list.ReleaseMouseCapture(); }), true);
            list.PreviewMouseLeftButtonUp += Released; list.PreviewMouseRightButtonDown += (s, e) => { Choose(e.OriginalSource, e.GetPosition); list.Focus(); e.Handled = true; }; list.PreviewMouseRightButtonUp += (s, e) => { Menu(); e.Handled = true; };
            list.PreviewMouseDown += (s, e) => { if (e.ChangedButton == MouseButton.Middle && At(e.OriginalSource) is FileItem { IsFolder: true } x) { host.NewTab(x.Path, false); e.Handled = true; } };
            list.DragOver += (s, e) => { Over(e); e.Handled = true; }; list.DragLeave += (s, e) => Aim(null); list.Drop += (s, e) => { var x = target; Aim(null); if (CanChange) host.Dropped(e, x?.Path ?? Place); e.Handled = true; };
            list.Loaded += (s, e) => { if (FilesWindow.Find<ScrollViewer>(list) is ScrollViewer v) Glide.Attach(v); }; list.GotKeyboardFocus += (s, e) => host.Front(this); PreviewMouseDown += (s, e) => host.Front(this);

            head = new Grid { Height = 34, Margin = new Thickness(6, 4, 12, 0) }; head.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(42) }); head.ColumnDefinitions.Add(new ColumnDefinition());
            foreach (var w in new[] { "WideChanged", "WideKind", "WideSize" }) { var c = new ColumnDefinition(); c.SetResourceReference(ColumnDefinition.WidthProperty, w); head.ColumnDefinitions.Add(c); }
            void Head(Column c, string name, int at, bool right = false)
            {
                var arrow = Parts.Symbol("", 9, "Quiet"); arrow.Margin = new Thickness(6, 1, 0, 0); arrows[c] = arrow; var row = new StackPanel { Orientation = Orientation.Horizontal }; row.Children.Add(Parts.Text(name, 12, true, "Quiet")); row.Children.Add(arrow);
                var b = Parts.Button("Row", row, "Sort by " + name.ToLowerInvariant(), () => SortBy(c)); b.Height = 26; b.Padding = new Thickness(8, 0, 8, 0); b.Focusable = false; b.HorizontalAlignment = right ? HorizontalAlignment.Right : HorizontalAlignment.Left; b.Margin = right ? new Thickness(0, 0, 6, 0) : new Thickness(-8, 0, 0, 0); Overlays.Shape.SetCorner(b, new CornerRadius(9)); Grid.SetColumn(b, at); head.Children.Add(b);
            }
            Head(Column.Name, "Name", 1); Head(Column.Changed, "Changed", 2); Head(Column.Kind, "Kind", 3); Head(Column.Size, "Size", 4, true);

            bannerText = Parts.Text("", 12.5); bannerButtons = new StackPanel { Orientation = Orientation.Horizontal }; var line = new DockPanel(); DockPanel.SetDock(bannerButtons, Dock.Right); line.Children.Add(bannerButtons); line.Children.Add(bannerText); banner = new Border { Child = line, CornerRadius = new CornerRadius(12), Margin = new Thickness(8, 8, 8, 0), Padding = new Thickness(12, 5, 6, 5), Visibility = Visibility.Collapsed }.Colour(BackgroundProperty, "Tile");
            note = Parts.Text("", 13, false, "Quiet"); note.HorizontalAlignment = HorizontalAlignment.Center; note.TextWrapping = TextWrapping.Wrap; note.TextAlignment = TextAlignment.Center; note.Margin = new Thickness(30); note.IsHitTestVisible = false;
            status = Parts.Text("", 12, false, "Quiet"); status.Margin = new Thickness(18, 0, 18, 2);
            // What can be done with the chosen files floats up only when there are some.
            actions = new StackPanel { Orientation = Orientation.Horizontal }; capsule = new Border { Child = actions, CornerRadius = new CornerRadius(18), Padding = new Thickness(4, 2, 4, 2), HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 0, 8, 6), RenderTransform = capsuleAt, Opacity = 0, IsHitTestVisible = false }.Colour(BackgroundProperty, "Tile");
            var foot = new Grid { Height = 46 }; status.HorizontalAlignment = HorizontalAlignment.Left; foot.Children.Add(status); foot.Children.Add(capsule);
            band = new Border { CornerRadius = new CornerRadius(4), BorderThickness = new Thickness(1), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Visibility = Visibility.Collapsed, IsHitTestVisible = false }.Colour(BackgroundProperty, "Pick").Colour(BorderBrushProperty, "Accent");
            var middle = new Grid { ClipToBounds = true }; middle.Children.Add(list); middle.Children.Add(note); middle.Children.Add(band);
            var page = new DockPanel(); DockPanel.SetDock(banner, Dock.Top); DockPanel.SetDock(head, Dock.Top); DockPanel.SetDock(foot, Dock.Bottom); foreach (UIElement e in new UIElement[] { banner, head, foot, middle }) page.Children.Add(e); Child = page;
            SizeChanged += (s, e) => { double w = e.NewSize.Width; int room = w < 470 ? 0 : w < 560 ? 1 : w < 640 ? 2 : 3; if (room == fits) return; fits = room; Resources["WideKind"] = new GridLength(room < 3 ? 0 : 150); Resources["WideChanged"] = new GridLength(room < 1 ? 0 : 168); Tell(); }; // only when it matters: every row listens to these
            again.Tick += (s, e) => { if (renaming != null || Counting || (!settled && Query == null) || (DateTime.UtcNow - lastRead).TotalMilliseconds < 700) return; again.Stop(); if (Query == null) Read(Place, null); }; Shaped(); Marks();
        }

        // ---- going places

        public void Go(string path, string select = null) { if (Place != null && !Names.Same(Place, path)) { before.Push(Place); after.Clear(); } Read(path, select); }
        public void Back() { if (Query != null) { EndSearch(); return; } if (before.Count == 0) return; var from = Place; after.Push(Place); Read(before.Pop(), from); }
        public void Forward() { if (after.Count == 0) return; before.Push(Place); Read(after.Pop(), null); }
        public string Above => Place == null || InBin ? null : Path.GetDirectoryName(Place);
        public void Up() { var p = Above; if (p == null) return; Query = null; var from = Place; before.Push(Place); after.Clear(); Read(p, from); }
        public void Refresh(string select = null) { if (Query != null) return; if (renaming != null) again.Start(); else Read(Place, select); } // a name being typed comes first
        public void Soon() { if (Query == null && Place != null) again.Start(); } // the window has come to the front
        public void Open(FileItem e)
        {
            if (InBin) { host.Explain($"“{e.Name}” is in the Recycle Bin", "Put it back first, then you can open it."); return; }
            if (e.IsFolder || (Archives.Is(e.Name) && !e.Packed && !e.Name.EndsWith(".iso", StringComparison.OrdinalIgnoreCase))) Go(e.Path); else if (e.Packed) OpenPacked(e); else Parts.Open(e.Path);
        }
        async void OpenPacked(FileItem e) { try { var p = await Task.Run(() => Archives.One(e.Path, default)); if (p != null) Parts.Open(p); } catch (Exception ex) when (ex is IOException || ex is Refused || ex is UnauthorizedAccessException) { host.Explain("This file can't be opened", ex.Message); } }

        // Reads in the background; whatever was being read before is given up. The old list stays until the new one is there, so nothing flashes.
        async void Read(string path, string select)
        {
            if (path == null) return; if (path != Bin.Place) try { path = Path.GetFullPath(path); } catch (Exception ex) when (ex is ArgumentException || ex is NotSupportedException || ex is PathTooLongException) { }
            if (!Names.Same(Place, path)) EndRename(true); // like clicking anywhere else
            reading?.Cancel(); again.Stop(); var mine = reading = new CancellationTokenSource(); var stop = mine.Token; bool moved = !Names.Same(Place, path) || Query != null; Query = null; found = null;
            if (moved) { settled = false; marking = null; filter = ""; weighing?.Cancel(); Unwatch(); if (View == Shape.Space) { View = host.Memory.View == Shape.Space ? Shape.List : host.Memory.View; By = host.Memory.By; Down = host.Memory.Down; Shaped(); } }
            marking = select ??= marking; // a second look at the same folder doesn't forget what the first one was to mark
            Place = path; renaming = null; Went?.Invoke(); bool all = host.Memory.Hidden, reverse = Down, bin = InBin, packed = false; var column = By;
            var slow = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(300) }; slow.Tick += (s, e) => { slow.Stop(); if (reading == mine && !settled) { entries = Array.Empty<FileItem>(); word = "Reading this folder…"; Fill(); Tell(); } }; slow.Start();
            FileItem[] got = null; string trouble = null;
            try { got = await Task.Run(() => { packed = !bin && !Directory.Exists(path) && Archives.Split(path, out _, out _); return Listing.Sort(Listing.Show(path, all, stop), column, reverse, stop); }, stop); }
            catch (OperationCanceledException) { }
            catch (UnauthorizedAccessException) { trouble = "Windows doesn't let you open this folder."; }
            catch (DirectoryNotFoundException) { trouble = "This folder isn't there any more."; }
            catch (Exception ex) when (ex is IOException || ex is ArgumentException || ex is AggregateException) { trouble = packed ? ex.Message : "This folder can't be read right now.\n" + ex.Message; }
            slow.Stop(); if (reading != mine || Gone || (got == null && trouble == null)) return; lastRead = DateTime.UtcNow; InArchive = packed; Banner(); bool fresh = !settled; settled = true; word = trouble; marking = null;
            var chosen = fresh ? new HashSet<string>() : Selected.Select(e => e.Name).ToHashSet(StringComparer.OrdinalIgnoreCase); var view = FilesWindow.Find<ScrollViewer>(list); double at = fresh ? 0 : view?.VerticalOffset ?? 0;
            // Rows that haven't changed stay the same, with their icons and sizes. If nothing has changed at all, nothing is touched.
            got ??= Array.Empty<FileItem>();
            if (!fresh && entries.Length > 0) {
                var old = new Dictionary<string, FileItem>(StringComparer.Ordinal); foreach (var e in entries) old.TryAdd(e.Path, e); for (int i = 0; i < got.Length; i++) if (old.TryGetValue(got[i].Path, out var o)) if (o.Like(got[i])) got[i] = o; else if (o.IsFolder && got[i].IsFolder && o.Weighed >= 0) got[i].Weighed = o.Weighed;
                if (column == Column.Size && got.Any(e => e.Weighed >= 0)) got = Listing.Sort(got, column, reverse, default); // only the ones kept know how much is in them
                if (got.AsSpan().SequenceEqual(entries)) { if (select != null) Pick(select); if (column != By || reverse != Down) Resort(); Watch(); Tell(); Done(); return; }
            }
            entries = got; Fill(); if (fresh) view?.ScrollToTop(); else { list.UpdateLayout(); view?.ScrollToVerticalOffset(at); }
            if (select != null) Pick(select); else if (chosen.Count is > 0 and < 2000) foreach (var e in entries) if (chosen.Contains(e.Name)) list.SelectedItems.Add(e);
            if (column != By || reverse != Down) Resort(); // sorted differently in the meantime
            Shares();
            Watch(); Tell(); Done(); void Done() => Dispatcher.BeginInvoke(DispatcherPriority.ContextIdle, new Action(() => Arrived?.Invoke()));
        }
        void Pick(string path) { if (Array.Find(entries, e => Names.Same(e.Path, path)) is FileItem x) { list.SelectedItem = x; list.UpdateLayout(); list.ScrollIntoView(x); if (list.IsKeyboardFocusWithin || Keyboard.FocusedElement == null) FocusItem(x); } }
        public void PickAll(ICollection<string> paths) { var set = paths.ToHashSet(StringComparer.OrdinalIgnoreCase); list.UnselectAll(); FileItem first = null; foreach (var e in entries) if (set.Contains(e.Path)) { list.SelectedItems.Add(e); first ??= e; if (list.SelectedItems.Count > 2000) break; } if (first != null) list.ScrollIntoView(first); }
        void Fill()
        {
            list.ItemsSource = filter.Length == 0 ? entries : entries.Where(e => Finder.Match(filter)(e.Name)).ToArray(); if (Query != null) return;
            note.Text = word ?? (!settled ? "" : entries.Length == 0 ? InBin ? "The Recycle Bin is empty." : InArchive ? "There is nothing in here." : "This folder is empty." : list.Items.Count == 0 ? $"Nothing here is called “{filter}”." + (CanChange ? " Press Enter to look in all folders below." : "") : "");
        }

        // Windows tells about changes in the folder. Not on USB sticks: being told would keep them from being pulled out safely, so those are looked at again when the window comes to the front.
        async void Watch()
        {
            if (watch != null || InBin || InArchive || Gone) return; string at = Place;
            FileSystemWatcher w = null; try { w = await Task.Run(() => { var root = Path.GetPathRoot(at); if (root.StartsWith(@"\\") || new DriveInfo(root).DriveType != DriveType.Fixed || Places.Loose(root)) return null; return new FileSystemWatcher(at) { InternalBufferSize = 1 << 15, NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.Size | NotifyFilters.LastWrite | NotifyFilters.Attributes }; }); } catch (Exception ex) when (ex is IOException || ex is ArgumentException || ex is UnauthorizedAccessException) { return; }
            if (w == null) return; if (watch != null || Gone || Place != at) { w.Dispose(); return; } watch = w; void Soon() => Dispatcher.BeginInvoke(new Action(() => { if (watch == w && !again.IsEnabled) again.Start(); })); w.Changed += (s, e) => Soon(); w.Created += (s, e) => Soon(); w.Deleted += (s, e) => Soon(); w.Renamed += (s, e) => Soon(); w.Error += (s, e) => Soon();
            try { w.EnableRaisingEvents = true; } catch (Exception ex) when (ex is IOException || ex is ArgumentException || ex is UnauthorizedAccessException) { Unwatch(); }
        }
        void Unwatch() { var w = watch; watch = null; if (w != null) Task.Run(w.Dispose); }
        public void Leave() { Gone = true; reading?.Cancel(); weighing?.Cancel(); again.Stop(); Unwatch(); list.ItemsSource = null; }

        // ---- how it looks

        public void Shapes(Shape s) { if (View == s) return; bool was = View == Shape.Space; View = s; if (was) { weighing?.Cancel(); By = host.Memory.By; Down = host.Memory.Down; } Shaped(); if (s != Shape.Space) { host.Memory.View = s; Banner(); Resort(); } else Weigh(); Went?.Invoke(); }
        void Shaped()
        {
            var chosen = Selected; bool tiles = View == Shape.Pictures; list.SetResourceReference(StyleProperty, "EntryList"); if (tiles) { list.ItemsPanel = new ItemsPanelTemplate(new FrameworkElementFactory(typeof(TilePanel))); list.SetResourceReference(ItemsControl.ItemTemplateProperty, "PictureTile"); } else { list.ClearValue(ItemsControl.ItemsPanelProperty); list.ClearValue(ItemsControl.ItemTemplateProperty); }
            if (View != Shape.Space) foreach (var e in entries) e.Share = 0; var src = list.ItemsSource; list.ItemsSource = null; list.ItemsSource = src; foreach (var e in chosen.Take(2000)) list.SelectedItems.Add(e); Marks();
        }
        public void SortBy(Column c) { if (By == c) Down = !Down; else { By = c; Down = c is Column.Changed or Column.Size; } host.Memory.By = By; host.Memory.Down = Down; Resort(); }
        async void Resort() { Marks(); if (found != null) return; var now = entries; var (by, turned) = (By, Down); var got = await Task.Run(() => Listing.Sort(now, by, turned, default)); if (entries != now || by != By || turned != Down) return; entries = got; var chosen = Selected; Fill(); foreach (var e in chosen.Take(2000)) list.SelectedItems.Add(e); }
        void Marks() { foreach (var (c, t) in arrows) t.Text = c != By ? "" : Down ? "\uE70D" : "\uE70E"; }
        public void Narrow(string text) { if (Query != null) return; filter = text; Fill(); Tell(); }

        // Looks in all folders below this one as well.
        public async void Search(string text)
        {
            if (!CanChange || text.Trim().Length == 0) return; reading?.Cancel(); weighing?.Cancel(); Unwatch(); again.Stop(); var mine = reading = new CancellationTokenSource(); Query = text; filter = ""; settled = false; word = marking = null; var things = found = new System.Collections.ObjectModel.ObservableCollection<FileItem>(); var order = (By, Down); entries = Array.Empty<FileItem>(); list.ItemsSource = things; note.Text = "Looking…"; Banner(); Went?.Invoke();
            bool hidden = host.Memory.Hidden; string at = Place; try { await Task.Run(() => Finder.Search(at, text, hidden, mine.Token, some => Dispatcher.Invoke(() => { if (reading != mine) return; foreach (var e in some) things.Add(e); note.Text = ""; status.Text = $"Looking…   {Say.Count(things.Count, "thing", "things")} so far"; }))); } catch (OperationCanceledException) { }
            if (reading != mine || Gone) return; entries = things.ToArray(); found = null; if (things.Count == 0) note.Text = $"Nothing below this folder is called “{text}”."; if (View == Shape.Space) Weigh(); else if (order != (By, Down)) Resort(); Tell(); Arrived?.Invoke();
        }
        public void EndSearch() { if (Query == null) return; Read(Place, null); }

        // How much everything here takes, the largest first.
        public async void Weigh(IEnumerable<FileItem> only = null)
        {
            if (only != null && View == Shape.Space && Counting) return; // it is being counted already
            weighing?.Cancel(); var mine = weighing = new CancellationTokenSource(); var folders = (only ?? entries).Where(e => e.IsFolder && !e.Packed && e.Thrown == null).ToList(); bool space = only == null; left = space ? folders.Count : 0; Banner();
            if (space) { By = Column.Size; Down = true; Marks(); Shares(); }
            try { using var two = new SemaphoreSlim(2); await Task.WhenAll(folders.Select(async f => { await two.WaitAsync(mine.Token); try { long n = await Task.Run(() => Finder.Weigh(f.Path, mine.Token, now => Dispatcher.BeginInvoke(new Action(() => { if (weighing == mine) f.Weighed = now; })))); if (weighing != mine) return; f.Weighed = n; if (space) left--; Shares(); Tell(); } finally { two.Release(); } })); } catch (OperationCanceledException) { return; }
            if (weighing != mine) return; weighing = null; if (space) { Shares(); Resort(); } Arrived?.Invoke();
        }
        int left; bool Counting => weighing is { IsCancellationRequested: false }; // folders not counted yet
        void Shares()
        {
            if (View != Shape.Space) return; double most = entries.Select(e => (double)Math.Max(e.Length, e.Weighed)).Append(1).Max(); foreach (var e in entries) e.Share = Math.Max(0, Math.Max(e.Length, e.Weighed)) / most;
            if (Query == null) bannerText.Text = $"What takes the space here: {Say.Size(entries.Sum(e => Math.Max(0, Math.Max(e.Length, e.Weighed))))}" + (left > 0 ? $"   ·   counting, {Say.Count(left, "folder", "folders")} left" : "");
        }

        void Banner()
        {
            bannerButtons.Children.Clear(); void Add(string text, Action run) { var b = Parts.Button("Text", text, text, run); b.Focusable = false; b.Margin = new Thickness(6, 0, 0, 0); bannerButtons.Children.Add(b); }
            if (Query != null) { bannerText.Text = $"“{Query}” in {FilesWindow.TitleOf(Place)} and below"; Add("Close", EndSearch); } else if (InBin) { bannerText.Text = "Recycle Bin"; Add("Empty the bin", EmptyBin); }
            else if (InArchive) { bannerText.Text = "You are looking into an archive"; Add("Take everything out", () => TakeOut(null)); } else if (View == Shape.Space) { Add("Done", () => { Shapes(host.Memory.View == Shape.Space ? Shape.List : host.Memory.View); }); }
            banner.Visibility = bannerButtons.Children.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        }

        // ---- choosing

        public List<FileItem> Selected => list.SelectedItems.Cast<FileItem>().ToList();
        public List<string> Paths => list.SelectedItems.Cast<FileItem>().Select(e => e.Path).ToList();
        void Chose() { Tell(); Chosen?.Invoke(); }
        void Tell()
        {
            int n = list.SelectedItems.Count, shown = list.Items.Count; string all = filter.Length > 0 && shown != entries.Length ? $"{shown:N0} of {entries.Length:N0} items" : Say.Count(Query != null ? shown : entries.Length, "item", "items");
            if (n == 0) status.Text = shown == 0 && entries.Length == 0 ? "" : all; else { long size = 0; bool folders = false; foreach (FileItem e in list.SelectedItems) { size += Math.Max(e.Length, Math.Max(0, e.Weighed)); folders |= e.IsFolder && e.Weighed < 0 && e.Thrown == null; } status.Text = $"{n:N0} selected" + (folders ? "" : ", " + Say.Size(size)); }
            Actions(n);
        }
        string shownActions = "";
        void Actions(int n)
        {
            var some = n == 0 ? "" : InBin ? "bin" : InArchive ? "archive" : (n == 1 ? "one" : "many") + (ActualWidth < 560 ? " small" : ""); if (some == shownActions) return; bool was = shownActions.Length > 0; shownActions = some;
            if (some.Length > 0)
            {
                actions.Children.Clear(); void Add(string glyph, string name, Action run) { var b = Parts.Button("Round", glyph, name, run); b.Width = 36; b.Height = 32; b.FontSize = 14; b.ToolTip = name; b.Focusable = false; actions.Children.Add(b); }
                if (InBin) { Add("\uE7A7", "Put back", Restore); Add("\uE74D", "Delete for good", () => Delete(true)); } else if (InArchive) { if (n == 1) Add("\uE7B3", "Look (Space)", () => host.Look(this)); Add("\uE8C8", "Copy", () => Copy(false)); Add("\uE8B7", "Take out", () => TakeOut(Selected)); }
                else { if (n == 1) Add("\uE7B3", "Look (Space)", () => host.Look(this)); if (!some.EndsWith("small")) { Add("\uE8C6", "Cut", () => Copy(true)); Add("\uE8C8", "Copy", () => Copy(false)); } Add("\uE8AC", n == 1 ? "Rename (F2)" : "Rename all (F2)", Rename); if (!some.EndsWith("small")) Add("\uE72D", "Share", Share); Add("\uE74D", "Delete", () => Delete(false)); Add("\uE712", "More", Menu); }
            }
            bool on = some.Length > 0; if (on == was) return; capsule.IsHitTestVisible = on; var time = TimeSpan.FromMilliseconds((on ? 180 : 110) / Glass.Motion.Speed); capsule.BeginAnimation(OpacityProperty, new DoubleAnimation(on ? 1 : 0, time)); capsuleAt.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(on ? 0 : 12, time) { EasingFunction = new CubicEase() });
        }
        static FileItem At(object source) { for (var e = source as DependencyObject; e != null && e is not ListBox; e = e is Visual ? VisualTreeHelper.GetParent(e) : LogicalTreeHelper.GetParent(e)) if (e is ListBoxItem i) return i.Content as FileItem; return null; }
        public void FocusItem(FileItem x) { list.UpdateLayout(); if (list.ItemContainerGenerator.ContainerFromItem(x) is ListBoxItem i) i.Focus(); else list.Focus(); }
        public RECT? Where(FileItem x) { if (list.ItemContainerGenerator.ContainerFromItem(x) is not ListBoxItem i || !i.IsVisible) return null; var a = i.PointToScreen(new Point(0, 0)); var b = i.PointToScreen(new Point(View == Shape.Pictures ? i.ActualWidth : Math.Min(60, i.ActualWidth), i.ActualHeight)); return new RECT((int)a.X, (int)a.Y, (int)b.X, (int)b.Y); }

        // ---- the mouse: opening, dragging files, and drawing a frame around some

        Point down; FileItem held; bool one, framing; double frameTop; HashSet<object> had = new HashSet<object>();
        void Pressed(object s, MouseButtonEventArgs e)
        {
            if (FilesWindow.Within<ScrollBar>(e.OriginalSource) != null || FilesWindow.Within<TextBox>(e.OriginalSource) != null) return; EndRename(true); var x = At(e.OriginalSource); down = e.GetPosition(list); held = x; one = false; bool plain = Keyboard.Modifiers == ModifierKeys.None;
            if (x == null) { if (plain) list.UnselectAll(); list.Focus(); had = plain ? new HashSet<object>() : list.SelectedItems.Cast<object>().ToHashSet(); framing = true; frameTop = down.Y + Offset; list.CaptureMouse(); e.Handled = true; return; }
            if (e.ClickCount == 2 && plain) { held = null; Open(x); e.Handled = true; return; }
            if (plain && list.SelectedItems.Contains(x)) { one = true; FocusItem(x); e.Handled = true; } // several may be dragged together, so this only becomes a choice of one when the button comes up
        }
        double Offset => FilesWindow.Find<ScrollViewer>(list)?.VerticalOffset ?? 0;
        void Moved(object s, MouseEventArgs e)
        {
            if (e.LeftButton != MouseButtonState.Pressed) return; var p = e.GetPosition(list);
            if (framing) { Frame(p); return; }
            if (held == null || (Math.Abs(p.X - down.X) < 5 && Math.Abs(p.Y - down.Y) < 5) || InBin || InArchive) return;
            var grabbed = held; held = null; one = false; if (!list.SelectedItems.Contains(grabbed)) return; var paths = Paths; /* never anything but what was grabbed */ var data = new DataObject(); var files = new StringCollection(); files.AddRange(paths.ToArray()); data.SetFileDropList(files);
            try { DragDrop.DoDragDrop(list, data, DragDropEffects.Copy | DragDropEffects.Move | DragDropEffects.Link); } catch (System.Runtime.InteropServices.COMException ex) { Log.Error("drag", ex); }
        }
        void Released(object s, MouseButtonEventArgs e) { if (framing) { framing = false; list.ReleaseMouseCapture(); band.Visibility = Visibility.Collapsed; } else if (one && held != null) list.SelectedItem = held; held = null; one = false; }
        void Frame(Point p)
        {
            var v = FilesWindow.Find<ScrollViewer>(list); if (p.Y < 0) v?.ScrollToVerticalOffset(v.VerticalOffset - 14); else if (p.Y > list.ActualHeight) v?.ScrollToVerticalOffset(v.VerticalOffset + 14); double off = Offset, x0 = Math.Min(down.X, p.X), x1 = Math.Max(down.X, p.X), y0 = Math.Min(frameTop, p.Y + off), y1 = Math.Max(frameTop, p.Y + off);
            band.Margin = new Thickness(Math.Max(0, x0), y0 - off, 0, 0); band.Width = Math.Max(1, Math.Min(list.ActualWidth, x1) - Math.Max(0, x0)); band.Height = Math.Max(1, y1 - y0); band.Visibility = Visibility.Visible; var hit = new HashSet<object>(had); int n = list.Items.Count;
            if (View == Shape.Pictures) { var t = FilesWindow.Find<TilePanel>(list); if (t == null) return; double side = Math.Max(0, (t.ActualWidth - t.Across * TilePanel.Wide) / 2) + 6; int c0 = (int)Math.Floor((x0 - side) / TilePanel.Wide), c1 = (int)Math.Floor((x1 - side) / TilePanel.Wide); for (int row = Math.Max(0, (int)(y0 / TilePanel.Tall)); row <= (int)(y1 / TilePanel.Tall); row++) for (int c = Math.Max(0, c0); c <= Math.Min(t.Across - 1, c1); c++) if (row * t.Across + c < n) hit.Add(list.Items[row * t.Across + c]); }
            else for (int i = Math.Max(0, (int)(y0 / 34)); i <= Math.Min(n - 1, (int)(y1 / 34)); i++) hit.Add(list.Items[i]);
            foreach (var x in list.SelectedItems.Cast<object>().Where(x => !hit.Contains(x)).ToList()) list.SelectedItems.Remove(x); foreach (var x in hit) if (!list.SelectedItems.Contains(x)) list.SelectedItems.Add(x);
        }
        void Aim(FileItem x) { if (target == x) return; if (target != null) target.IsTarget = false; target = x; if (x != null) x.IsTarget = true; }
        // A row reaches across the whole window, so in a full list the pointer is always on some folder. Only its picture and its name stand for that folder; the
        // empty rest of the row belongs to the folder one is in, for the menu, for pasting and for dropping.
        internal bool OnName(object source, Func<IInputElement, Point> at)
        {
            if (View != Shape.List || ItemsControl.ContainerFromElement(list, source as DependencyObject) is not ListBoxItem row) return true; var name = FilesWindow.Find<TextBlock>(row); return name == null || at(row).X <= name.TranslatePoint(new Point(name.DesiredSize.Width, 0), row).X;
        }
        // What the menu is about: the row, or with nothing chosen the folder itself. A row that was chosen before stays chosen wherever it is clicked.
        internal void Choose(object source, Func<IInputElement, Point> at)
        {
            var x = At(source); if (x != null && list.SelectedItems.Contains(x)) return; if (x == null || !OnName(source, at)) list.UnselectAll(); else list.SelectedItem = x;
        }
        void Over(DragEventArgs e)
        {
            var x = At(e.OriginalSource); if (x is { IsFolder: false } || !CanChange) x = null;
            if (x != null && !OnName(e.OriginalSource, e.GetPosition)) { host.Hint(e, Place); if (e.Effects != DragDropEffects.None) { Aim(null); return; } } // what is in this folder already can't be moved here, so then the row does mean its folder
            host.Hint(e, CanChange ? x?.Path ?? Place : null); Aim(e.Effects == DragDropEffects.None ? null : x);
        }

        // ---- doing things

        void Menu() => host.Open(MakeMenu());
        internal ContextMenu MakeMenu()
        {
            var chosen = Selected; var m = new ContextMenu(); void Add(string text, string glyph, Action run, bool can = true) { var i = MenuHost.Item(text, run, glyph); i.IsEnabled = can; m.Items.Add(i); } void Line() => m.Items.Add(new Separator()); var first = chosen.FirstOrDefault(); bool single = chosen.Count == 1; Native.GetCursorPos(out var at);
            void More() => ShellMenu.Show(host.Window.Handle, Place, chosen.Where(c => Names.Same(c.Folder, first?.Folder)).Select(c => c.Path).ToList(), at.X, at.Y, () => Dispatcher.BeginInvoke(new Action(() => Refresh())));
            if (InBin) { if (chosen.Count > 0) { Add("Put back", "\uE7A7", Restore); Add("Delete for good", "\uE74D", () => Delete(true)); Line(); } Add("Empty the Recycle Bin", "\uE74D", EmptyBin, entries.Length > 0); }
            else if (InArchive) { if (single) { Add("Open", "\uE8E5", () => Open(first)); Add("Look", "\uE7B3", () => host.Look(this), !first.IsFolder); } if (chosen.Count > 0) { Add("Copy", "\uE8C8", () => Copy(false)); Add("Take out", "\uE8B7", () => TakeOut(chosen)); Line(); } Add("Take everything out", "\uE8B7", () => TakeOut(null)); }
            else if (first == null)
            {
                Add("New folder", "\uE8F4", NewFolder); Add("New text file", "\uE8A5", NewFile); Add("Paste", "\uE77F", Paste, CanPaste); Line();
                Add("Undo" + (Undo.Next is string u ? " " + u.ToLowerInvariant() : ""), "\uE7A7", host.TakeBack, Undo.Next != null); Add("What takes the space here", "\uE9D9", () => Shapes(Shape.Space)); Add(host.Memory.Hidden ? "Don't show hidden files" : "Show hidden files", "\uE7B3", host.FlipHidden); Add("Open a terminal here", "\uE756", () => ShellHelp.Terminal(Place)); Add("Copy the path", "\uE8C8", () => SetText(Place)); Line(); Add("Properties", "\uE946", () => ShellHelp.Properties(host.Window.Handle, Place)); Add("More from Windows", "\uE712", More);
            }
            else
            {
                if (single) { Add("Open", first.IsFolder ? "\uE838" : "\uE8E5", () => Open(first)); if (first.IsFolder) Add("Open in a new tab", "\uE8A7", () => host.NewTab(first.Path, true)); else { Add("Open with…", "\uE7AC", () => ShellHelp.OpenWith(first.Path)); Add("Look (Space)", "\uE7B3", () => host.Look(this)); } if (Query != null) Add("Show in its folder", "\uE838", () => Go(first.Folder, first.Path)); Line(); }
                Add("Cut", "\uE8C6", () => Copy(true)); Add("Copy", "\uE8C8", () => Copy(false)); bool paste = CanPaste; if (paste && CanChange) Add("Paste here", "\uE77F", Paste); if (paste && single && first.IsFolder) Add($"Paste into \u201C{(first.Name.Length > 26 ? first.Name[..25] + "\u2026" : first.Name)}\u201D", "\uE77F", () => host.Paste(first.Path)); if (host.Other(this) is FolderView o && o.CanChange) { Add("Copy to the other side", "\uE8C8", () => host.Take(Paths, o.Place, false)); Add("Move to the other side", "\uE8AB", () => host.Take(Paths, o.Place, true)); }
                Add(single ? "Rename" : $"Rename {chosen.Count} together…", "\uE8AC", Rename); Add("Delete", "\uE74D", () => Delete(false)); Line();
                if (single && Archives.Is(first.Name)) Add("Take everything out", "\uE8B7", () => host.Unpack(first.Path, "", null, Path.GetDirectoryName(first.Path))); else Add("Pack into a ZIP file", "\uE8B7", Pack); if (chosen.Any(c => c.IsFolder)) Add("How large?", "\uE9D9", () => Weigh(chosen)); if (single && first.IsFolder) Add(host.IsPinned(first.Path) ? "Take off the sidebar" : "Pin to the sidebar", "\uE718", () => host.Pin(first.Path));
                Add("Share", "\uE72D", Share); Add("Copy the path", "\uE8C8", () => SetText(string.Join("\r\n", chosen.Select(c => c.Path)))); if (single) Add("Properties", "\uE946", () => ShellHelp.Properties(host.Window.Handle, first.Path)); Add("More from Windows", "\uE712", More);
            }
            return m;
        }
        static void SetText(string s) { try { Clipboard.SetText(s); } catch (System.Runtime.InteropServices.COMException ex) { Log.Error("clipboard", ex); } }
        void Share() => ShellHelp.Share(host.Window.Handle, Paths);

        public async void Copy(bool cut)
        {
            var chosen = Selected; if (chosen.Count == 0 || InBin || (cut && InArchive)) return; var paths = chosen.Select(c => c.Path).ToList();
            if (InArchive) { Archives.Split(Place, out var file, out var inside); var to = Path.Combine(Path.GetTempPath(), "PillDock", Guid.NewGuid().ToString("N")[..10]); paths = await host.Extract(file, inside, chosen.Select(c => c.Name).ToList(), to); if (paths == null) return; }
            var files = new StringCollection(); files.AddRange(paths.ToArray()); var data = new DataObject(); data.SetFileDropList(files); data.SetData("Preferred DropEffect", new MemoryStream(BitConverter.GetBytes(cut ? 2 : 5)));
            try { Clipboard.SetDataObject(data, true); } catch (System.Runtime.InteropServices.COMException ex) { Log.Error("clipboard", ex); return; } foreach (var e in entries) e.Cut = false; if (cut) foreach (var c in chosen) c.Cut = true;
        }
        static bool CanPaste { get { if (FilesWindow.Sample != null) return true; try { return Clipboard.ContainsFileDropList() || Clipboard.ContainsImage() || Clipboard.ContainsText(); } catch (System.Runtime.InteropServices.COMException) { return false; } } }
        public void Paste() { if (CanChange) host.Paste(Place); }
        public void Delete(bool forGood) { var chosen = Selected; if (chosen.Count == 0 || InArchive) return; int at = list.Items.IndexOf(chosen[0]); var next = list.Items.Cast<FileItem>().Skip(at).Concat(list.Items.Cast<FileItem>().Take(at).Reverse()).FirstOrDefault(x => !chosen.Contains(x)); if (InBin) host.Destroy(chosen.Select(c => c.Thrown).ToList()); else host.Delete(chosen.Select(c => c.Path).ToList(), forGood, this, next?.Path); }
        void Restore() => host.Restore(Selected.Select(c => c.Thrown).ToList());
        void EmptyBin() => host.EmptyBin(entries.Length);
        void Pack() => host.Pack(Paths, Place);
        void TakeOut(List<FileItem> some) { Archives.Split(Place, out var file, out var inside); host.Unpack(file, inside, some?.Select(c => c.Name).ToList(), Path.GetDirectoryName(file)); }
        public async void NewFolder() { if (!CanChange || Query != null) return; try { string at = Place; var p = await Task.Run(() => { var n = Names.Free(Path.Combine(at, "New folder")); Directory.CreateDirectory(n); return n; }); Undo.Add("New folder", () => Engine.Recycle(host.Window.Handle, new[] { p })); Named(p); } catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { host.Explain("No folder could be made here", FastCopy.Reason(ex)); } }
        public async void NewFile() { if (!CanChange || Query != null) return; try { string at = Place; var p = await Task.Run(() => { var n = Names.Free(Path.Combine(at, "New text.txt")); File.WriteAllBytes(n, Array.Empty<byte>()); return n; }); Undo.Add("New file", () => Engine.Recycle(host.Window.Handle, new[] { p })); Named(p); } catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { host.Explain("No file could be made here", FastCopy.Reason(ex)); } }
        void Named(string path) { void Then() { Arrived -= Then; if (Selected is { Count: 1 } l && Names.Same(l[0].Path, path)) Rename(); } Arrived += Then; Read(Place, path); }

        // ---- a new name, typed right where the old one stands

        TextBox Box => renaming != null && list.ItemContainerGenerator.ContainerFromItem(renaming) is DependencyObject c ? FilesWindow.Find<TextBox>(c) : null; public bool Renaming => renaming != null;
        public void Rename()
        {
            var chosen = Selected; if (!CanChange || chosen.Count == 0) return; if (chosen.Count > 1) { host.RenameMany(chosen, this); return; }
            EndRename(true); renaming = chosen[0]; renaming.Renaming = true; list.ScrollIntoView(renaming); list.UpdateLayout(); var b = Box; if (b == null) { renaming.Renaming = false; renaming = null; return; } b.Focus(); int end = renaming.IsFolder ? -1 : renaming.Name.LastIndexOf('.'); b.Select(0, end > 0 ? end : renaming.Name.Length); b.PreviewKeyDown += InBox; b.LostKeyboardFocus += (s, e) => EndRename(true);
        }
        void InBox(object s, KeyEventArgs e)
        {
            if (e.Key == Key.Enter) { e.Handled = true; EndRename(true); } else if (e.Key == Key.Escape) { e.Handled = true; EndRename(false); }
            else if (e.Key == Key.Tab) { e.Handled = true; int at = list.Items.IndexOf(renaming) + (Keyboard.Modifiers == ModifierKeys.Shift ? -1 : 1); var next = at >= 0 && at < list.Items.Count ? ((FileItem)list.Items[at]).Path : null; EndRename(true, next); } // straight on to the next one
        }
        async void EndRename(bool keep, string next = null)
        {
            var x = renaming; if (x == null) return; var name = Box?.Text.Trim(); renaming = null; x.Renaming = false; if (list.IsKeyboardFocusWithin || next == null) FocusItem(x);
            string path = x.Path; bool same = !keep || name == null || name == x.Name; if (!same) { if (Names.Wrong(name) is string w) { host.Explain("That name won't do", w); return; } path = await host.Rename(x.Path, name); if (path == null) return; }
            if (next != null) { if (same) { Pick(next); Rename(); } else Named(next); } else if (!same) Read(Place, path);
        }

        public bool Press(Key key, ModifierKeys with)
        {
            bool none = with == ModifierKeys.None, ctrl = with == ModifierKeys.Control, shift = with == ModifierKeys.Shift, both = with == (ModifierKeys.Control | ModifierKeys.Shift); if (renaming != null) return false; var chosen = list.SelectedItem as FileItem;
            if (none && key == Key.Enter && chosen != null) { foreach (var x in Selected.Take(15).ToList()) Open(x); } else if (none && key == Key.F2) Rename(); else if (key == Key.Delete && (none || shift)) Delete(shift); else if (ctrl && key == Key.C) Copy(false); else if (ctrl && key == Key.X) Copy(true); else if (ctrl && key == Key.V) Paste(); else if (ctrl && key == Key.A) list.SelectAll(); else if (both && key == Key.N) NewFolder(); else if (none && key == Key.Space) { if (chosen != null) host.Look(this); }
            else if (key == Key.Apps || (shift && key == Key.F10)) Menu(); else if (none && key == Key.Escape) { if (Query != null) EndSearch(); else if (filter.Length > 0) { Narrow(""); Went?.Invoke(); } else list.UnselectAll(); }
            else if (View == Shape.Pictures && (none || shift) && key is Key.Left or Key.Right or Key.Up or Key.Down && list.Items.Count > 0) { int across = FilesWindow.Find<TilePanel>(list)?.Across ?? 1, at = Keyboard.FocusedElement is ListBoxItem f ? list.ItemContainerGenerator.IndexFromContainer(f) : list.SelectedIndex, to = Math.Clamp(at + (key == Key.Left ? -1 : key == Key.Right ? 1 : key == Key.Up ? -across : across), 0, list.Items.Count - 1); if (shift) list.SelectedItems.Add(list.Items[to]); else list.SelectedIndex = to; list.ScrollIntoView(list.Items[to]); FocusItem((FileItem)list.Items[to]); }
            else return false; return true;
        }
        // For the look at a file, which stays open while one goes through the folder.
        public FileItem Step(int by) { if (list.Items.Count == 0) return null; int at = Math.Clamp(list.SelectedIndex + by, 0, list.Items.Count - 1); list.SelectedIndex = at; list.ScrollIntoView(list.Items[at]); return (FileItem)list.Items[at]; }
    }
}
