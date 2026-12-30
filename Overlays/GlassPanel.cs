using System;
using System.Numerics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using PillDock.Glass;
using ContainerVisual = Windows.UI.Composition.ContainerVisual;

namespace PillDock.Overlays
{
    // A panel that drops down from the status pill, or rises from the dock. The glass is drawn by the compositor in one window; ordinary WPF
    // controls sit in a clear window right above it, so sliders, scrolling and the keyboard just work.
    sealed class GlassPanel : IDisposable
    {
        public const double Narrow = 400; double width = Narrow;
        const double Corner = 30, Margin = 48;

        readonly OverlayWindow back = new OverlayWindow("PillDock panel glass");
        readonly GlassCapsule glass = new GlassCapsule(Corner);
        readonly ContainerVisual stage;
        readonly Window front; readonly Border body; readonly Grid frame = new Grid();
        IntPtr before; public IntPtr Before => before; RECT display; int x, y; bool up, middle; double scale = 1; bool closing, active, aside; Vector2 shown; GlassLook looks;

        public string Showing { get; private set; }  // which panel is open, or null
        public bool IsOpen => Showing != null && !closing;
        public bool Dark { get; set; } // set just before the content is made, which may want to know
        public event Action Closed;
        public IntPtr Handle => new WindowInteropHelper(front).Handle;
        public FrameworkElement Content => (FrameworkElement)body.Child;
        public RECT Area { get; private set; } // on screen, in pixels

        // One that is "still" only shows something: it never takes the focus and doesn't leave by itself.
        readonly bool still; const int EXSTYLE = -20, NOACTIVATE = 0x8000000, TOOL = 0x80; [System.Runtime.InteropServices.DllImport("user32.dll")] static extern int SetWindowLong(IntPtr h, int i, int v);

        internal static bool Shy; // for tests that run beside somebody's work: no panel comes to the front
        public GlassPanel(bool still = false)
        {
            this.still = still;
            stage = GlassEngine.Compositor.CreateContainerVisual(); stage.RelativeSizeAdjustment = Vector2.One; stage.Opacity = 0;
            back.Root.Children.InsertAtTop(stage); stage.Children.InsertAtTop(glass.Visual);
            // Barely-there paint, so clicks between controls stay on the panel.
            body = new Border { Background = new SolidColorBrush(Color.FromArgb(1, 128, 128, 128)), CornerRadius = new CornerRadius(Corner), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
            frame.Children.Add(body);
            front = new Window
            {
                Title = "PillDock panel", WindowStyle = WindowStyle.None, AllowsTransparency = true, Background = Brushes.Transparent, ShowInTaskbar = false, ResizeMode = ResizeMode.NoResize, Topmost = true,
                FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI"), FontSize = 13, UseLayoutRounding = true, Content = frame,
            };
            front.Resources.MergedDictionaries.Add((ResourceDictionary)Application.LoadComponent(new Uri("/PillDock;component/Overlays/Panels.xaml", UriKind.Relative)));
            front.SetResourceReference(System.Windows.Controls.Control.ForegroundProperty, "Ink");
            new WindowInteropHelper(front) { Owner = back.Handle }.EnsureHandle();
            // See-through windows are copied back from the GPU anyway, so drawing these few controls without it is lighter.
            HwndSource.FromHwnd(Handle).CompositionTarget.RenderMode = RenderMode.SoftwareOnly;
            if (still)
            {
                front.ShowActivated = false; SetWindowLong(Handle, EXSTYLE, Native.GetWindowLong(Handle, EXSTYLE) | NOACTIVATE | TOOL);
                HwndSource.FromHwnd(Handle).AddHook((IntPtr h, int m, IntPtr w, IntPtr l, ref bool done) => { if (m != 0x21) return IntPtr.Zero; done = true; return (IntPtr)3; }); return; // take the click, never the focus
            }
            front.Activated += (s, e) => { active = true; aside = false; };
            front.Deactivated += (s, e) =>
            {
                active = false; if (NativeTaskbar.TakenOver) { Close(false); return; }
                // On the Windows taskbar in our glass, a second click on Start has to find it still open to be able to close it.
                front.Dispatcher.BeginInvoke(new Action(() => { if (!IsOpen || active || closing) return; if (Native.IsTaskbar(Native.GetForegroundWindow())) aside = true; else Close(false); }));
            };
            front.PreviewKeyDown += (s, e) => { if (e.Key == System.Windows.Input.Key.Escape) { e.Handled = true; Close(true); } };
        }

        // Opens below (x, y) or above it, centred there or with its right edge there. Opening another panel there swaps the content in place.
        public void Show(string name, FrameworkElement content, GlassLook look, Display d, int atX, int atY, bool upwards, bool centred, double wide)
        {
            bool swap = Showing != null && !closing && atX == x; Showing = name; closing = false; scale = d.Scale; display = d.Bounds; x = atX; y = atY; up = upwards; middle = centred; width = wide;
            looks = look; Dark = look.Dark; Parts.Colours(front.Resources, Dark); body.Child = content; content.SizeChanged += (s, e) => { if (body.Child == content && front.IsVisible) Fit(look, 220); };
            Fit(look, swap ? 240 : 0);
            if (swap) { Fade(content, 0, 1, 200, 40); return; }

            // Clicking the Windows taskbar brings it to the front; what counts is the app that was there before.
            if (Native.GetForegroundWindow() is var f && f != Handle) before = Native.IsTaskbar(f) ? AppTracker.Topmost() : f;
            back.Show(); glass.Refresh(); stage.CenterPoint = new Vector3(middle ? back.Width / 2f : (float)(back.Width - Margin * scale), (float)(up ? back.Height - Margin * scale : Margin * scale), 0);
            stage.StopAnimation("Offset"); stage.Offset = new Vector3(0, (float)((up ? 14 : -10) * scale), 0); stage.Scale = new Vector3(.95f, .95f, 1); stage.Opacity = 0;
            Motion.Move(stage, Vector3.Zero, 360); Motion.Zoom(stage, 1, 360); Motion.Fade(stage, 1, 160);
            front.Opacity = 1; Fade(frame, 0, 1, 170, 50); if (Shy) front.ShowActivated = false; front.Show(); if (still || Shy) return; front.Activate(); Native.SetForegroundWindow(Handle);
            // Windows sometimes turns down the first request while the click is still being handled.
            var again = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(60) }; again.Tick += (s, e) => { again.Stop(); if (IsOpen && Native.GetForegroundWindow() != Handle) { Native.SetForegroundWindow(Handle); front.Activate(); } }; again.Start();
        }

        public void MoveTo(int atX, int atY) { if (!IsOpen || atX == x && atY == y) return; x = atX; y = atY; shown = default; Fit(looks, 0); }

        public void Redraw() { if (IsOpen) glass.Restyle(looks); }

        public void Close(bool giveBack)
        {
            if (Showing == null || closing) return;
            closing = true; bool mine = active || aside || Native.GetForegroundWindow() == Handle; aside = false;
            Fade(frame, frame.Opacity, 0, 90, 0);
            Motion.WhenDone(() => { Motion.Move(stage, new Vector3(0, (float)((up ? 10 : -8) * scale), 0), 170, Ease.In); Motion.Zoom(stage, .97f, 170, Ease.In); Motion.Fade(stage, 0, 160, Ease.In); }, () =>
            {
                if (!closing || gone) return; // opened again meanwhile
                closing = false; Showing = null; front.Hide(); back.Hide(); body.Child = null;
            });
            if (giveBack && mine && Native.IsWindow(before)) Native.SetForegroundWindow(before);
            Closed?.Invoke();
        }

        // Clicking elsewhere normally takes the focus from the panel, which closes it. This covers the case where
        // Windows never gave it the focus in the first place.
        public void FrontChanged() { var f = Native.GetForegroundWindow(); if (IsOpen && !active && f != Handle && (f != before || aside) && !(Native.IsTaskbar(f) && !NativeTaskbar.TakenOver)) Close(false); }

        // Makes the open panel wider or narrower, evenly to both sides.
        public void Widen(double wide) { if (!IsOpen || wide == width) return; width = wide; Fit(looks, 260); }

        // Sizes both windows to the content. The glass glides to a new height; the controls are simply there.
        void Fit(GlassLook look, double ms)
        {
            double dpi = VisualTreeHelper.GetDpi(front).DpiScaleX, k = scale / dpi; body.Width = width; body.LayoutTransform = k == 1 ? Transform.Identity : new ScaleTransform(k, k);
            body.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            int w = (int)Math.Round(width * scale), h = (int)Math.Ceiling(body.DesiredSize.Height * dpi), m = (int)Math.Round(Margin * scale); var size = new Vector2(w, h);
            if (ms > 0 && size == shown) return;
            var old = shown; shown = size;
            int left = middle ? Math.Clamp(x - w / 2, display.Left + 8, Math.Max(display.Left + 8, display.Right - w - 8)) : x - w, top = up ? y - h : y; Area = new RECT(left, top, left + w, top + h);
            // While it glides, the glass needs room for whichever of the two sizes is larger.
            int spare = ms > 0 && middle ? (Math.Max(w, (int)old.X) - w) / 2 : 0;
            back.SetBounds(left - m - spare, top - m, w + 2 * (m + spare), Math.Max(h, up ? 0 : (int)old.Y * (ms > 0 ? 1 : 0)) + 2 * m);
            glass.Visual.StopAnimation("Size"); glass.Visual.StopAnimation("Offset"); glass.Visual.Offset = new Vector3(m + spare, m, 0); glass.Visual.Size = size; glass.Apply(h, scale, look);
            if (ms > 0) { glass.Visual.Size = old; Motion.Stretch(glass.Visual, size, ms); if (middle && (int)old.X != w) { glass.Visual.Offset = new Vector3(m + spare + (w - old.X) / 2, m, 0); Motion.Move(glass.Visual, new Vector3(m + spare, m, 0), ms); } }
            SetWindowPos(Handle, (IntPtr)(-1), left, top, w, h, 0x10);
        }
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int hgt, uint flags);

        static void Fade(UIElement e, double from, double to, double ms, double wait) =>
            e.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(from, to, TimeSpan.FromMilliseconds(ms / Motion.Speed)) { BeginTime = TimeSpan.FromMilliseconds(wait), FillBehavior = FillBehavior.HoldEnd });

        bool gone;
        public void Dispose() { if (gone) return; gone = true; Showing = null; front.Close(); back.Dispose(); }
    }
}
