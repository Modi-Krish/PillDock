using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using PillDock.Glass;
using PillDock.Overlays;
using Windows.Media.Core;
using Windows.Media.Playback;
using MediaPlayer = Windows.Media.Playback.MediaPlayer;
using SpriteVisual = Windows.UI.Composition.SpriteVisual;

namespace PillDock.Files
{
    // A quick look at a file: it grows out of its place in the list, shows what is inside, and goes back with Space. The arrow keys go on through the
    // folder meanwhile. Nothing is started and nothing is changed; a program or script is only shown as what it is.
    sealed class Peek
    {
        static readonly HashSet<string> pictures = Set(".jpg .jpeg .jpe .jfif .png .gif .bmp .webp .heic .heif .tif .tiff .ico .avif .jxl .cr2 .cr3 .nef .arw .dng .orf .rw2 .raf"), films = Set(".mp4 .m4v .mov .mkv .webm .avi .wmv .3gp .mpg .mpeg .ts .m2ts"), sounds = Set(".mp3 .m4a .aac .flac .wav .ogg .oga .opus .wma .aiff .aif"),
            code = Set(".cs .js .ts .jsx .tsx .json .xml .xaml .html .htm .css .scss .py .rs .c .h .cpp .hpp .java .kt .go .rb .php .sh .ps1 .bat .cmd .sql .yml .yaml .toml .ini .cfg .conf .log .csv .tsv .svg .reg .gradle .swift .lua .vue .diff .patch .gitignore .csproj .sln");
        static HashSet<string> Set(string s) => s.Split(' ').ToHashSet(StringComparer.OrdinalIgnoreCase);

        readonly FilesWindow host; readonly FolderView view; readonly GlassWindow window; readonly Border root; readonly Grid stage = new Grid(); readonly TextBlock title, about; CancellationTokenSource loading; MediaPlayer player; SpriteVisual film; DispatcherTimer clock; readonly List<IDisposable> held = new List<IDisposable>(); bool ever; const double Head = 50;
        public bool Open { get; private set; } = true; public string Kind { get; private set; } public FileItem Item { get; private set; } public GlassWindow Window => window; public MediaPlayer Player => player; public FrameworkElement Inside => stage.Children.Count > 0 ? (FrameworkElement)stage.Children[0] : null; public event Action Loaded;

        public Peek(FilesWindow host, FolderView view)
        {
            this.host = host; this.view = view; root = new Border { Background = new SolidColorBrush(Color.FromArgb(1, 128, 128, 128)), CornerRadius = new CornerRadius(22), UseLayoutRounding = true }; FilesWindow.Dress(root, host.Dark);
            title = Parts.Text("", 13.5, true); about = Parts.Text("", 12, false, "Quiet"); about.Margin = new Thickness(10, 1, 0, 0); var words = new DockPanel { Margin = new Thickness(18, 0, 10, 0) }; DockPanel.SetDock(about, Dock.Right); about.Margin = new Thickness(12, 1, 8, 0); words.Children.Add(about); words.Children.Add(title);
            var close = Parts.Button("Round", "\uE711", "Close", Close); close.FontSize = 11; var start = Parts.Button("Text", "Open", "Open", () => { var x = Item; Close(); view.Open(x); }); start.VerticalAlignment = VerticalAlignment.Center; start.Focusable = close.Focusable = false; var top = GlassWindow.Drags(new DockPanel { Height = Head, Background = new SolidColorBrush(Color.FromArgb(1, 128, 128, 128)) }); close.Margin = new Thickness(6, 0, 10, 0); DockPanel.SetDock(close, Dock.Right); DockPanel.SetDock(start, Dock.Right); top.Children.Add(close); top.Children.Add(start); top.Children.Add(words);
            var page = new DockPanel(); DockPanel.SetDock(top, Dock.Top); page.Children.Add(top); stage.Margin = new Thickness(10, 0, 10, 10); page.Children.Add(stage); root.Child = page; root.Focusable = true; root.FocusVisualStyle = null; root.PreviewKeyDown += Keys; root.SizeChanged += (s, e) => FitFilm();
            window = new GlassWindow("Look", root, host.Look0, host.Window.Handle) { Smallest = new Size(300, 200) }; window.Closed += Gone;
        }

        void Keys(object s, KeyEventArgs e)
        {
            e.Handled = true; if (e.Key is Key.Space or Key.Escape) Close(); else if (e.Key is Key.Down or Key.Right) view.Step(1); else if (e.Key is Key.Up or Key.Left) view.Step(-1); else if (e.Key == Key.Enter) { var x = Item; Close(); view.Open(x); } else e.Handled = false;
        }
        public void Follow(FolderView v) { if (Open && v == view && v.List.SelectedItem is FileItem x && x != Item) Show(x); }

        public async void Show(FileItem x)
        {
            Item = x; loading?.Cancel(); var mine = loading = new CancellationTokenSource(); Clean(); title.Text = x.Name; about.Text = string.Join("   ", new[] { x.IsFolder ? null : Say.Size(x.Length), x.ChangedUtc.Year > 1700 ? x.Changed : null }.Where(t => !string.IsNullOrEmpty(t))); stage.Children.Clear(); var from = ever ? null : view.Where(x);
            FrameworkElement what = null; Size size = new Size(460, 250); Kind = "card";
            try
            {
                string path = x.Path, end = Path.GetExtension(x.Name); if (x.Packed && !x.IsFolder) path = await Task.Run(() => Archives.One(x.Path, mine.Token)); if (path == null) throw new IOException("It couldn't be taken out of the archive.");
                if (!x.IsFolder)
                {
                    if (pictures.Contains(end)) (what, size) = await Picture(path, mine.Token); else if (films.Contains(end) || sounds.Contains(end)) (what, size) = await Film(path, films.Contains(end), mine.Token); else if (end.Equals(".pdf", StringComparison.OrdinalIgnoreCase)) (what, size) = await Pdf(path, mine.Token);
                    else if (Archives.Is(x.Name) && !x.Packed) (what, size) = await Inner(path, mine.Token); else (what, size) = await Text(path, end, mine.Token);
                    if (what == null && await Task.Run(() => Icons.Look(path, 900)) is BitmapSource look && Math.Max(look.PixelWidth, look.PixelHeight) > 256) { Kind = "picture"; what = Photo(look); size = Room(look.PixelWidth, look.PixelHeight, 0); } // a document whose program can show its first page
                }
            }
            catch (OperationCanceledException) { return; }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is Refused || ex is System.Runtime.InteropServices.COMException || ex is NotSupportedException || ex is ArgumentException) { Log.Error("look at " + Path.GetExtension(x.Name), ex); Kind = "card"; what = null; }
            if (loading != mine || !Open) return; what ??= Card(x); if (Kind == "card") size = new Size(460, 250); stage.Children.Add(what); Place(size);
            if (!ever) { ever = true; window.Show(true, from); GlassEngine.PrepareToDraw(); } root.Focus(); what.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(140))); _ = root.Dispatcher.BeginInvoke(DispatcherPriority.ContextIdle, new Action(() => Loaded?.Invoke()));
        }

        // The largest size that leaves some of the screen free, in the shape of what is shown.
        Display Screen { get { var a = host.Window.Area; return Display.All().OrderByDescending(d => Math.Max(0, Math.Min(a.Right, d.Bounds.Right) - Math.Max(a.Left, d.Bounds.Left)) * (long)Math.Max(0, Math.Min(a.Bottom, d.Bounds.Bottom) - Math.Max(a.Top, d.Bounds.Top))).First(); } }
        Size Room(double w, double h, double below) { var d = Screen; double most = d.Bounds.Width / d.Scale * .8, tall = d.Bounds.Height / d.Scale * .82 - Head - 10 - below, k = Math.Min(1 / d.Scale, Math.Min(most / Math.Max(1, w), tall / Math.Max(1, h))); return new Size(Math.Max(320, w * k + 20), Math.Max(200, h * k + Head + 10 + below)); }
        void Place(Size size) { var d = Screen; double k = d.Scale; var a = ever ? window.Area : host.Window.Area; int w = (int)(size.Width * k), h = (int)(size.Height * k), cx = (a.Left + a.Right) / 2, cy = (a.Top + a.Bottom) / 2; window.Place(Math.Clamp(cx - w / 2, d.Bounds.Left + 8, Math.Max(d.Bounds.Left + 8, d.Bounds.Right - w - 8)), Math.Clamp(cy - h / 2, d.Bounds.Top + 8, Math.Max(d.Bounds.Top + 8, d.Bounds.Bottom - h - 8)), w, h); }

        static FrameworkElement Photo(ImageSource i) { var pic = new Image { Source = i, Stretch = Stretch.Uniform }; RenderOptions.SetBitmapScalingMode(pic, BitmapScalingMode.HighQuality); pic.SizeChanged += (s, e) => pic.Clip = new RectangleGeometry(new Rect(pic.RenderSize), 13, 13); return pic; }
        async Task<(FrameworkElement, Size)> Picture(string path, CancellationToken stop)
        {
            var d = Screen; int most = (int)(Math.Max(d.Bounds.Width, d.Bounds.Height) * .8); var i = await Task.Run(() => { var p = Icons.Look(path, most); if (p != null && Math.Max(p.PixelWidth, p.PixelHeight) > 300) return p; stop.ThrowIfCancellationRequested(); try { using var f = File.OpenRead(path); var b = new BitmapImage(); b.BeginInit(); b.CacheOption = BitmapCacheOption.OnLoad; b.StreamSource = f; b.EndInit(); b.Freeze(); return b; } catch (Exception ex) when (ex is NotSupportedException || ex is FileFormatException || ex is System.Runtime.InteropServices.COMException) { return p; } });
            if (i == null) return (null, default); Kind = "picture"; return (Photo(i), Room(i.PixelWidth, i.PixelHeight, 0));
        }

        async Task<(FrameworkElement, Size)> Film(string path, bool moving, CancellationToken stop)
        {
            var file = await Windows.Storage.StorageFile.GetFileFromPathAsync(path); var p = new MediaPlayer { AutoPlay = true }; p.CommandManager.IsEnabled = false; var ready = new TaskCompletionSource<bool>(); p.MediaOpened += (s, e) => ready.TrySetResult(true); p.MediaFailed += (s, e) => ready.TrySetResult(false); var source = MediaSource.CreateFromStorageFile(file); if (Quiet) p.IsMuted = true; p.Source = source;
            if (await Task.WhenAny(ready.Task, Task.Delay(8000, stop)) != ready.Task || !ready.Task.Result) { p.Dispose(); source.Dispose(); stop.ThrowIfCancellationRequested(); return (null, default); }
            if (stop.IsCancellationRequested) { p.Dispose(); source.Dispose(); stop.ThrowIfCancellationRequested(); } player = p; held.Add(source); double w = p.PlaybackSession.NaturalVideoWidth, h = p.PlaybackSession.NaturalVideoHeight; Kind = moving && w > 0 ? "film" : "sound"; var page = new DockPanel(); var foot = new DockPanel { Height = 48, Margin = new Thickness(4, 4, 8, 0) };
            var play = Parts.Button("Round", "\uE769", "Pause", () => { if (p.PlaybackSession.PlaybackState == MediaPlaybackState.Playing) p.Pause(); else p.Play(); }); play.Focusable = false; var where = new PanelSlider("Position") { Maximum = 1000, Focusable = false, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 10, 0) }; var time = Parts.Text("", 12, false, "Quiet"); DockPanel.SetDock(play, Dock.Left); DockPanel.SetDock(time, Dock.Right); foot.Children.Add(play); foot.Children.Add(time); foot.Children.Add(where); DockPanel.SetDock(foot, Dock.Bottom); page.Children.Add(foot);
            var all = p.PlaybackSession.NaturalDuration; string T(TimeSpan t) => t.TotalHours >= 1 ? t.ToString(@"h\:mm\:ss") : t.ToString(@"m\:ss"); where.Moved += v => { p.PlaybackSession.Position = all * (v / 1000.0); }; void Tick() { if (player != p) return; var s = p.PlaybackSession; bool on = s.PlaybackState == MediaPlaybackState.Playing; play.Content = on ? "\uE769" : "\uE768"; time.Text = $"{T(s.Position)} / {T(all)}"; if (all.TotalSeconds > 0) where.Report((int)(s.Position / all * 1000)); } clock = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) }; clock.Tick += (s, e) => Tick(); clock.Start(); Tick();
            if (Kind == "film")
            {
                // The picture goes straight from the player into the glass window, below these controls.
                var c = GlassEngine.Compositor; p.SetSurfaceSize(new Windows.Foundation.Size(w, h)); var brush = c.CreateSurfaceBrush(p.GetSurface(c).CompositionSurface); brush.Stretch = Windows.UI.Composition.CompositionStretch.Uniform; film = c.CreateSpriteVisual(); film.Brush = brush; var shape = c.CreateRoundedRectangleGeometry(); film.Clip = c.CreateGeometricClip(shape); window.Stage.Children.InsertAtTop(film); page.Children.Add(new Border { Background = Brushes.Transparent }); FitFilm(); return (page, Room(w, h, 52));
            }
            var tags = await file.Properties.GetMusicPropertiesAsync(); var cover = await Task.Run(() => Icons.Look(path, 400)); var middle = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center }; if (cover != null) { var pic = Photo(cover); pic.Width = pic.Height = 190; middle.Children.Add(pic); } else middle.Children.Add(Parts.Symbol("\uE8D6", 60, "Quiet"));
            var name = Parts.Text(string.IsNullOrWhiteSpace(tags.Title) ? Path.GetFileNameWithoutExtension(path) : tags.Title, 16, true); name.HorizontalAlignment = HorizontalAlignment.Center; name.Margin = new Thickness(0, 14, 0, 2); middle.Children.Add(name); var by = Parts.Text(string.Join("  ·  ", new[] { tags.Artist, tags.Album }.Where(t => !string.IsNullOrWhiteSpace(t))), 13, false, "Quiet"); by.HorizontalAlignment = HorizontalAlignment.Center; middle.Children.Add(by); page.Children.Add(middle); return (page, new Size(460, cover != null ? 400 : 270));
        }
        void FitFilm() { if (film == null) return; float k = (float)window.Scale, w = Math.Max(1, ((float)root.ActualWidth - 20) * k), h = Math.Max(1, ((float)root.ActualHeight - (float)Head - 62) * k); film.Offset = new Vector3(10 * k, (float)Head * k, 0); film.Size = new Vector2(w, h); if (film.Clip is Windows.UI.Composition.CompositionGeometricClip { Geometry: Windows.UI.Composition.CompositionRoundedRectangleGeometry g }) { g.Size = film.Size; g.CornerRadius = new Vector2(13 * k); } }
        public static bool Quiet; // the test makes no sound

        async Task<(FrameworkElement, Size)> Pdf(string path, CancellationToken stop)
        {
            var file = await Windows.Storage.StorageFile.GetFileFromPathAsync(path); var pdf = await Windows.Data.Pdf.PdfDocument.LoadFromFileAsync(file); stop.ThrowIfCancellationRequested(); if (pdf.PageCount == 0) return (null, default); Kind = "pdf"; double wide = 760; var pages = new StackPanel(); var frames = new List<(Border box, uint n)>();
            for (uint i = 0; i < Math.Min(pdf.PageCount, 500); i++) { using var p = pdf.GetPage(i); var box = new Border { Width = wide, Height = wide * p.Size.Height / Math.Max(1, p.Size.Width), Background = Brushes.White, CornerRadius = new CornerRadius(8), Margin = new Thickness(0, 0, 0, 10) }; pages.Children.Add(box); frames.Add((box, i)); }
            about.Text = Say.Count((int)pdf.PageCount, "page", "pages") + "   " + about.Text; var v = new ScrollViewer { Content = pages, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false }; Glide.Attach(v); var drawing = new HashSet<uint>();
            // Only the pages in sight are drawn, and they are let go again further on.
            async void Draw()
            {
                double top = v.VerticalOffset - 900, bottom = v.VerticalOffset + v.ViewportHeight + 900, y = 0;
                foreach (var (box, n) in frames)
                {
                    bool near = y + box.Height > top && y < bottom; y += box.Height + 10; if (!near) { box.Child = null; continue; } if (box.Child != null || !drawing.Add(n)) continue;
                    try { using var p = pdf.GetPage(n); using var s = new Windows.Storage.Streams.InMemoryRandomAccessStream(); await p.RenderToStreamAsync(s, new Windows.Data.Pdf.PdfPageRenderOptions { DestinationWidth = (uint)(wide * window.Scale * 1.25) }); if (stop.IsCancellationRequested) return; var b = new BitmapImage(); b.BeginInit(); b.CacheOption = BitmapCacheOption.OnLoad; b.StreamSource = s.AsStream(); b.EndInit(); b.Freeze(); var pic = new Image { Source = b }; RenderOptions.SetBitmapScalingMode(pic, BitmapScalingMode.HighQuality); box.Child = pic; }
                    catch (Exception ex) { Log.Error("pdf page", ex); } finally { drawing.Remove(n); }
                }
            }
            v.ScrollChanged += (s, e) => Draw(); v.Loaded += (s, e) => Draw(); var d = Screen; return (v, new Size(wide + 42, Math.Min(d.Bounds.Height / d.Scale * .86, 980)));
        }

        async Task<(FrameworkElement, Size)> Text(string path, string end, CancellationToken stop)
        {
            const int Most = 1 << 20; bool cut = false; var text = await Task.Run(() =>
            {
                using var f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete); cut = f.Length > Most; var b = new byte[Math.Min(f.Length, Most)]; int n = 0, r; while (n < b.Length && (r = f.Read(b, n, b.Length - n)) > 0) n += r; if (n == 0) return end.Length == 0 || code.Contains(end) || end.Equals(".txt", StringComparison.OrdinalIgnoreCase) || end.Equals(".md", StringComparison.OrdinalIgnoreCase) ? "" : null;
                if (n >= 2 && ((b[0] == 0xFF && b[1] == 0xFE) || (b[0] == 0xFE && b[1] == 0xFF))) return (b[0] == 0xFF ? Encoding.Unicode : Encoding.BigEndianUnicode).GetString(b, 2, (n - 2) & ~1);
                if (Array.IndexOf(b, (byte)0, 0, Math.Min(n, 8192)) >= 0) return null; int from = n >= 3 && b[0] == 0xEF && b[1] == 0xBB && b[2] == 0xBF ? 3 : 0; if (cut) while (n > 0 && (b[n - 1] & 0xC0) == 0x80) n--; if (cut && n > 0 && b[n - 1] >= 0xC0) n--; try { return new UTF8Encoding(false, true).GetString(b, from, n - from); } catch (DecoderFallbackException) { return Encoding.Latin1.GetString(b, 0, n); }
            }, stop);
            if (text == null) return (null, default); Kind = "text"; var box = new TextBox { Text = text + (cut ? "\n\n(only the beginning is shown)" : ""), IsReadOnly = true, Background = Brushes.Transparent, BorderThickness = new Thickness(0), TextWrapping = TextWrapping.Wrap, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Padding = new Thickness(14, 10, 8, 10), FontSize = 13, IsUndoEnabled = false, IsReadOnlyCaretVisible = false }; if (code.Contains(end)) { box.FontFamily = new FontFamily("Cascadia Mono, Consolas"); box.FontSize = 12.5; } box.SetResourceReference(Control.ForegroundProperty, "Ink"); box.SetResourceReference(TextBox.SelectionBrushProperty, "Accent");
            var d = Screen; return (new Border { Child = box, CornerRadius = new CornerRadius(14) }.Colour(Border.BackgroundProperty, "Plate"), new Size(780, Math.Min(d.Bounds.Height / d.Scale * .82, Math.Max(260, text.Take(4000).Count(c => c == '\n') * 18 + 190))));
        }

        async Task<(FrameworkElement, Size)> Inner(string path, CancellationToken stop)
        {
            var all = await Task.Run(() => Listing.Sort(Archives.Read(path, "", stop), Column.Name, false, stop), stop); Kind = "archive"; about.Text = Say.Count(all.Length, "thing", "things") + " inside   " + about.Text; var list = new ListBox { ItemsSource = all, Focusable = false }; list.SetResourceReference(FrameworkElement.StyleProperty, "EntryList"); list.Loaded += (s, e) => { if (FilesWindow.Find<ScrollViewer>(list) is ScrollViewer v) Glide.Attach(v); }; return (new Border { Child = list, CornerRadius = new CornerRadius(14), Padding = new Thickness(0, 6, 0, 6) }.Colour(Border.BackgroundProperty, "Plate"), new Size(720, Math.Clamp(all.Length * 34 + 90, 240, 560)));
        }

        FrameworkElement Card(FileItem x)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(22, 0, 16, 10) }; var pic = new Image { Width = 84, Height = 84, Source = x.Icon }; if (!x.Packed) Icons.Load(x.Path, 168, () => true, (i, _) => { if (i != null) pic.Source = i; }); row.Children.Add(pic); var words = new StackPanel { Margin = new Thickness(20, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, MaxWidth = 290 }; var name = Parts.Text(x.Name, 16, true); name.TextWrapping = TextWrapping.Wrap; name.MaxHeight = 66; words.Children.Add(name); var kind = Parts.Text(x.Kind ?? "", 13, false, "Quiet"); kind.Margin = new Thickness(0, 4, 0, 0); words.Children.Add(kind); var size = Parts.Text(x.IsFolder ? "Counting…" : Say.Size(x.Length), 13, false, "Quiet"); words.Children.Add(size); row.Children.Add(words);
            if (x.IsFolder && !x.Packed) { var stop = loading.Token; _ = Task.Run(() => { try { long n = Finder.Weigh(x.Path, stop, now => root.Dispatcher.BeginInvoke(new Action(() => size.Text = Say.Size(now) + " so far"))); root.Dispatcher.BeginInvoke(new Action(() => size.Text = Say.Size(n))); } catch (OperationCanceledException) { } }); } else if (x.IsFolder) size.Text = ""; return row;
        }

        // Lets go of the file, so that it can be moved or deleted right afterwards.
        void Clean() { clock?.Stop(); clock = null; if (film != null) { window.Stage.Children.Remove(film); film.Dispose(); film = null; } if (player != null) { player.Pause(); player.Source = null; player.Dispose(); player = null; } foreach (var h in held) h.Dispose(); held.Clear(); }
        public void Close() { if (!Open) return; Open = false; loading?.Cancel(); Clean(); if (window != null) window.Close(); }
        void Gone() { Open = false; loading?.Cancel(); Clean(); host.List.Focus(); if (Item != null && host.View == view) view.FocusItem(Item); }
    }
}
