using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Windows.Media;

namespace PillDock.Overlays
{
    // Seek line, times, the five buttons and the volume. Used by the card and by the full-screen view, in different sizes.
    sealed class MediaControls : StackPanel
    {
        readonly SystemInfo info; readonly WaveSeek seek; readonly TextBlock at, end; readonly Button repeat, previous, play, next, shuffle; readonly DockPanel times; readonly DispatcherTimer frame = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(33) }; readonly Stopwatch clock = Stopwatch.StartNew(); Track track; double last;
        public event Action<double> Stepped; public Func<bool> Moving = () => false; // something else that needs the same beat
        public Button Play => play; public Button Next => next; public WaveSeek Seek => seek; public Button ShuffleButton => shuffle; public Button RepeatButton => repeat; public PanelSlider Loudness => volume; public Button Mute => mute;
        readonly PanelSlider volume = new PanelSlider("Volume"); readonly Button mute; readonly TextBlock percent;

        public MediaControls(SystemInfo info, double k)
        {
            this.info = info; seek = new WaveSeek(k); seek.Sought += p => { if (track != null) { info.Media.Seek(track, track.Length * p); Beat(); } }; seek.Five = () => track?.Length > TimeSpan.Zero ? 5 / track.Length.TotalSeconds : 0; Children.Add(seek);
            times = new DockPanel { Margin = new Thickness(2 * k, -3 * k, 2 * k, 0) }; end = Parts.Text("", 11.5 * k, false, "Quiet"); DockPanel.SetDock(end, Dock.Right); at = Parts.Text("", 11.5 * k, false, "Quiet"); times.Children.Add(end); times.Children.Add(at); Children.Add(times);
            Button Make(string glyph, string name, Action<Track> act, double side, double size, bool disc) { var b = Parts.Button("Round", glyph, name, () => { if (track != null) act(track); }); b.Width = b.Height = side * k; b.FontSize = size * k; b.ToolTip = name; Shape.SetCorner(b, new CornerRadius(side * k / 2)); if (disc) b.SetResourceReference(Control.BackgroundProperty, "Tile"); return b; }
            repeat = Make("\uE8EE", "Repeat", info.Media.Repeat, 38, 16, false); previous = Make("\uF8AC", "Previous", info.Media.Previous, 46, 15, true); play = Make("\uF8AE", "Pause", info.Media.Toggle, 46, 17, true); next = Make("\uF8AD", "Next", info.Media.Next, 46, 15, true); shuffle = Make("\uE8B1", "Shuffle", info.Media.Shuffle, 38, 16, false);
            var row = new Grid { Margin = new Thickness(0, 6 * k, 0, 0) }; int i = 0; foreach (var b in new[] { repeat, previous, play, next, shuffle }) { row.ColumnDefinitions.Add(new ColumnDefinition()); Grid.SetColumn(b, i++); b.HorizontalAlignment = HorizontalAlignment.Center; row.Children.Add(b); } Children.Add(row);
            // The volume of the whole PC, the same one as in quick settings.
            mute = Parts.Button("Round", "\uE995", "Mute", () => info.SetMuted(!info.Muted)); mute.Width = mute.Height = 32; percent = Parts.Text("", 11.5, false, "Quiet"); percent.Width = 34; percent.TextAlignment = TextAlignment.Right; volume.Moved += info.SetVolume; volume.Margin = new Thickness(6, 0, 2, 0);
            var sound = new DockPanel { Margin = new Thickness(-4, 10, 2, 0), LayoutTransform = new ScaleTransform(k, k) }; DockPanel.SetDock(mute, Dock.Left); DockPanel.SetDock(percent, Dock.Right); sound.Children.Add(mute); sound.Children.Add(percent); sound.Children.Add(volume); Children.Add(sound);
            frame.Tick += (s, e) => Beat(); Loaded += (s, e) => { last = clock.Elapsed.TotalSeconds; frame.Start(); info.Changed += Sound; Sound(); }; Unloaded += (s, e) => { frame.Stop(); info.Changed -= Sound; };
        }
        public void Show(Track t)
        {
            track = t; if (t == null) return;
            if (volume.Resources["Accent"] is not SolidColorBrush b0 || b0.Color != t.Tint) volume.Resources["Accent"] = new SolidColorBrush(t.Tint); seek.Tint = t.Tint; seek.CanSeek = t.CanSeek && t.Length > TimeSpan.Zero; times.Visibility = t.Length > TimeSpan.Zero ? Visibility.Visible : Visibility.Hidden;
            play.Content = t.Playing ? "\uF8AE" : "\uF5B0"; Name(play, t.Playing ? "Pause" : "Play"); play.IsEnabled = t.CanToggle; previous.IsEnabled = t.CanPrevious; next.IsEnabled = t.CanNext;
            bool looping = t.Repeat != MediaPlaybackAutoRepeatMode.None; repeat.Content = t.Repeat == MediaPlaybackAutoRepeatMode.Track ? "\uE8ED" : "\uE8EE"; Name(repeat, t.Repeat switch { MediaPlaybackAutoRepeatMode.Track => "Repeating this song", MediaPlaybackAutoRepeatMode.List => "Repeating all", _ => "Repeat" }); Name(shuffle, t.Shuffle ? "Shuffle is on" : "Shuffle");
            repeat.Foreground = looping ? new SolidColorBrush(t.Tint) : Brushes.White; shuffle.Foreground = t.Shuffle ? new SolidColorBrush(t.Tint) : Brushes.White;
            foreach (var b in new[] { repeat, previous, play, next, shuffle }) b.Opacity = b.IsEnabled ? 1 : .35;
            // Apps that can't do these say so; an empty place looks better than a dead button.
            repeat.Visibility = t.CanRepeat ? Visibility.Visible : Visibility.Hidden; shuffle.Visibility = t.CanShuffle ? Visibility.Visible : Visibility.Hidden;
            frame.Interval = TimeSpan.FromMilliseconds(33); Beat();
            static void Name(Button b, string s) { AutomationProperties.SetName(b, s); b.ToolTip = s; }
        }

        void Sound()
        {
            volume.IsEnabled = mute.IsEnabled = info.Volume != null; volume.Report(info.Volume ?? 0); volume.Opacity = info.Muted ? .5 : 1; percent.Text = info.Volume is int v ? info.Muted ? "Off" : v + "%" : "";
            mute.Content = Parts.Speaker(info); string name = info.Muted ? "Unmute" : "Mute"; AutomationProperties.SetName(mute, name); mute.ToolTip = name;
        }

        void Beat()
        {
            double now = clock.Elapsed.TotalSeconds, step = Math.Min(.1, now - last); last = now; if (track == null) return;
            var t = track.Now; bool known = track.Length > TimeSpan.Zero; seek.Step(known ? t / track.Length : 0, known, track.Playing ? info.Audio.Level : 0, step); Stepped?.Invoke(step);
            var shown = seek.Dragging >= 0 ? track.Length * seek.Dragging : t; Put(at, Clock(shown)); Put(end, Clock(track.Length));
            // Thirty steps a second only while something moves.
            bool busy = track.Playing || seek.Hills > 0 || seek.IsMouseOver || Moving(); var want = TimeSpan.FromMilliseconds(busy ? 33 : 250); if (frame.Interval != want) frame.Interval = want;
            static void Put(TextBlock b, string s) { if (b.Text != s) b.Text = s; }
        }
        public static string Clock(TimeSpan t) => t.TotalHours >= 1 ? $"{(int)t.TotalHours}:{t.Minutes:00}:{t.Seconds:00}" : $"{t.Minutes:00}:{t.Seconds:00}";
    }

    // Lists the sound outputs of this PC and switches between them.
    sealed class OutputList : StackPanel
    {
        readonly SystemInfo info; string drawn;
        public OutputList(SystemInfo info) { this.info = info; Loaded += (s, e) => { info.Changed += Draw; info.ReadOutputs(); Draw(); }; Unloaded += (s, e) => info.Changed -= Draw; }
        public int Count => info.Outputs.Count;
        void Draw()
        {
            string key = string.Join("|", info.Outputs.Select(o => o.Id + o.Name + o.Default)); if (key == drawn) return; drawn = key; Children.Clear();
            foreach (var o in info.Outputs)
            {
                var row = new DockPanel(); var symbol = Parts.Symbol(Glyph(o.Name), 15); symbol.Width = 22; DockPanel.SetDock(symbol, Dock.Left); row.Children.Add(symbol);
                if (o.Default) { var tick = Parts.Symbol("\uE73E", 13); tick.Margin = new Thickness(8, 0, 0, 0); DockPanel.SetDock(tick, Dock.Right); row.Children.Add(tick); }
                var words = new StackPanel { Margin = new Thickness(9, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center }; words.Children.Add(Parts.Text(o.Name, 12.5, true)); if (!string.IsNullOrEmpty(o.Detail)) words.Children.Add(Parts.Text(o.Detail, 11.5, false, "Quiet")); row.Children.Add(words);
                var b = Parts.Button("Row", row, o.Name + (o.Default ? ", in use" : ""), async () => { if (!await info.Audio.Use(o.Id)) Parts.Open("ms-settings:sound"); info.ReadOutputs(); }); b.Padding = new Thickness(10, 7, 12, 7); b.Margin = new Thickness(0, 0, 0, 3); if (o.Default) b.SetResourceReference(Control.BackgroundProperty, "Tile"); Children.Add(b);
            }
            if (info.Outputs.Count == 0) { var none = Parts.Text("No sound output is connected", 12.5, false, "Quiet"); none.Margin = new Thickness(10, 6, 0, 8); Children.Add(none); }
        }
        public static string Glyph(string name) => name.Contains("phone", StringComparison.OrdinalIgnoreCase) || name.Contains("headset", StringComparison.OrdinalIgnoreCase) || name.Contains("buds", StringComparison.OrdinalIgnoreCase) ? "\uE7F6" : "\uE7F5";
    }

    // The song, over its own cover.
    sealed class MediaCard : Border
    {
        readonly SystemInfo info; readonly Marquee title = new Marquee(15.5); readonly MediaControls controls; readonly TextBlock app, device, speaker; readonly Image icon = new Image { Width = 16, Height = 16, Margin = new Thickness(0, 0, 7, 0) }; readonly Border outputs = new Border { Visibility = Visibility.Collapsed, Margin = new Thickness(-6, 10, -6, -4) };
        BitmapSource painted; Color paintedTint; bool everPainted; double paintedWidth;
        public MediaControls Controls => controls; public Button Where { get; } public Button Big { get; } public string Title => title.Text; public OutputList Outputs => outputs.Child as OutputList;

        public MediaCard(SystemInfo info, Action expand)
        {
            this.info = info; CornerRadius = new CornerRadius(26); Margin = new Thickness(4, 0, 4, 0); Padding = new Thickness(18, 12, 18, 15); OnArt(Resources);
            var all = new StackPanel(); Child = all; app = Parts.Text("", 12, true); device = Parts.Text("", 12, false, "Quiet"); device.MaxWidth = 130; speaker = Parts.Symbol("\uE7F5", 14);
            var head = new DockPanel { Margin = new Thickness(0, 0, -8, 4), Height = 32 };
            Big = Parts.Button("Round", "\uE740", "Full screen", expand); Big.FontSize = 13; Big.Width = Big.Height = 32; Big.ToolTip = "Full screen"; DockPanel.SetDock(Big, Dock.Right); head.Children.Add(Big);
            var place = new StackPanel { Orientation = Orientation.Horizontal }; device.Margin = new Thickness(0, 0, 7, 0); place.Children.Add(device); place.Children.Add(speaker);
            Where = Parts.Button("Row", place, "Sound output", () => { bool open = outputs.Visibility != Visibility.Visible; outputs.Child = open ? new OutputList(info) : null; outputs.Visibility = open ? Visibility.Visible : Visibility.Collapsed; }); Where.Padding = new Thickness(10, 6, 9, 6); Where.ToolTip = "Choose where the sound plays"; DockPanel.SetDock(Where, Dock.Right); head.Children.Add(Where);
            DockPanel.SetDock(icon, Dock.Left); head.Children.Add(icon); head.Children.Add(app); all.Children.Add(head); all.Children.Add(title);
            controls = new MediaControls(info, 1); controls.Stepped += title.Step; controls.Moving = () => title.Moves; controls.Margin = new Thickness(0, -4, 0, 0); all.Children.Add(controls); all.Children.Add(outputs);
            SizeChanged += (s, e) => Paint();
        }

        // Always light on dark: the text sits on a darkened cover, whatever the panel around it looks like.
        public static void OnArt(ResourceDictionary r)
        {
            void Put(string name, byte a) { var b = new SolidColorBrush(Color.FromArgb(a, 255, 255, 255)); b.Freeze(); r[name] = b; }
            Put("Ink", 255); Put("Quiet", 200); Put("Tile", 42); Put("TileOver", 72); Put("Over", 40); Put("Track", 60); Put("Accent", 255);
        }

        public void Update()
        {
            var t = info.Media.Current; if (t == null) return;
            title.Text = t.Line; app.Text = t.App; icon.Source = t.Icon; icon.Visibility = t.Icon == null ? Visibility.Collapsed : Visibility.Visible;
            var o = info.Output; device.Text = o?.Name ?? "No output"; speaker.Text = OutputList.Glyph(device.Text); controls.Show(t); Paint();
        }

        void Paint()
        {
            var t = info.Media.Current; double w = ActualWidth, h = ActualHeight; if (t == null || w < 10 || h < 10) return;
            if (everPainted && painted == t.Art && paintedTint == t.Tint && paintedWidth == w && Background is ImageBrush b && Math.Abs(((BitmapSource)b.ImageSource).Height - h) < 1) return;
            painted = t.Art; paintedTint = t.Tint; paintedWidth = w; everPainted = true; Background = new ImageBrush(Backdrop(t, w, h, VisualTreeHelper.GetDpi(this).DpiScaleX * ((TransformToAncestor((Visual)PresentationSource.FromVisual(this)?.RootVisual ?? this) as MatrixTransform)?.Matrix.M11 ?? 1))) { Stretch = Stretch.Fill };
        }

        // Mixed once per song at the exact size, so nothing has to be blended while the wave moves.
        static BitmapSource Backdrop(Track t, double w, double h, double scale)
        {
            var v = new DrawingVisual(); RenderOptions.SetBitmapScalingMode(v, BitmapScalingMode.HighQuality); var area = new Rect(0, 0, w, h); Color Deep(double k) => Color.FromRgb((byte)(t.Tint.R * k), (byte)(t.Tint.G * k), (byte)(t.Tint.B * k));
            using (var dc = v.RenderOpen())
            {
                dc.DrawRectangle(new LinearGradientBrush(Deep(.42), Deep(.16), 60), null, area);
                if (t.Art != null)
                {
                    double k = Math.Max(w / t.Art.PixelWidth, h / t.Art.PixelHeight), iw = t.Art.PixelWidth * k, ih = t.Art.PixelHeight * k; dc.DrawImage(t.Art, new Rect((w - iw) / 2, (h - ih) * .38, iw, ih));
                    dc.DrawRectangle(new LinearGradientBrush(new GradientStopCollection { new GradientStop(Color.FromArgb(120, 0, 0, 0), 0), new GradientStop(Color.FromArgb(150, 0, 0, 0), .45), new GradientStop(Color.FromArgb(196, 0, 0, 0), 1) }, 90), null, area);
                }
            }
            var r = new RenderTargetBitmap((int)Math.Ceiling(w * scale), (int)Math.Ceiling(h * scale), 96 * scale, 96 * scale, PixelFormats.Pbgra32); r.Render(v); r.Freeze(); return r;
        }
    }

    // The card, then any other players, then apps that make sound without saying what it is.
    sealed class MediaStack : StackPanel
    {
        readonly SystemInfo info; readonly MediaCard card; readonly StackPanel rest = new StackPanel(); string drawn; readonly bool alone;
        public MediaCard Card => card; public int Others => rest.Children.Count; public event Action Resized;
        public double Room => Visibility != Visibility.Visible ? 0 : DesiredSize.Height;

        public MediaStack(SystemInfo info, Action expand, bool alone)
        {
            this.info = info; this.alone = alone; card = new MediaCard(info, expand); Children.Add(card); Children.Add(rest); if (alone) Margin = new Thickness(14);
            info.Media.Changed += Update; info.Changed += Update; Unloaded += (s, e) => { info.Media.Changed -= Update; info.Changed -= Update; }; Update();
        }

        void Update()
        {
            var now = info.Media.Current; card.Visibility = now == null ? Visibility.Collapsed : Visibility.Visible; card.Update();
            var others = info.Media.All.Where(t => t != now && t.Title.Length > 0).ToList(); var apps = info.Sounding;
            string key = (now == null) + string.Join("|", others.Select(t => t.AppId + t.Title + t.Playing + (t.Art != null))) + "/" + string.Join("|", apps.Select(a => a.Path + a.Muted));
            if (key != drawn)
            {
                drawn = key; rest.Children.Clear(); foreach (var t in others) rest.Children.Add(Player(t)); foreach (var a in apps) rest.Children.Add(App(a));
                if (alone && now == null && rest.Children.Count == 0) { var none = Parts.Text("Nothing is playing", 13, false, "Quiet"); none.HorizontalAlignment = HorizontalAlignment.Center; none.Margin = new Thickness(0, 14, 0, 14); rest.Children.Add(none); }
                Visibility = alone || now != null || rest.Children.Count > 0 ? Visibility.Visible : Visibility.Collapsed; Resized?.Invoke();
            }
        }

        FrameworkElement Line(ImageSource picture, string name, string detail, string glyph, string what, Action act, Action open)
        {
            FrameworkElement face = picture != null ? new Border { Background = new ImageBrush(picture) { Stretch = Stretch.UniformToFill } } : new Border { Child = Parts.Symbol("\uE8D6", 15) }.Colour(Border.BackgroundProperty, "Track"); face.Width = face.Height = 36; ((Border)face).CornerRadius = new CornerRadius(10);
            var words = new StackPanel { Margin = new Thickness(11, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center }; words.Children.Add(Parts.Text(name, 12.5, true)); words.Children.Add(Parts.Text(detail, 11.5, false, "Quiet"));
            var row = new DockPanel(); DockPanel.SetDock(face, Dock.Left); row.Children.Add(face); row.Children.Add(words); FrameworkElement body = row;
            if (open != null) { var b = Parts.Button("Row", row, name, open); b.Padding = new Thickness(9, 7, 4, 7); body = b; } else row.Margin = new Thickness(9, 7, 4, 7);
            var side = Parts.Button("Round", glyph, what + " " + name, act); side.ToolTip = what; side.Margin = new Thickness(0, 0, 8, 0); DockPanel.SetDock(side, Dock.Right); var all = new DockPanel(); all.Children.Add(side); all.Children.Add(body);
            return new Border { CornerRadius = new CornerRadius(18), Margin = new Thickness(4, 6, 4, 0), Child = all }.Colour(Border.BackgroundProperty, "Tile");
        }
        FrameworkElement Player(Track t) => Line(t.Art, t.Title, string.IsNullOrEmpty(t.Artist) ? t.App : t.App + "  \u2022  " + t.Artist, t.Playing ? "\uF8AE" : "\uF5B0", t.Playing ? "Pause" : "Play", () => info.Media.Toggle(t), () => info.Media.Pick(t));
        FrameworkElement App(SoundApp a)
        {
            BitmapSource picture = null; Icons.Get(a.Path, i => picture = i, 64); // at once if it was seen before
            var line = Line(picture, a.Name, a.Muted ? "Muted" : "Playing sound", a.Muted ? "\uE74F" : "\uE995", a.Muted ? "Unmute" : "Mute", () => info.MuteApp(a, !a.Muted), null);
            if (picture == null) Icons.Get(a.Path, i => { if (i != null) { drawn = null; if (IsLoaded) Update(); } }, 64); return line;
        }
    }
}
