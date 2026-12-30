using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Windows.UI.Composition;
using Windows.UI.Composition.Desktop;

namespace PillDock.Glass
{
    // A borderless, never-focused, always-on-top window with no pixels of its own: everything in it
    // is drawn by the Windows compositor, so transparent areas are truly empty.
    class OverlayWindow : IDisposable
    {
        delegate IntPtr WndProc(IntPtr h, uint msg, IntPtr w, IntPtr l);
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct WNDCLASS { public uint Style; public WndProc Proc; public int ClsExtra, WndExtra; public IntPtr Instance, Icon, Cursor, Background; public string Menu, Name; }
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern ushort RegisterClass(ref WNDCLASS c);
        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern IntPtr CreateWindowEx(int ex, string cls, string title, int style, int x, int y, int w, int h, IntPtr parent, IntPtr menu, IntPtr inst, IntPtr param);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr DefWindowProc(IntPtr h, uint msg, IntPtr w, IntPtr l);
        [DllImport("user32.dll")] static extern bool DestroyWindow(IntPtr h);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr GetModuleHandle(string name);
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int hgt, uint flags);
        [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h, int i);
        [DllImport("user32.dll")] static extern int SetWindowLong(IntPtr h, int i, int v);
        [DllImport("user32.dll")] static extern bool SetLayeredWindowAttributes(IntPtr h, uint key, byte alpha, uint flags);
        [DllImport("user32.dll")] static extern IntPtr LoadCursor(IntPtr inst, IntPtr name);
        [DllImport("user32.dll")] static extern IntPtr SetCursor(IntPtr cursor);
        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int attr, ref int value, int size);

        const int WS_POPUP = unchecked((int)0x80000000), GWL_EXSTYLE = -20;
        const int EX_TOPMOST = 0x8, EX_TRANSPARENT = 0x20, EX_TOOLWINDOW = 0x80, EX_LAYERED = 0x80000, EX_NOREDIRECT = 0x200000, EX_NOACTIVATE = 0x8000000;
        const string ClassName = "PillDock.Overlay";

        static readonly Dictionary<IntPtr, OverlayWindow> windows = new Dictionary<IntPtr, OverlayWindow>();
        static readonly WndProc proc = Route;
        static bool registered; static readonly IntPtr arrow = LoadCursor(IntPtr.Zero, (IntPtr)32512);

        readonly DesktopWindowTarget target;
        public IntPtr Handle { get; }
        public ContainerVisual Root { get; }
        public bool Visible { get; private set; }
        public int X { get; private set; }
        public int Y { get; private set; }
        public int Width { get; private set; }
        public int Height { get; private set; }

        // Return true when the message was dealt with.
        public Func<uint, IntPtr, IntPtr, bool> Message;

        public OverlayWindow(string title, bool topmost = true)
        {
            if (!registered)
            {
                var c = new WNDCLASS { Proc = proc, Name = ClassName, Instance = GetModuleHandle(null), Cursor = arrow };
                RegisterClass(ref c); registered = true;
            }
            Handle = CreateWindowEx((topmost ? EX_TOPMOST : 0) | EX_TRANSPARENT | EX_TOOLWINDOW | EX_LAYERED | EX_NOREDIRECT | EX_NOACTIVATE,
                ClassName, title, WS_POPUP, 0, 0, 1, 1, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
            if (Handle == IntPtr.Zero) throw new System.ComponentModel.Win32Exception();
            windows[Handle] = this;
            SetLayeredWindowAttributes(Handle, 0, 255, 2);
            int on = 1;
            Pc.SeeThrough(Handle);
            DwmSetWindowAttribute(Handle, 12, ref on, 4); // stay visible during desktop peek
            target = GlassEngine.CreateTarget(Handle);
            Root = GlassEngine.Compositor.CreateContainerVisual();
            Root.RelativeSizeAdjustment = System.Numerics.Vector2.One;
            target.Root = Root;
        }

        public void SetBounds(int x, int y, int w, int h)
        {
            X = x; Y = y; Width = w; Height = h;
            SetWindowPos(Handle, (IntPtr)(-1), x, y, w, h, 0x10); // topmost, no activate
        }
        // Lies directly behind another window and is shown.
        public void Behind(IntPtr front, int x, int y, int w, int h) { X = x; Y = y; Width = w; Height = h; Visible = true; SetWindowPos(Handle, front, x, y, w, h, 0x10 | 0x40); }
        // What lies behind the window, as if it weren't there: for a moment it is left out of pictures of the screen, though not of the screen.
        [DllImport("user32.dll")] static extern bool SetWindowDisplayAffinity(IntPtr h, uint how);
        public async System.Threading.Tasks.Task<T> Behind<T>(Func<T> look) { if (!SetWindowDisplayAffinity(Handle, 0x11)) return default; try { await System.Threading.Tasks.Task.Delay(80); return look(); } finally { SetWindowDisplayAffinity(Handle, 0); } }
        // For work that can wait until everything that is under way has been dealt with.
        public void Later(Action what) => System.Windows.Threading.Dispatcher.CurrentDispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Background, what);
        public void Show() { Visible = true; SetWindowPos(Handle, (IntPtr)(-1), 0, 0, 0, 0, 0x1 | 0x2 | 0x10 | 0x40); }
        public void Hide() { if (Visible) { Visible = false; SetWindowPos(Handle, IntPtr.Zero, 0, 0, 0, 0, 0x1 | 0x2 | 0x4 | 0x10 | 0x80); } }

        // While click-through, the mouse reaches whatever is behind this window.
        bool clickThrough = true;
        public bool ClickThrough
        {
            get => clickThrough;
            set
            {
                if (clickThrough == value) return;
                clickThrough = value; int ex = GetWindowLong(Handle, GWL_EXSTYLE);
                SetWindowLong(Handle, GWL_EXSTYLE, value ? ex | EX_TRANSPARENT : ex & ~EX_TRANSPARENT);
            }
        }

        static IntPtr Route(IntPtr h, uint msg, IntPtr w, IntPtr l)
        {
            // These come with every movement over a pill, so they are answered without asking Windows for its usual ways.
            if (msg == 0x84) return (IntPtr)1; // WM_NCHITTEST: all of it is the window itself
            if (msg == 0x20) { SetCursor(arrow); return (IntPtr)1; } // WM_SETCURSOR
            if (msg == 0x21) return (IntPtr)3; // WM_MOUSEACTIVATE: take the click, never the focus
            if (windows.TryGetValue(h, out var o) && o.Message != null && o.Message(msg, w, l)) return IntPtr.Zero;
            return DefWindowProc(h, msg, w, l);
        }

        public void Dispose() { windows.Remove(Handle); target.Dispose(); DestroyWindow(Handle); }
    }
}
