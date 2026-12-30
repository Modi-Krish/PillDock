using System;
using System.Diagnostics;
using System.Linq;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using PillDock.Glass;
using Windows.UI.Composition;
using ContainerVisual = Windows.UI.Composition.ContainerVisual;

namespace PillDock.Overlays
{
    // What both pills share: a glass capsule in its own click-through window, the reveal and hide
    // movement, theme adaptation, and turning pointer input into hover and clicks.
    abstract class PillOverlay : IDisposable
    {
        [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr h);
        [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr h, IntPtr dc);
        [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
        [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleBitmap(IntPtr dc, int w, int h);
        [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc, IntPtr o);
        [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr o);
        [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);
        [DllImport("gdi32.dll")] static extern int SetStretchBltMode(IntPtr dc, int mode);
        [DllImport("gdi32.dll")] static extern bool StretchBlt(IntPtr dst, int x, int y, int w, int h, IntPtr src, int sx, int sy, int sw, int sh, int rop);
        [DllImport("gdi32.dll")] static extern uint GetPixel(IntPtr dc, int x, int y);

        protected readonly Settings S;
        protected readonly Compositor C = GlassEngine.Compositor;
        protected readonly OverlayWindow Window;
        protected readonly ContainerVisual Stage, Content;
        protected readonly GlassCapsule Glass;
        protected readonly GlassLook Look = new GlassLook();
        readonly MenuHost menus;
        double shade = -1; int looks; // brightness behind the pill, 0..1, and how often it was looked for

        public Display Display { get; private set; }
        public AutoHide Hide { get; }
        protected double Scale => Display.Scale;
        protected float Px(double dip) => (float)Math.Round(dip * Scale);
        protected bool Dark => Look.Dark; public bool IsDark => Look.Dark;

        // The pill in window pixels, at rest.
        protected RECT Pill;
        protected RECT PillOnScreen => new RECT(Pill.Left + Window.X, Pill.Top + Window.Y, Pill.Right + Window.X, Pill.Bottom + Window.Y);
        public RECT PillArea => PillOnScreen;
        internal virtual System.Collections.Generic.IEnumerable<RECT> Aside => System.Array.Empty<RECT>(); protected virtual RECT Whole => PillOnScreen; // what stands beside the pill, and both together
        public bool OnScreen => Window.Visible;
        public IntPtr Handle => Window.Handle; public int Left => Window.X; public int Top => Window.Y;
        public bool IsClickThrough => Window.ClickThrough;
        public abstract System.Collections.Generic.List<POINT> TestCenters(); // screen positions of the clickable parts
        protected abstract int Edge { get; } // +1 leaves through the bottom, -1 through the top
        protected abstract RECT TriggerArea();
        protected abstract RECT KeepArea();
        protected abstract void Layout();
        protected abstract void Repaint();
        protected abstract void Hover(POINT? at);
        protected abstract void Press(bool down);
        protected abstract void Click(int button);
        protected abstract ContextMenu Menu();
        protected abstract POINT MenuSpot();
        protected virtual void BeforeReveal() { }
        protected virtual void ConfigureHide() { }

        protected PillOverlay(string title, Settings s, Display d, MenuHost menus)
        {
            S = s; Display = d; this.menus = menus;
            Window = new OverlayWindow(title) { Message = OnMessage };
            Stage = C.CreateContainerVisual(); Stage.Opacity = 0; Window.Root.Children.InsertAtTop(Stage);
            Stage.RelativeSizeAdjustment = Vector2.One;
            Glass = new GlassCapsule(); Stage.Children.InsertAtTop(Glass.Visual);
            Content = C.CreateContainerVisual(); Content.RelativeSizeAdjustment = Vector2.One; Stage.Children.InsertAtTop(Content);
            Hide = new AutoHide(TriggerArea, KeepArea, () => Native.FullScreenOn(Display));
            Hide.Changed += on => { if (on) Reveal(); else { Panel?.Close(false); Conceal(); } if (blind) Feel(); };
        }

        public void Apply(Display d = null)
        {
            if (d != null) Display = d; Inner = Display.All().Any(o => o.Handle != Display.Handle && o.Touches(Display, Edge > 0));
            Look.Transparency = S.Transparency; Look.Blur = S.Blur; Look.Shadow = S.Shadow; Look.Border = S.Border;
            Look.Dark = WantDark();
            Panel?.Close(false); Layout(); Repaint(); ConfigureHide();
            if (!Hide.Shown) Stage.Offset = Away;
        }

        // ---- space of its own, for a pill that is always there

        EdgeStrip strip; internal EdgeStrip Strip => strip;
        protected void KeepRoom(AppTracker apps, bool room, int high, bool carryOn) { if (!room) { strip?.Dispose(); strip = null; } else { strip ??= new EdgeStrip(this, apps, Edge < 0); strip.Place(Display, high, carryOn); } }
        internal void Recolour() { Adapt(); Glass.Refresh(260); } // its bent edge would go on showing the colours before
        protected bool Inner { get; private set; } // another display goes on where this one ends, so the pointer passes through here on its way
        // What of ours may lie over the windows next to the strip, so that it isn't taken for their colour.
        internal virtual System.Collections.Generic.IEnumerable<RECT> Covering() { yield return Whole.Grow((int)Px(90), 0, (int)Px(90), 0); if (PanelOpen) yield return Panel.Area.Grow((int)Px(40), 0, (int)Px(40), 0); }

        // ---- showing and hiding

        Vector3 Away => new Vector3(0, Edge > 0 ? Window.Height - Pill.Top + Px(6) : -(Pill.Bottom + Px(6)), 0);

        void Reveal()
        {
            flipped = 0; // coming back it may look different at once
            // It sets off at once. What lies behind it is looked at meanwhile, because a look at the screen takes a whole frame.
            Log.At = "coming"; long from = Stopwatch.GetTimestamp(); bool fresh = !Window.Visible; if (fresh && Backdrop.Unknown) { var where = Straight; Prove(Task.Run(() => Backdrop.Strip(where))); } if (fresh) Adapt();
            // Never clipped mid-way: the window is already big enough for the whole movement.
            Window.Show(); Glass.Refresh();
            Stage.CenterPoint = new Vector3((Pill.Left + Pill.Right) / 2f, Edge > 0 ? Pill.Bottom : Pill.Top, 0);
            Motion.Move(Stage, Vector3.Zero, 360); Motion.Fade(Stage, 1, 90, Ease.Out); Motion.Zoom(Stage, 1, 360);
            if (Log.Tracing) Log.Trace($"{GetType().Name} set off after {Stopwatch.GetElapsedTime(from).TotalMilliseconds:0.0} ms"); if (fresh) BeforeReveal();
        }

        // Looks at a row of the glass just below its icons, once it has settled, to see whether Windows shows anything through it.
        async void Prove(Task<double[]> look)
        {
            var before = await look; await Task.Delay(550); if (disposed || !Hide.Shown || !Backdrop.Unknown) return;
            var s = Straight; int y = s.Bottom - (int)Px(9); bool open = PanelOpen; RECT next = Next(s), low = new RECT(s.Left, y, s.Right, y + 1); double own = Glass.Own, clear = Glass.Clear;
            var (beside, now) = await Task.Run(() => (open ? null : Backdrop.Strip(next), Backdrop.Strip(low))); if (!disposed && Hide.Shown) Backdrop.Judge(before, beside, now, own, clear);
        }
        public void ProveAgain() { if (Hide.Shown) Prove(Window.Behind(() => disposed ? null : Backdrop.Strip(Straight))); }
        RECT Straight { get { var p = PillOnScreen; int end = p.Height / 2; return new RECT(p.Left + end, p.Top, p.Right - end, p.Bottom); } } // the pill without its round ends
        public void Redraw() { Log.At = "redrawing"; if (!disposed) Repaint(); }

        void Conceal()
        {
            Log.At = "going"; Hover(null); Window.ClickThrough = true;
            Motion.WhenDone(() =>
            {
                Motion.Move(Stage, Away, 280, Ease.In); Motion.Fade(Stage, 0, 260, Ease.In); Motion.Zoom(Stage, .94f, 280, Ease.In);
            },
            // With the window hidden Windows composes nothing for it, so a hidden pill costs no GPU time.
            () => { if (!Hide.Shown) Window.Hide(); });
        }

        // ---- light or dark glass

        double? Ground => strip?.Bright(Whole); // how bright it is behind the pill, if that is known without looking

        bool WantDark()
        {
            if (S.Theme != GlassTheme.Adaptive) return S.Theme == GlassTheme.Dark;
            if (shade < 0) shade = Ground ?? Brightness(Whole);
            // A little stickiness, so mid-tones don't flip back and forth.
            return Look.Dark ? shade < .56 : shade < .48;
        }

        // Looks at what is behind the pill once, just as it appears. While it's up, looks beside it instead.
        public async void Adapt()
        {
            if (S.Theme != GlassTheme.Adaptive || Display == null || PanelOpen) return; // next to an open panel it would only see the panel
            int mine = ++looks; double now;
            if (Ground is double known) now = known; else { var where = Window.Visible ? Next(Whole) : Whole; now = await Task.Run(() => Brightness(where)); if (disposed || mine != looks || PanelOpen) return; }
            shade = now; if (WantDark() == Look.Dark) return;
            // Over a film light and dark take turns all the time. The glass doesn't join in: it stays as it is for a moment, and then looks again.
            if (Hide.Shown && Window.Visible && flipped != 0 && Stopwatch.GetElapsedTime(flipped) is var since && since < Steady) { again ??= Once(Steady - since); return; }
            flipped = Stopwatch.GetTimestamp(); Look.Dark = !Look.Dark; Repaint();
        }
        static readonly TimeSpan Steady = TimeSpan.FromSeconds(1.5); long flipped; DispatcherTimer again;
        DispatcherTimer Once(TimeSpan wait) { var t = new DispatcherTimer { Interval = wait }; t.Tick += (s, e) => { t.Stop(); again = null; if (!disposed && Hide.Shown) Adapt(); }; t.Start(); return t; }

        RECT Next(RECT r) { int h = (int)Px(10), gap = (int)Px(14); return Edge > 0 ? new RECT(r.Left, r.Top - gap - h, r.Right, r.Top - gap) : new RECT(r.Left, r.Bottom + gap, r.Right, r.Bottom + gap + h); }

        internal static double Brightness(RECT r)
        {
            if (r.Width <= 0 || r.Height <= 0) return .5;
            const int W = 16, H = 4; const int SRCCOPY = 0xCC0020, HALFTONE = 4;
            var screen = GetDC(IntPtr.Zero); var dc = CreateCompatibleDC(screen); var bmp = CreateCompatibleBitmap(screen, W, H); var old = SelectObject(dc, bmp);
            SetStretchBltMode(dc, HALFTONE); StretchBlt(dc, 0, 0, W, H, screen, r.Left, r.Top, r.Width, r.Height, SRCCOPY);
            double sum = 0;
            for (int y = 0; y < H; y++) for (int x = 0; x < W; x++) { uint p = GetPixel(dc, x, y); sum += .2126 * (p & 255) + .7152 * (p >> 8 & 255) + .0722 * (p >> 16 & 255); }
            SelectObject(dc, old); DeleteObject(bmp); DeleteDC(dc); ReleaseDC(IntPtr.Zero, screen);
            return sum / (W * H * 255);
        }

        // ---- pointer

        protected virtual bool Hit(POINT p) => PillOnScreen.Contains(p);
        bool over;
        public void PointerMoved(POINT p, int push = 0)
        {
            Log.At = "pointer"; Hide.PointerMoved(p, push * Edge);
            bool now = Hide.Shown && Hit(p);
            if (now != over) { over = now; Window.ClickThrough = !now; if (now) Prepare(); else { Press(false); Hover(null); } }
            if (now) Hover(new POINT { X = p.X - Window.X, Y = p.Y - Window.Y });
            Passing(p); if (blind) Feel();
        }
        // Set while Windows keeps the mouse to itself. See Feeler.
        bool blind; Feeler feeler;
        public bool Blind { set { blind = value; if (blind) Feel(true); else feeler?.Rest(); } }
        void Feel(bool anew = false)
        {
            if (!blind || disposed) return; Log.At = "feeler"; feeler ??= new Feeler(p => PointerMoved(p)); var t = TriggerArea(); var b = Display.Bounds;
            feeler.Place(Hide.Shown ? Window.Handle : IntPtr.Zero, Native.FullScreenOn(Display) ? default : Hide.Shown ? Whole : new RECT(Math.Max(t.Left, b.Left), Math.Max(t.Top, b.Top), Math.Min(t.Right, b.Right), Math.Min(t.Bottom, b.Bottom)), anew); feeler.Asking = Hide.Shown && Hide.Automatic;
        }
        protected virtual void Passing(POINT p) { } // every movement in the places below
        // Where every movement of the pointer counts: near the pill while it is there, at the edge while it isn't. Leaving a place is told once.
        public RECT Watched => Hide.Shown ? KeepArea() : TriggerArea();

        bool OnMessage(uint msg, IntPtr w, IntPtr l)
        {
            if (blind && Feeler.Mouse(Window.Handle, msg)) { if (Native.GetCursorPos(out var p)) PointerMoved(p); return true; }
            switch (msg)
            {
                case 0x201: case 0x203: Aim(l); Press(true); return true;  // left down, double click
                case 0x202: Press(false); Click(1); return true;
                case 0x208: Click(3); return true;                         // middle: another window
                case 0x205: Aim(l); OpenMenu(); return true;
            }
            return false;
        }
        void Aim(IntPtr l) => Hover(new POINT { X = (short)((long)l & 0xFFFF), Y = (short)((long)l >> 16 & 0xFFFF) });

        internal void OpenMenu()
        {
            var menu = Menu(); if (menu == null) return;
            var spot = MenuSpot(); Hide.Hold(true); menus.Open(menu, Dark, new System.Windows.Point(spot.X / Scale, spot.Y / Scale), Edge > 0, () => { if (!disposed) { Hide.Hold(HeldBySettings); Hide.Reconsider(); } });
        }

        // ---- glass panels that belong to a pill

        internal GlassPanel Panel { get; private set; }
        protected bool PanelOpen => Panel?.IsOpen == true;
        // It opens over the middle of the pill, or over the place on the screen "at" tells.
        protected void TogglePanel(string name, Func<System.Windows.FrameworkElement> content, double width, float gap, int? at = null)
        {
            if (PanelOpen && Panel.Showing == name) { Panel.Close(true); return; }
            MakePanel(); Log.At = "panel " + name; var (x, y, behind) = PanelSpot(width, gap, at);
            // More body than the pill, so small text stays easy to read whatever is behind it.
            var look = new GlassLook { Transparency = S.Transparency * .72, Blur = Math.Max(S.Blur, 40), Shadow = S.Shadow, Border = S.Border };
            look.Dark = PanelOpen ? Panel.Dark : S.Theme == GlassTheme.Adaptive ? Behind(behind) < .5 : S.Theme == GlassTheme.Dark;
            Panel.Dark = look.Dark; Hide.Hold(true); Panel.Show(name, content(), look, Display, x, y, Edge > 0, PanelsCentred, width); PanelChanged(); PanelOpened?.Invoke();
        }
        void MakePanel()
        {
            if (Panel != null) return; Log.At = "making a panel"; Panel = new GlassPanel();
            Panel.Closed += () => { if (disposed) return; PanelClosed?.Invoke(); Hide.Hold(HeldBySettings); Hide.Reconsider(); PanelChanged(); };
        }
        (int x, int y, RECT behind) PanelSpot(double width, float gap, int? at = null)
        {
            var p = PillOnScreen; bool up = Edge > 0; int x = at ?? (PanelsCentred ? (p.Left + p.Right) / 2 : p.Right), y = up ? p.Top - (int)gap : p.Bottom + (int)gap, w = (int)Px(width), h = (int)Px(400), l = PanelsCentred ? x - w / 2 : x - w;
            return (x, y, up ? new RECT(l, y - h, l + w, y) : new RECT(l, y, l + w, y + h));
        }

        // The pointer has just come to the pill, and a click often follows. What a panel needs is made ready until then.
        protected virtual (double width, float gap)? PanelsWill => null; Task<double> sight; RECT sighted; long seen;
        void Prepare()
        {
            if (PanelOpen || PanelsWill is not (double width, float gap)) return;
            if (S.Theme == GlassTheme.Adaptive) { var r = sighted = PanelSpot(width, gap).behind; seen = Stopwatch.GetTimestamp(); sight = Task.Run(() => Brightness(r)); }
            if (Panel == null) Window.Later(() => { if (!disposed && over) MakePanel(); });
        }
        double Behind(RECT r) => sight?.IsCompletedSuccessfully == true && sighted.Equals(r) && Stopwatch.GetElapsedTime(seen) < TimeSpan.FromSeconds(3) ? sight.Result : Brightness(r);
        public event Action PanelClosed, PanelOpened;
        // A panel that hasn't been needed for a while is let go; making a new one takes a few hundredths of a second.
        public virtual void Tidy() { if (Panel != null && !Panel.IsOpen) { Panel.Dispose(); Panel = null; } }
        protected virtual void PanelChanged() { }
        protected virtual bool PanelsCentred => true; // under or over the middle of the pill, or in line with its right end

        public bool HeldBySettings { get; private set; }
        public void HoldForSettings(bool on) { HeldBySettings = on; Hide.Hold(on); }

        protected bool Gone => disposed; // late callbacks must not touch a removed pill
        bool disposed;
        public virtual void Dispose() { disposed = true; again?.Stop(); feeler?.Dispose(); strip?.Dispose(); Hide.Stop(); Panel?.Dispose(); Window.Dispose(); }

        // Gives a part a new picture and lets go of the one before.
        protected static void Change(SpriteVisual v, CompositionBrush to) { var old = v.Brush; v.Brush = to; GlassEngine.Free(old); }
        protected static SolidColorBrush Ink(bool dark, double opacity = 1)
        {
            byte v = (byte)(dark ? 255 : 18);
            var b = new SolidColorBrush(Color.FromArgb((byte)(255 * opacity), v, v, (byte)(dark ? 255 : 24))); b.Freeze(); return b;
        }
    }
}
