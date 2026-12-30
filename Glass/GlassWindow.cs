using System;
using System.Collections.Generic;
using System.Numerics;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using System.Windows.Media;
using Windows.UI.Composition.Desktop;
using ContainerVisual = Windows.UI.Composition.ContainerVisual;
using Visual = System.Windows.Media.Visual;

namespace PillDock.Glass
{
    // An ordinary window (it moves, resizes, snaps and minimises like any other) made of the same glass as the dock. The glass is drawn by the
    // compositor into the window itself, and the WPF controls are a see-through child of that same window. So Windows moves both as one thing and
    // they cannot drift apart. Only the soft shadow lies in a second window behind it.
    sealed class GlassWindow : IDisposable
    {
        delegate IntPtr WndProc(IntPtr h, uint msg, IntPtr w, IntPtr l);
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct WNDCLASS { public uint Style; public WndProc Proc; public int ClsExtra, WndExtra; public IntPtr Instance, Icon, Cursor, Background; public string Menu, Name; }
        [StructLayout(LayoutKind.Sequential)] struct WINDOWPOS { public IntPtr Window, After; public int X, Y, W, H; public uint Flags; }
        [StructLayout(LayoutKind.Sequential)] struct BLURBEHIND { public int Flags, Enable; public IntPtr Region; public int Transition; }
        [StructLayout(LayoutKind.Sequential)] struct MINMAX { public POINT Reserved, MaxSize, MaxPosition, MinTrack, MaxTrack; }
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern ushort RegisterClass(ref WNDCLASS c);
        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern IntPtr CreateWindowEx(int ex, string cls, string title, int style, int x, int y, int w, int h, IntPtr parent, IntPtr menu, IntPtr inst, IntPtr param);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr DefWindowProc(IntPtr h, uint msg, IntPtr w, IntPtr l);
        [DllImport("user32.dll")] static extern bool DestroyWindow(IntPtr h);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool SetWindowText(IntPtr h, string s);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr GetModuleHandle(string name);
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int hgt, uint flags);
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);
        [DllImport("user32.dll")] static extern bool ClientToScreen(IntPtr h, ref POINT p);
        [DllImport("user32.dll")] static extern bool GetClientRect(IntPtr h, out RECT r);
        [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr h, int cmd);
        [DllImport("user32.dll")] static extern bool IsZoomed(IntPtr h);
        [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] static extern bool IsWindowArranged(IntPtr h);
        [DllImport("user32.dll")] static extern IntPtr SetFocus(IntPtr h);
        [DllImport("user32.dll")] static extern IntPtr LoadCursor(IntPtr inst, IntPtr name);
        [DllImport("user32.dll")] static extern uint GetDpiForWindow(IntPtr h);
        [DllImport("user32.dll")] static extern int GetSystemMetricsForDpi(int what, uint dpi);
        [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h, uint msg, IntPtr w, IntPtr l);
        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int attr, ref int value, int size);

        [DllImport("dwmapi.dll")] static extern int DwmEnableBlurBehindWindow(IntPtr h, ref BLURBEHIND b);
        [DllImport("gdi32.dll")] static extern IntPtr CreateRectRgn(int l, int t, int r, int b);
        [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr h);

        const string ClassName = "PillDock.Window";
        const int OVERLAPPED = 0x00CF0000, CLIPCHILDREN = 0x02000000, EX_APPWINDOW = 0x40000;
        const uint NOSIZE = 1, NOMOVE = 2, NOZORDER = 4, NOACTIVATE = 0x10, FRAMECHANGED = 0x20;
        const double Corner = 22, ShadowRoom = 40, Grip = 6; const int Spare = 128;

        static readonly Dictionary<IntPtr, GlassWindow> windows = new Dictionary<IntPtr, GlassWindow>();
        static readonly WndProc proc = Route;
        static bool registered;

        // Marks the parts of the content that move the window when dragged.
        public static readonly DependencyProperty HandleProperty = DependencyProperty.RegisterAttached("Handle", typeof(bool), typeof(GlassWindow), new PropertyMetadata(false));
        public static T Drags<T>(T e) where T : DependencyObject { e.SetValue(HandleProperty, true); return e; }

        readonly OverlayWindow behind; readonly GlassCapsule glass; readonly DesktopWindowTarget target; readonly ContainerVisual stage, under; readonly HwndSource source;
        readonly FrameworkElement content; GlassLook look; double scale = 1; bool flat, sizing, gone; int wide, tall;

        public IntPtr Handle { get; }
        public System.Windows.Size Smallest { get; set; } = new System.Windows.Size(560, 380);
        public bool Full => IsZoomed(Handle);
        public double Scale => scale;
        internal GlassCapsule Sheet => glass;
        internal HwndSource Source => source; internal bool Sizing { set => SendMessage(Handle, value ? 0x231u : 0x232u, IntPtr.Zero, IntPtr.Zero); }
        public event Action Closing, Closed, StateChanged;

        // Told about messages of Windows that this class has no use for itself.
        public event Action<uint, IntPtr, IntPtr> Heard;
        public ContainerVisual Stage => stage; // between the glass and the controls there is room for more, such as a film

        // With an owner it is a companion of that window: always in front of it, and not in the dock.
        public GlassWindow(string title, FrameworkElement content, GlassLook look, IntPtr owner = default)
        {
            this.content = content; this.look = look; content.HorizontalAlignment = HorizontalAlignment.Left; content.VerticalAlignment = VerticalAlignment.Top;
            var room = new System.Windows.Controls.Grid(); room.Children.Add(content);
            if (!registered)
            {
                var c = new WNDCLASS { Proc = proc, Name = ClassName, Instance = GetModuleHandle(null), Cursor = LoadCursor(IntPtr.Zero, (IntPtr)32512) };
                RegisterClass(ref c); registered = true;
            }
            behind = new OverlayWindow("PillDock shadow", false);
            // Not EX_NOREDIRECTIONBITMAP, as the pills have: Windows would then leave out the controls, which are a see-through child window.
            Handle = CreateWindowEx(owner == IntPtr.Zero ? EX_APPWINDOW : 0x80, ClassName, title, OVERLAPPED | CLIPCHILDREN, 0, 0, 900, 600, owner, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
            if (Handle == IntPtr.Zero) throw new System.ComponentModel.Win32Exception();
            windows[Handle] = this; scale = GetDpiForWindow(Handle) / 96.0;
            int square = 1, none = unchecked((int)0xFFFFFFFE);
            Pc.SeeThrough(Handle);
            DwmSetWindowAttribute(Handle, 33, ref square, 4); // the corners are ours
            DwmSetWindowAttribute(Handle, 34, ref none, 4);   // and so is the edge

            // Blurs nothing (the area is empty), but from now on Windows shows the parts nobody painted, outside the round corners, as clear instead of black.
            var empty = CreateRectRgn(0, 0, -1, -1); var clear = new BLURBEHIND { Flags = 3, Enable = 1, Region = empty }; DwmEnableBlurBehindWindow(Handle, ref clear); DeleteObject(empty);

            // Glass first, below everything that is a child of this window.
            target = GlassEngine.CreateTarget(Handle, false); stage = GlassEngine.Compositor.CreateContainerVisual(); stage.RelativeSizeAdjustment = Vector2.One; target.Root = stage;
            glass = new GlassCapsule(Corner, true); stage.Children.InsertAtTop(glass.Visual); glass.Apply(600 * scale, scale, look); glass.Resize(new Vector2(900, 600));
            under = GlassEngine.Compositor.CreateContainerVisual(); behind.Root.Children.InsertAtTop(under); under.Children.InsertAtTop(glass.Shadow);

            source = new HwndSource(new HwndSourceParameters("PillDock content") { ParentWindow = Handle, WindowStyle = 0x56000000, ExtendedWindowStyle = 0, UsesPerPixelTransparency = true, TreatAsInputRoot = true, Width = 1, Height = 1 }); // WPF never gives back the first picture it makes for such a window, so that one is as small as can be
            source.CompositionTarget.RenderMode = RenderMode.SoftwareOnly; source.AddHook(Child); source.RootVisual = room;
            SetWindowPos(Handle, IntPtr.Zero, 0, 0, 0, 0, NOSIZE | NOMOVE | NOZORDER | NOACTIVATE | FRAMECHANGED);
        }

        public string Title { set => SetWindowText(Handle, value); }
        public void Place(int x, int y, int w, int h) => SetWindowPos(Handle, IntPtr.Zero, x, y, w, h, NOZORDER | NOACTIVATE);
        public RECT Area { get { GetWindowRect(Handle, out var r); return r; } }

        // "from" is where on the screen it seems to come out of.
        public void Show(bool activate = true, RECT? from = null)
        {
            Fit(); stage.CenterPoint = new Vector3(glass.Visual.Size / 2, 0); stage.Scale = new Vector3(.97f, .97f, 1);
            if (from is RECT f) { var a = Area; stage.CenterPoint = new Vector3(Math.Clamp((f.Left + f.Right) / 2 - a.Left, 0, a.Width), Math.Clamp((f.Top + f.Bottom) / 2 - a.Top, 0, a.Height), 0); stage.Scale = new Vector3(.55f, .55f, 1); } stage.Opacity = 0; under.Opacity = 0;
            ShowWindow(Handle, activate ? 5 : 4); glass.Refresh(); if (activate) { Native.SetForegroundWindow(Handle); SetFocus(source.Handle); }
            Motion.Zoom(stage, 1, 260); Motion.Fade(stage, 1, 140); Motion.Fade(under, 1, 260);
            content.BeginAnimation(UIElement.OpacityProperty, new System.Windows.Media.Animation.DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(150 / Motion.Speed)));
        }
        public void Minimise() => ShowWindow(Handle, 6);
        public void ToggleFull() => ShowWindow(Handle, Full ? 9 : 3);
        public void Close() => SendMessage(Handle, 0x10, IntPtr.Zero, IntPtr.Zero);

        public void Restyle(GlassLook now) { look = now; glass.Restyle(look); }

        // Fits glass and controls to the window as it is.
        void Fit()
        {
            if (gone || IsIconic(Handle)) return;
            GetClientRect(Handle, out var r); if (r.Width <= 0 || r.Height <= 0) return;
            bool now = IsZoomed(Handle) || IsWindowArranged(Handle); // fills the screen or a part of it: straight edges
            if (now != flat) { flat = now; wide = 0; glass.Reshape(flat ? 0 : Corner, look); StateChanged?.Invoke(); }
            Lay(r.Width, r.Height);
        }

        // Lays glass and controls out for a size. While the user pulls at an edge this happens just before the window takes that size, so everything is
        // already there when it does. The child window itself is larger than what is seen of it and rarely changes: resizing it would cut its old
        // picture off before the new one is drawn.
        void Lay(int w, int h)
        {
            if (w == wide && h == tall) return; wide = w; tall = h;
            int rw = (w + Spare - 1) / Spare * Spare, rh = (h + Spare - 1) / Spare * Spare; GetClientRect(source.Handle, out var c);
            if (sizing) { rw = Math.Max(rw, c.Width); rh = Math.Max(rh, c.Height); }
            double dpi = source.CompositionTarget.TransformToDevice.M11; content.Width = w / dpi; content.Height = h / dpi;
            if (rw != c.Width || rh != c.Height) SetWindowPos(source.Handle, IntPtr.Zero, 0, 0, rw, rh, NOZORDER | NOACTIVATE); else { content.UpdateLayout(); DrawNow(); }
            // With straight edges the border lies just outside, where nobody sees it.
            int over = flat ? (int)Math.Ceiling(4 * scale) : 0; glass.Visual.Offset = new Vector3(-over, -over, 0); glass.Resize(new Vector2(w + 2 * over, h + 2 * over));
        }

        // When WPF draws, it first notes where its window is on the screen and at the end puts the picture there. If the window moves in between, the
        // controls end up beside the glass, and stay there. So a drawing that is under way is finished before the window moves; none can start
        // during the move, because that takes this same thread. WPF does the same for its own windows, but offers it to nobody else.
        static readonly Type media = typeof(Visual).Assembly.GetType("System.Windows.Media.MediaContext");
        static readonly MethodInfo context = media?.GetMethod("From", BindingFlags.NonPublic | BindingFlags.Static, new[] { typeof(System.Windows.Threading.Dispatcher) });
        static readonly MethodInfo complete = media?.GetMethod("CompleteRender", BindingFlags.NonPublic | BindingFlags.Instance, Type.EmptyTypes), render = media?.GetMethod("Resize", BindingFlags.NonPublic | BindingFlags.Instance);
        internal static bool CanWait => context != null && complete != null && render != null;
        void FinishDrawing() { if (CanWait && !gone) complete.Invoke(context.Invoke(null, new object[] { source.Dispatcher }), null); }
        void DrawNow() { if (CanWait && !gone) render.Invoke(context.Invoke(null, new object[] { source.Dispatcher }), new object[] { source.CompositionTarget }); FinishDrawing(); }

        internal int Repaired { get; private set; } // stays 0 as long as the above does its work
        void Straighten()
        {
            if (gone) return; GetWindowRect(source.Handle, out var c); var at = new POINT { X = 0, Y = 0 }; ClientToScreen(Handle, ref at);
            if (c.Left != at.X || c.Top != at.Y) { Repaired++; SetWindowPos(source.Handle, IntPtr.Zero, 0, 0, 0, 0, NOSIZE | NOZORDER | NOACTIVATE); }
        }

        void Follow()
        {
            if (gone) return;
            if (flat || IsIconic(Handle) || !IsWindowVisible(Handle)) { behind.Hide(); return; }
            GetWindowRect(Handle, out var r); int room = (int)Math.Round(ShadowRoom * scale);
            under.Offset = new Vector3(room, room, 0); under.Size = new Vector2(r.Width, r.Height); behind.Behind(Handle, r.Left - room, r.Top - room, r.Width + 2 * room, r.Height + 2 * room);
        }

        // Which part of the window is at this point of the screen, in Windows' own numbers. 1 is the content.
        int Part(int x, int y)
        {
            if (gone || PresentationSource.FromVisual(content) == null) return 1;
            GetWindowRect(Handle, out var r);
            if (!IsZoomed(Handle))
            {
                int g = (int)Math.Round(Grip * scale), c = g * 3; bool left = x < r.Left + g, right = x >= r.Right - g, top = y < r.Top + g, bottom = y >= r.Bottom - g;
                bool nearLeft = x < r.Left + c, nearRight = x >= r.Right - c, nearTop = y < r.Top + c, nearBottom = y >= r.Bottom - c; // corners are easier to catch than the thin edge
                if ((left && nearTop) || (top && nearLeft)) return 13; if ((right && nearTop) || (top && nearRight)) return 14;
                if ((left && nearBottom) || (bottom && nearLeft)) return 16; if ((right && nearBottom) || (bottom && nearRight)) return 17;
                if (left) return 10; if (right) return 11; if (top) return 12; if (bottom) return 15;
            }
            var hit = content.InputHitTest(content.PointFromScreen(new System.Windows.Point(x, y))) as DependencyObject;
            for (var e = hit; e != null; e = e is Visual ? VisualTreeHelper.GetParent(e) : LogicalTreeHelper.GetParent(e))
            {
                if (e is ButtonBase || e is TextBoxBase) return 1;
                if ((bool)e.GetValue(HandleProperty)) return 2;
            }
            return 1;
        }
        static int X(IntPtr l) => (short)((long)l & 0xFFFF);
        static int Y(IntPtr l) => (short)(((long)l >> 16) & 0xFFFF);

        // The controls let go of the mouse wherever the window itself should have it.
        IntPtr Child(IntPtr h, int msg, IntPtr w, IntPtr l, ref bool handled)
        {
            if (msg == 0x84 && Part(X(l), Y(l)) != 1) { handled = true; return (IntPtr)(-1); }
            return IntPtr.Zero;
        }

        static IntPtr Route(IntPtr h, uint msg, IntPtr w, IntPtr l)
        {
            if (!windows.TryGetValue(h, out var o)) return DefWindowProc(h, msg, w, l);
            try { return o.Handled(msg, w, l); }
            catch (Exception ex) { Log.Error("window " + msg, ex); return DefWindowProc(h, msg, w, l); } // nothing may be thrown through Windows
        }

        IntPtr Handled(uint msg, IntPtr w, IntPtr l)
        {
            switch (msg)
            {
                case 0x83 when w != IntPtr.Zero: // WM_NCCALCSIZE: no title bar and no frame of Windows' own
                    if (IsZoomed(Handle))
                    {
                        // A maximised window hangs over the edge of the screen by its frame.
                        var r = Marshal.PtrToStructure<RECT>(l); uint dpi = GetDpiForWindow(Handle); int pad = GetSystemMetricsForDpi(92, dpi), fx = GetSystemMetricsForDpi(32, dpi) + pad, fy = GetSystemMetricsForDpi(33, dpi) + pad;
                        Marshal.StructureToPtr(r.Grow(-fx, -fy, -fx, -fy), l, false);
                    }
                    return IntPtr.Zero;
                case 0x84: return (IntPtr)Part(X(l), Y(l));                          // WM_NCHITTEST
                case 0x86: return DefWindowProc(Handle, msg, w, (IntPtr)(-1));       // WM_NCACTIVATE, without painting a title bar
                case 0x14: return (IntPtr)1;                                         // WM_ERASEBKGND
                case 0x24:                                                           // WM_GETMINMAXINFO
                    var m = Marshal.PtrToStructure<MINMAX>(l); m.MinTrack = new POINT { X = (int)(Smallest.Width * scale), Y = (int)(Smallest.Height * scale) }; Marshal.StructureToPtr(m, l, false); return IntPtr.Zero;
                case 0x46:                                                           // WM_WINDOWPOSCHANGING
                    var kept = DefWindowProc(Handle, msg, w, l); var pos = Marshal.PtrToStructure<WINDOWPOS>(l); // Windows has put in the smallest size by now
                    if ((pos.Flags & NOSIZE) == 0 && !IsZoomed(Handle) && !IsIconic(Handle) && IsWindowVisible(Handle) && pos.W >= Smallest.Width * scale && pos.H >= Smallest.Height * scale) Lay(pos.W, pos.H);
                    if ((pos.Flags & NOMOVE) == 0) FinishDrawing(); return kept;
                case 0x231: sizing = true; break;                                    // WM_ENTERSIZEMOVE
                case 0x232: sizing = false; wide = 0; Fit(); break;                  // WM_EXITSIZEMOVE
                case 0x47:                                                           // WM_WINDOWPOSCHANGED
                    var done = DefWindowProc(Handle, msg, w, l); Straighten(); Follow(); return done;
                case 0x05: Fit(); return IntPtr.Zero;                                // WM_SIZE
                case 0x07: SetFocus(source.Handle); return IntPtr.Zero;              // WM_SETFOCUS
                case 0x2E0:                                                          // WM_DPICHANGED
                    var to = Marshal.PtrToStructure<RECT>(l); scale = ((long)w & 0xFFFF) / 96.0; wide = 0; glass.Apply(to.Height, scale, look); SetWindowPos(Handle, IntPtr.Zero, to.Left, to.Top, to.Width, to.Height, NOZORDER | NOACTIVATE); return IntPtr.Zero;
                case 0x10: Closing?.Invoke(); Dispose(); Closed?.Invoke(); return IntPtr.Zero;          // WM_CLOSE
            }
            Heard?.Invoke(msg, w, l); return DefWindowProc(Handle, msg, w, l);
        }

        public void Dispose()
        {
            if (gone) return; gone = true; glass.Drop();
            source.Dispose(); target.Dispose(); behind.Dispose(); windows.Remove(Handle); DestroyWindow(Handle);
        }
    }
}
