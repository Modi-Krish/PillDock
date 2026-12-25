using System;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace PillDock.Overlays
{
    // The whole screen for the song: clock, cover and controls, like a phone's lock screen. It does not lock the PC;
    // its lock button hands over to the real Windows lock screen, which no other program can draw on.
    sealed class PlayerScreen : Window
    {
        [StructLayout(LayoutKind.Sequential)] struct LASTINPUT { public uint Size, Time; }
        [DllImport("user32.dll")] static extern bool GetLastInputInfo(ref LASTINPUT l);
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int hgt, uint flags);
        public static TimeSpan Idle { get { var l = new LASTINPUT { Size = 8 }; return GetLastInputInfo(ref l) ? TimeSpan.FromMilliseconds(unchecked((uint)Environment.TickCount - l.Time)) : TimeSpan.Zero; } }

        readonly SystemInfo info; readonly Image back = new Image { Stretch = Stretch.UniformToFill }, back2 = new Image { Stretch = Stretch.UniformToFill, Opacity = 0 }; readonly Border cover = new Border { Width = 372, Height = 372, CornerRadius = new CornerRadius(34) }, shade = new Border { CornerRadius = new CornerRadius(34) };
        readonly TextBlock date, clock, app, artist, note; readonly Marquee title = new Marquee(23, true); readonly Image icon = new Image { Width = 18, Height = 18, Margin = new Thickness(0, 0, 8, 0) }; readonly MediaControls controls; readonly StackPanel corner = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(26) };
        readonly DispatcherTimer minute = new DispatcherTimer(), rest = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) }; BitmapSource shown; bool drawn, leaving; Point seen = new Point(-1, -1);
        public MediaControls Controls => controls; public string Title2 => title.Text; public Button Lock { get; } public bool HasCover => cover.Background is ImageBrush;

        public PlayerScreen(SystemInfo info, Display d)
        {
            this.info = info; Title = "PillDock player"; WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.NoResize; ShowInTaskbar = false; Topmost = true; Background = Brushes.Black; Opacity = 1; FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI"); UseLayoutRounding = true; WindowStartupLocation = WindowStartupLocation.Manual;
            Resources.MergedDictionaries.Add((ResourceDictionary)Application.LoadComponent(new Uri("/PillDock;component/Overlays/Panels.xaml", UriKind.Relative))); MediaCard.OnArt(Resources);
            RenderOptions.SetBitmapScalingMode(back, BitmapScalingMode.HighQuality); RenderOptions.SetBitmapScalingMode(back2, BitmapScalingMode.HighQuality); RenderOptions.SetBitmapScalingMode(cover, BitmapScalingMode.HighQuality);

            var column = new StackPanel { Width = 460, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            date = Parts.Text("", 18, true); clock = Parts.Text("", 104); clock.FontFamily = new FontFamily("Segoe UI Variable Display Light, Segoe UI Light"); clock.FontWeight = FontWeights.Light; clock.LineStackingStrategy = LineStackingStrategy.BlockLineHeight; clock.LineHeight = 112; foreach (var t in new[] { date, clock }) t.HorizontalAlignment = HorizontalAlignment.Center; clock.Margin = new Thickness(0, -2, 0, 16); column.Children.Add(date); column.Children.Add(clock);
            // The name sits on the lower part of the cover, over a soft shade.
            shade.Background = new LinearGradientBrush(new GradientStopCollection { new GradientStop(Color.FromArgb(0, 0, 0, 0), .45), new GradientStop(Color.FromArgb(205, 0, 0, 0), 1) }, 90); shade.BorderBrush = new SolidColorBrush(Color.FromArgb(56, 255, 255, 255)); shade.BorderThickness = new Thickness(1);
            app = Parts.Text("", 13, false, "Quiet"); artist = Parts.Text("", 15, false); artist.HorizontalAlignment = HorizontalAlignment.Center; note = Parts.Symbol("\uE8D6", 92); note.Opacity = .5; note.Margin = new Thickness(0, 0, 0, 60);
            var from = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 0, 0, 5) }; from.Children.Add(icon); from.Children.Add(app);
            var words = new StackPanel { VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(24, 0, 24, 20) }; words.Children.Add(from); words.Children.Add(title); words.Children.Add(artist); var on = new Grid(); on.Children.Add(note); on.Children.Add(shade); on.Children.Add(words); cover.Child = on; column.Children.Add(cover);
            controls = new MediaControls(info, 1.22) { Margin = new Thickness(0, 16, 0, 0) }; controls.Stepped += title.Step; controls.Moving = () => title.Moves; column.Children.Add(controls);

            Button Corner(string glyph, string name, Action act) { var b = Parts.Button("Round", glyph, name, act); b.Width = b.Height = 46; b.FontSize = 17; b.ToolTip = name; b.Margin = new Thickness(10, 0, 0, 0); Shape.SetCorner(b, new CornerRadius(23)); b.SetResourceReference(Control.BackgroundProperty, "Tile"); corner.Children.Add(b); return b; }
            Lock = Corner("\uE72E", "Lock this PC", () => { Leave(); Account.Lock(); }); Corner("\uE711", "Close", Leave);

            var veil = new Border { Background = new LinearGradientBrush(Color.FromArgb(96, 0, 0, 0), Color.FromArgb(176, 0, 0, 0), 90) }; var fit = new Viewbox { Child = column, Stretch = Stretch.Uniform, MaxHeight = double.PositiveInfinity, Margin = new Thickness(0, 58, 0, 52) };
            var all = new Grid { ClipToBounds = true }; foreach (var e in new UIElement[] { back, back2, veil, fit, corner }) all.Children.Add(e); Content = all;

            // Anything beside the controls closes it, and so does any key that doesn't control the music.
            MouseLeftButtonDown += (s, e) => { if (!e.Handled) Leave(); }; column.Background = Brushes.Transparent; cover.MouseLeftButtonDown += (s, e) => e.Handled = true; controls.Background = Brushes.Transparent; controls.MouseLeftButtonDown += (s, e) => e.Handled = true;
            PreviewKeyDown += (s, e) => { var t = info.Media.Current; if (e.Key == Key.Space && t != null) { info.Media.Toggle(t); e.Handled = true; } else if (e.Key is not (Key.Left or Key.Right or Key.Up or Key.Down or Key.Tab or Key.Enter or Key.LeftShift or Key.RightShift or Key.System or Key.LWin or Key.RWin or Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt) && !(e.Key >= Key.VolumeMute && e.Key <= Key.MediaPlayPause)) { e.Handled = true; Leave(); } };
            // The pointer and the corner buttons fade away while the hand rests.
            rest.Tick += (s, e) => { rest.Stop(); if (!corner.IsMouseOver) { Cursor = Cursors.None; corner.BeginAnimation(OpacityProperty, new DoubleAnimation(0, TimeSpan.FromMilliseconds(500))); } };
            MouseMove += (s, e) => { var p = e.GetPosition(this); if (p == seen) return; seen = p; Wake(); }; Deactivated += (s, e) => Leave();
            minute.Tick += (s, e) => Time(); info.Media.Changed += Update;
            Closed += (s, e) => { minute.Stop(); rest.Stop(); info.Media.Changed -= Update; };
            Time(); Update();

            var h = new WindowInteropHelper(this).EnsureHandle(); SetWindowPos(h, (IntPtr)(-1), d.Bounds.Left, d.Bounds.Top, d.Bounds.Width, d.Bounds.Height, 0x10);
            Opacity = 0; ((FrameworkElement)Content).Opacity = 0; Loaded += (s, e) => { SetWindowPos(h, (IntPtr)(-1), d.Bounds.Left, d.Bounds.Top, d.Bounds.Width, d.Bounds.Height, 0x10); Opacity = 1; ((UIElement)Content).BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(380 / Glass.Motion.Speed))); Activate(); Focus(); Wake(); };
        }

        void Wake() { Cursor = Cursors.Arrow; corner.BeginAnimation(OpacityProperty, new DoubleAnimation(1, TimeSpan.FromMilliseconds(160))); rest.Stop(); rest.Start(); }

        public void Leave()
        {
            if (leaving) return;
            leaving = true; var a = new DoubleAnimation(0, TimeSpan.FromMilliseconds(180)); a.Completed += (s, e) => Close(); ((UIElement)Content).BeginAnimation(OpacityProperty, a);
        }

        void Time() { var now = DateTime.Now; date.Text = now.ToString("dddd, d MMMM", CultureInfo.CurrentCulture); clock.Text = now.ToString(CultureInfo.CurrentCulture.DateTimeFormat.ShortTimePattern.Contains('t') ? "h:mm" : CultureInfo.CurrentCulture.DateTimeFormat.ShortTimePattern, CultureInfo.CurrentCulture); minute.Interval = TimeSpan.FromMilliseconds(60050 - now.Second * 1000 - now.Millisecond); minute.Start(); }

        void Update()
        {
            var t = info.Media.Current; if (t == null) { if (IsLoaded) Leave(); return; }
            title.Text = t.Title; artist.Text = t.Artist; artist.Visibility = t.Artist.Length > 0 ? Visibility.Visible : Visibility.Collapsed; app.Text = t.App; icon.Source = t.Icon; icon.Visibility = t.Icon != null ? Visibility.Visible : Visibility.Collapsed; controls.Show(t);
            if (drawn && shown == t.Art) return;
            shown = t.Art; note.Visibility = t.Art == null ? Visibility.Visible : Visibility.Collapsed; Color Deep(double k) => Color.FromRgb((byte)(t.Tint.R * k), (byte)(t.Tint.G * k), (byte)(t.Tint.B * k));
            cover.Background = t.Art != null ? new ImageBrush(t.Art) { Stretch = Stretch.UniformToFill } : new LinearGradientBrush(Deep(.55), Deep(.22), 60);
            // A cover shrunk to a few pixels and stretched again is a soft blur that costs nothing to show.
            back2.Source = Blurred(t); back2.BeginAnimation(OpacityProperty, null); if (!drawn) { back.Source = back2.Source; back2.Opacity = 0; drawn = true; return; }
            var fade = new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(600)); var next = back2.Source; fade.Completed += (s, e) => { if (back2.Source != next) return; back.Source = next; back2.BeginAnimation(OpacityProperty, null); back2.Opacity = 0; }; back2.BeginAnimation(OpacityProperty, fade);
        }

        static BitmapSource Blurred(Track t)
        {
            BitmapSource Draw(int w, int h, Action<DrawingContext> what) { var v = new DrawingVisual(); RenderOptions.SetBitmapScalingMode(v, BitmapScalingMode.HighQuality); using (var dc = v.RenderOpen()) what(dc); v.Effect = w > 100 ? new System.Windows.Media.Effects.BlurEffect { Radius = 60, RenderingBias = System.Windows.Media.Effects.RenderingBias.Quality } : null; var r = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32); r.Render(v); r.Freeze(); return r; }
            var small = t.Art == null ? null : Draw(8, 6, dc => dc.DrawImage(t.Art, new Rect(0, 0, 8, 6)));
            var deep = Color.FromRgb((byte)(t.Tint.R * .5), (byte)(t.Tint.G * .5), (byte)(t.Tint.B * .5));
            return Draw(480, 270, dc => { dc.DrawRectangle(new LinearGradientBrush(deep, Color.FromRgb((byte)(deep.R / 3), (byte)(deep.G / 3), (byte)(deep.B / 3)), 70), null, new Rect(-80, -80, 640, 430)); if (small != null) dc.DrawImage(small, new Rect(-70, -55, 620, 380)); });
        }
    }
}
