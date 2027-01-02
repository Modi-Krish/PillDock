using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;

namespace PillDock
{
    [StructLayout(LayoutKind.Sequential)]
    struct POINT { public int X, Y; }

    [StructLayout(LayoutKind.Sequential)]
    struct RECT
    {
        public int Left, Top, Right, Bottom;
        public RECT(int l, int t, int r, int b) { Left = l; Top = t; Right = r; Bottom = b; }
        public int Width => Right - Left;
        public int Height => Bottom - Top;
        public bool Contains(POINT p) => p.X >= Left && p.X < Right && p.Y >= Top && p.Y < Bottom;
        public RECT Grow(int l, int t, int r, int b) => new RECT(Left - l, Top - t, Right + r, Bottom + b);
    }

    // One physical display, in real pixels.
    sealed class Display
    {
        public IntPtr Handle; public RECT Bounds; public double Scale; public bool Primary;

        delegate bool MonitorProc(IntPtr m, IntPtr dc, ref RECT r, IntPtr l);
        [StructLayout(LayoutKind.Sequential)] struct MONITORINFO { public int Size; public RECT Monitor, Work; public int Flags; }
        [DllImport("user32.dll")] static extern bool EnumDisplayMonitors(IntPtr dc, IntPtr clip, MonitorProc cb, IntPtr l);
        [DllImport("user32.dll")] static extern bool GetMonitorInfo(IntPtr m, ref MONITORINFO i);
        [DllImport("shcore.dll")] static extern int GetDpiForMonitor(IntPtr m, int type, out uint x, out uint y);

        // Lets the scaling tests draw at 125-200% without changing the real display settings.
        static readonly string scaleOverride = Environment.GetEnvironmentVariable("PILLDOCK_TEST_SCALE");

        public static List<Display> All()
        {
            var list = new List<Display>();
            EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, (IntPtr m, IntPtr dc, ref RECT r, IntPtr l) =>
            {
                var i = new MONITORINFO { Size = Marshal.SizeOf<MONITORINFO>() };
                if (!GetMonitorInfo(m, ref i)) return true;
                double scale = GetDpiForMonitor(m, 0, out uint dpi, out _) == 0 ? dpi / 96.0 : 1;
                if (double.TryParse(scaleOverride, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double t)) scale = t;
                list.Add(new Display { Handle = m, Bounds = i.Monitor, Scale = scale, Primary = (i.Flags & 1) != 0 });
                return true;
            }, IntPtr.Zero);
            return list;
        }
        // Where the space Windows gives to windows begins or ends right now.
        public int Free(bool top) { var i = new MONITORINFO { Size = Marshal.SizeOf<MONITORINFO>() }; var r = GetMonitorInfo(Handle, ref i) ? i.Work : Bounds; return top ? r.Top : r.Bottom; }
        // Whether this display goes on directly below (or above) another one, so that the pointer passes from one to the other.
        public bool Touches(Display o, bool below) => (below ? Bounds.Top == o.Bounds.Bottom : Bounds.Bottom == o.Bounds.Top) && Bounds.Left < o.Bounds.Right && Bounds.Right > o.Bounds.Left;
        public bool Same(Display o) => o != null && Handle == o.Handle && Scale == o.Scale && Bounds.Equals(o.Bounds);
    }

    static class Native
    {
        [DllImport("user32.dll")] public static extern bool GetCursorPos(out POINT p);
        [DllImport("user32.dll")] public static extern short GetAsyncKeyState(int key);
        [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
        [DllImport("user32.dll")] public static extern void SwitchToThisWindow(IntPtr h, bool altTab);
        [DllImport("user32.dll")] public static extern bool ShowWindowAsync(IntPtr h, int cmd);
        [DllImport("user32.dll")] public static extern bool IsIconic(IntPtr h);
        [DllImport("user32.dll")] public static extern bool IsWindow(IntPtr h);
        [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
        [DllImport("user32.dll")] public static extern int GetWindowLong(IntPtr h, int i);
        [DllImport("user32.dll")] public static extern IntPtr GetWindow(IntPtr h, uint cmd);
        [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
        [DllImport("user32.dll")] public static extern IntPtr GetShellWindow();
        [DllImport("user32.dll")] public static extern IntPtr MonitorFromWindow(IntPtr h, int flags);
        [DllImport("user32.dll")] public static extern bool PostMessage(IntPtr h, uint m, IntPtr w, IntPtr l);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr FindWindow(string cls, string title);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string cls, string title);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern uint RegisterWindowMessage(string name);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr h, StringBuilder s, int n);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder s, int n);
        [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h, int attr, out int val, int size);
        [DllImport("user32.dll")] public static extern int GetSystemMetrics(int what);
        [DllImport("user32.dll")] static extern uint SendInput(uint count, INPUT[] inputs, int size);

        [StructLayout(LayoutKind.Sequential)] struct INPUT { public int Type; public KEYBDINPUT Key; public long Pad; }
        [StructLayout(LayoutKind.Sequential)] struct KEYBDINPUT { public ushort Vk, Scan; public uint Flags, Time; public IntPtr Extra; }

        [DllImport("kernel32.dll")] public static extern IntPtr OpenProcess(uint access, bool inherit, uint pid);
        [DllImport("kernel32.dll")] public static extern bool CloseHandle(IntPtr h);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern bool QueryFullProcessImageName(IntPtr p, int flags, StringBuilder s, ref int size);
        // Where the program of a process lies, or null. "p" is a handle that may at least be asked for that.
        public static string PathOf(IntPtr p) { var s = new StringBuilder(1024); int n = s.Capacity; return QueryFullProcessImageName(p, 0, s, ref n) ? s.ToString() : null; }
        public static string PathOf(uint pid) { var p = OpenProcess(0x1000, false, pid); if (p == IntPtr.Zero) return PathUnasked(pid); try { return PathOf(p); } finally { CloseHandle(p); } }

        [StructLayout(LayoutKind.Sequential)] struct IMAGENAME { public IntPtr Process; public ushort Length, Room; public IntPtr Text; }
        [DllImport("ntdll.dll")] static extern int NtQuerySystemInformation(int what, ref IMAGENAME i, int size, IntPtr needed);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern uint QueryDosDevice(string drive, StringBuilder s, int n);
        // The same for a program that doesn't let us open it, as some with administrator rights don't: Windows tells where it lies without that, only with
        // the name of the disk instead of its letter. Null if there is none.
        public static string PathUnasked(uint pid)
        {
            const int ROOM = 2048; var text = Marshal.AllocHGlobal(ROOM);
            try
            {
                var i = new IMAGENAME { Process = (IntPtr)(long)pid, Room = ROOM, Text = text }; if (NtQuerySystemInformation(88, ref i, Marshal.SizeOf<IMAGENAME>(), IntPtr.Zero) != 0 || i.Length == 0) return null;
                string path = Marshal.PtrToStringUni(text, i.Length / 2); var disk = new StringBuilder(512);
                foreach (var d in Environment.GetLogicalDrives()) { string letter = d.TrimEnd('\\'); if (QueryDosDevice(letter, disk, disk.Capacity) != 0 && path.StartsWith(disk + "\\", StringComparison.OrdinalIgnoreCase)) return letter + path.Substring(disk.Length); }
                return null;
            }
            finally { Marshal.FreeHGlobal(text); }
        }

        [DllImport("advapi32.dll")] static extern bool OpenProcessToken(IntPtr p, uint access, out IntPtr token);
        [DllImport("advapi32.dll")] static extern bool GetTokenInformation(IntPtr token, int what, byte[] data, int size, out int needed);
        [DllImport("kernel32.dll")] static extern IntPtr GetCurrentProcess();
        // How far Windows trusts a process: 0x2000 for ordinary ones, 0x3000 with administrator rights. Not being allowed to ask means it is more than we are.
        static int Rank(IntPtr p)
        {
            if (!OpenProcessToken(p, 8, out var token)) return int.MaxValue;
            try { var b = new byte[64]; if (!GetTokenInformation(token, 25, b, b.Length, out _)) return int.MaxValue; int at = IntPtr.Size == 8 ? 16 : 8; return BitConverter.ToInt32(b, at + 8 + 4 * (b[at + 1] - 1)); } finally { CloseHandle(token); }
        }
        static readonly int mine = Rank(GetCurrentProcess());
        // Whether the window belongs to a program with more rights than PillDock. Windows then keeps what the mouse does from us.
        public static bool Above(IntPtr h)
        {
            GetWindowThreadProcessId(h, out uint pid); if (pid == 0 || pid == Environment.ProcessId) return false; var p = OpenProcess(0x1000, false, pid); if (p == IntPtr.Zero) return true;
            try { return Rank(p) > mine; } finally { CloseHandle(p); }
        }

        public static string Text(IntPtr h) { var s = new StringBuilder(512); GetWindowText(h, s, s.Capacity); return s.ToString(); }
        public static string ClassOf(IntPtr h) { var s = new StringBuilder(256); GetClassName(h, s, s.Capacity); return s.ToString(); }
        public static bool Cloaked(IntPtr h) => DwmGetWindowAttribute(h, 14, out int c, 4) == 0 && c != 0;

        public static void Escape() { var i = new[] { new INPUT { Type = 1, Key = new KEYBDINPUT { Vk = 0x1B } }, new INPUT { Type = 1, Key = new KEYBDINPUT { Vk = 0x1B, Flags = 2 } } }; SendInput(2, i, Marshal.SizeOf<INPUT>()); }

        public static readonly UIntPtr Ours = (UIntPtr)0x50494C4Cu; // marks key presses made here, which our own Windows key handling leaves alone

        // Lets go of the Windows key without Windows opening its Start: 0xE8 is a key no keyboard has.
        public static void ReleaseWin(ushort key)
        {
            var i = Array.ConvertAll(new[] { ((ushort)0xE8, 0u), ((ushort)0xE8, 2u), (key, 3u) }, k => new INPUT { Type = 1, Key = new KEYBDINPUT { Vk = k.Item1, Flags = k.Item2, Extra = (IntPtr)(long)(ulong)Ours } }); SendInput(3, i, Marshal.SizeOf<INPUT>());
        }
        // Windows only lets the program that handled the last input come to the front. An empty mouse event counts.
        public static void MayComeForward() { var i = new[] { new INPUT { Type = 0 } }; SendInput(1, i, Marshal.SizeOf<INPUT>()); }

        static void Send(params (ushort key, ushort scan, uint flags)[] keys) { var i = Array.ConvertAll(keys, k => new INPUT { Type = 1, Key = new KEYBDINPUT { Vk = k.key, Scan = k.scan, Flags = k.flags, Extra = (IntPtr)(long)(ulong)Ours } }); SendInput((uint)i.Length, i, Marshal.SizeOf<INPUT>()); }
        public static void ByHand(params (ushort key, uint flags)[] keys) { var i = Array.ConvertAll(keys, k => new INPUT { Type = 1, Key = new KEYBDINPUT { Vk = k.key, Flags = k.flags } }); SendInput((uint)i.Length, i, Marshal.SizeOf<INPUT>()); } // only for the self-test
        public static void Tap(ushort key) => Send((key, 0, 0), (key, 0, 2));
        public static void Paste() => Send((0x11, 0, 0), (0x56, 0, 0), (0x56, 0, 2), (0x11, 0, 2));
        // Types any characters into whatever has the keyboard, whether or not there are keys for them.
        public static void Type(string text)
        {
            // The two halves of one emoji have to arrive together: both down, then both up.
            var all = new System.Collections.Generic.List<(ushort, ushort, uint)>(); for (int i = 0; i < text.Length; i++) { bool pair = char.IsHighSurrogate(text[i]) && i + 1 < text.Length; var part = pair ? text.Substring(i++, 2) : text[i].ToString(); foreach (uint up in new[] { 4u, 6u }) foreach (char c in part) all.Add((0, c, up)); } Send(all.ToArray());
        }

        // Presses a Windows shortcut, e.g. Win alone, or Win+N. As a hand on the keyboard would: only for the self-test.
        public static void WinKey(ushort with = 0, bool ctrl = false, bool byHand = false)
        {
            const ushort LWIN = 0x5B, CTRL = 0x11;
            var keys = with == 0 ? new[] { (LWIN, 0u), (LWIN, 2u) } : ctrl ? new[] { (LWIN, 0u), (CTRL, 0u), (with, 0u), (with, 2u), (CTRL, 2u), (LWIN, 2u) } : new[] { (LWIN, 0u), (with, 0u), (with, 2u), (LWIN, 2u) };
            var input = Array.ConvertAll(keys, k => new INPUT { Type = 1, Key = new KEYBDINPUT { Vk = k.Item1, Flags = k.Item2, Extra = byHand ? IntPtr.Zero : (IntPtr)(long)(ulong)Ours } });
            SendInput((uint)input.Length, input, Marshal.SizeOf<INPUT>());
        }

        public static bool IsTaskbar(IntPtr h) => ClassOf(h) is "Shell_TrayWnd" or "Shell_SecondaryTrayWnd";

        // A game, video or presentation covering the whole display. Maximized windows keep their caption and don't count.
        public static bool FullScreenOn(Display d)
        {
            var h = GetForegroundWindow();
            if (h == IntPtr.Zero || h == GetShellWindow() || MonitorFromWindow(h, 2) != d.Handle || !GetWindowRect(h, out var r)) return false;
            if (r.Left > d.Bounds.Left || r.Top > d.Bounds.Top || r.Right < d.Bounds.Right || r.Bottom < d.Bounds.Bottom) return false;
            const int GWL_STYLE = -16, WS_CAPTION = 0xC00000, MAXIMIZED = 0x1040000; int style = GetWindowLong(h, GWL_STYLE);
            if ((style & WS_CAPTION) == WS_CAPTION || (style & MAXIMIZED) == MAXIMIZED) return false; // the second is an app that draws its own title bar
            string cls = ClassOf(h);
            // Desktop, Start, search and the like fill the screen without being full-screen apps.
            return cls != "WorkerW" && cls != "Progman" && cls != "Windows.UI.Core.CoreWindow" && cls != "XamlExplorerHostIslandWindow" && cls != "Shell_TrayWnd";
        }
    }
}
