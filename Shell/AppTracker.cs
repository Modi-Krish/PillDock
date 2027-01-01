using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Threading;

namespace PillDock
{
    // An app with at least one open window.
    sealed class OpenApp
    {
        public string Key, Exe, Aumid, Name;
        public readonly List<IntPtr> Windows = new List<IntPtr>(); // most recently used first
        public bool Active, Attention;
        public string IconSource => Aumid != null ? @"shell:AppsFolder\" + Aumid : Exe;
    }

    // Follows open windows through shell notifications, the same source the Windows taskbar uses.
    sealed class AppTracker
    {
        [ComImport, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IPropertyStore { void GetCount(out uint c); void GetAt(uint i, out PROPERTYKEY k); [PreserveSig] int GetValue(ref PROPERTYKEY k, out PROPVARIANT v); }
        [StructLayout(LayoutKind.Sequential)] struct PROPERTYKEY { public Guid Id; public uint Pid; }
        [StructLayout(LayoutKind.Sequential)] struct PROPVARIANT { public ushort Type; ushort a, b, c; public IntPtr Value, Extra; }
        delegate bool EnumProc(IntPtr h, IntPtr l);
        [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc cb, IntPtr l);
        [DllImport("shell32.dll")] static extern int SHGetPropertyStoreForWindow(IntPtr h, ref Guid iid, out IPropertyStore store);
        [DllImport("ole32.dll")] static extern int PropVariantClear(ref PROPVARIANT v);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern int GetApplicationUserModelId(IntPtr p, ref int len, StringBuilder s);

        const int EX_TOOLWINDOW = 0x80, EX_APPWINDOW = 0x40000, EX_NOACTIVATE = 0x8000000;

        readonly DispatcherTimer settle = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(120) };
        readonly List<string> order = new List<string>();
        readonly HashSet<IntPtr> flashing = new HashSet<IntPtr>();
        readonly Dictionary<IntPtr, (uint pid, string exe, string aumid)> known = new Dictionary<IntPtr, (uint, string, string)>();
        static readonly Dictionary<string, string> names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        public List<OpenApp> Apps { get; private set; } = new List<OpenApp>();
        public event Action Changed, ForegroundChanged; public event Action<bool> Stirred; // the last is the mouse being used, see MessageHub

        public AppTracker(MessageHub hub)
        {
            shared = this; hub.Stirred += turned => Stirred?.Invoke(turned);
            settle.Tick += (s, e) => { settle.Stop(); Refresh(); };
            hub.ShellEvent += OnShell;
            hub.ExplorerRestarted += () => settle.Start();
            Refresh();
        }

        void OnShell(int code, IntPtr window)
        {
            switch (code)
            {
                case 1: case 2: case 16: Queue(); break;                               // created, destroyed, replaced
                case 6: if (!known.ContainsKey(window)) Queue(); break;                // a new title only matters for a window that had none; some change it many times a second
                case 0x8006: if (flashing.Add(window)) Queue(); break;                 // flashing for attention
                case 4: case 0x8004: flashing.Remove(window); ForegroundChanged?.Invoke(); Queue(); break; // activated
                case 53: case 54: ForegroundChanged?.Invoke(); break;                  // full screen entered, left
            }
        }
        void Queue() { if (!settle.IsEnabled) settle.Start(); }

        public void Refresh()
        {
            var apps = new Dictionary<string, OpenApp>(StringComparer.OrdinalIgnoreCase);
            var front = Native.GetForegroundWindow(); var seen = new HashSet<IntPtr>();
            EnumWindows((h, l) =>
            {
                if (!BelongsOnTaskbar(h)) return true;
                var (_, exe, aumid) = Identify(h); seen.Add(h);
                if (exe == null && aumid == null) return true;
                string key = aumid ?? Path.GetFileName(exe);
                if (!apps.TryGetValue(key, out var app)) apps[key] = app = new OpenApp { Key = key, Exe = exe, Aumid = aumid };
                app.Windows.Add(h);
                app.Active |= h == front; app.Attention |= h != front && flashing.Contains(h);
                return true;
            }, IntPtr.Zero);
            foreach (var gone in known.Keys.Where(h => !seen.Contains(h)).ToList()) { known.Remove(gone); flashing.Remove(gone); }

            order.RemoveAll(k => !apps.ContainsKey(k));
            order.AddRange(apps.Keys.Where(k => !order.Contains(k, StringComparer.OrdinalIgnoreCase)));
            var next = order.Select(k => apps[k]).ToList();
            foreach (var a in next) a.Name = NameOf(a);
            bool same = next.Count == Apps.Count && next.Zip(Apps, (a, b) => a.Key == b.Key && a.Active == b.Active && a.Attention == b.Attention && a.Windows.Count == b.Windows.Count).All(x => x);
            Apps = next;
            if (!same) Changed?.Invoke();
        }

        // Every window Alt+Tab offers, the one used last first.
        public static List<(IntPtr window, string icon)> InOrder()
        {
            var list = new List<(IntPtr, string)>(); var me = shared; if (me == null) return list; EnumWindows((h, l) => { if (Only != 0) { Native.GetWindowThreadProcessId(h, out uint owner); if (owner != Only) return true; } if (BelongsOnTaskbar(h)) { var (_, exe, aumid) = me.Identify(h); if (exe != null || aumid != null) list.Add((h, aumid != null ? @"shell:AppsFolder\" + aumid : exe)); } return true; }, IntPtr.Zero); return list;
        }
        internal static uint Only; // the self-test never shows the user's own windows
        static AppTracker shared; public static bool InFront(IntPtr h) { var f = Native.GetForegroundWindow(); return f == h || Native.GetWindow(f, 4) == h; }

        static bool BelongsOnTaskbar(IntPtr h)
        {
            if (!Native.IsWindowVisible(h) || h == Native.GetShellWindow()) return false;
            int ex = Native.GetWindowLong(h, -20); bool forced = (ex & EX_APPWINDOW) != 0;
            if (!forced && ((ex & (EX_TOOLWINDOW | EX_NOACTIVATE)) != 0 || Native.GetWindow(h, 4) != IntPtr.Zero)) return false;
            return !Native.Cloaked(h) && Native.Text(h).Length > 0;
        }

        (uint pid, string exe, string aumid) Identify(IntPtr h)
        {
            Native.GetWindowThreadProcessId(h, out uint pid);
            if (known.TryGetValue(h, out var k) && k.pid == pid) return k;
            string exe = null, aumid = null;
            var p = Native.OpenProcess(0x1000, false, pid);
            if (p != IntPtr.Zero)
            {
                exe = Native.PathOf(p); var s = new StringBuilder(1024); int n = s.Capacity;
                if (GetApplicationUserModelId(p, ref n, s) == 0) aumid = s.ToString();
                Native.CloseHandle(p);
            }
            exe ??= Native.PathUnasked(pid); // without a name it would be missing in the dock and in Alt+Tab
            // Store apps are drawn inside a shared frame process; the real app is named on the window.
            if (string.Equals(Path.GetFileName(exe), "ApplicationFrameHost.exe", StringComparison.OrdinalIgnoreCase)) { exe = null; aumid = WindowAumid(h); }
            // Windows of PillDock Files belong to the folder icon, wherever that opens them.
            if (pid != Environment.ProcessId && string.Equals(exe, Environment.ProcessPath, StringComparison.OrdinalIgnoreCase)) exe = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe");
            var id = (pid, exe, aumid);
            if (exe != null || aumid != null) known[h] = id;
            return id;
        }

        static string WindowAumid(IntPtr h)
        {
            var iid = typeof(IPropertyStore).GUID;
            if (SHGetPropertyStoreForWindow(h, ref iid, out var store) != 0) return null;
            try
            {
                var key = new PROPERTYKEY { Id = new Guid("9F4C2855-9F79-4B39-A8D0-E1D42DE1D5F3"), Pid = 5 };
                if (store.GetValue(ref key, out var v) != 0) return null;
                string s = v.Type == 31 ? Marshal.PtrToStringUni(v.Value) : null; PropVariantClear(ref v); return s;
            }
            finally { Marshal.ReleaseComObject(store); }
        }

        static string NameOf(OpenApp a)
        {
            if (names.TryGetValue(a.Key, out var n)) return n;
            n = a.Aumid != null ? Icons.DisplayName(a.IconSource) : null;
            if (n == null && a.Exe != null)
            {
                try { n = FileVersionInfo.GetVersionInfo(a.Exe).FileDescription; } catch (IOException) { }
                if (string.IsNullOrWhiteSpace(n)) n = Path.GetFileNameWithoutExtension(a.Exe);
            }
            return names[a.Key] = n ?? a.Key;
        }

        // Click behaviour of the Windows taskbar: bring forward, minimize when already in front, step through several.
        public static void Toggle(OpenApp app)
        {
            var live = app.Windows.Where(Native.IsWindow).ToList();
            if (live.Count == 0) return;
            var front = Native.GetForegroundWindow(); int at = live.IndexOf(front);
            if (at >= 0 && live.Count == 1) Native.ShowWindowAsync(front, 6);
            else Activate(at >= 0 ? live[live.Count - 1] : live[0]);
        }
        // The app window on top of the others, or the desktop.
        public static IntPtr Topmost() { IntPtr top = IntPtr.Zero; EnumWindows((h, l) => { if (!BelongsOnTaskbar(h) || Native.IsIconic(h)) return true; top = h; return false; }, IntPtr.Zero); return top == IntPtr.Zero ? Native.GetShellWindow() : top; }
        public static void Activate(IntPtr h)
        {
            bool away = Native.IsIconic(h); if (!Native.Above(h)) { if (away) Native.ShowWindowAsync(h, 9); Native.SetForegroundWindow(h); return; }
            // Windows doesn't let us restore a minimised window of a program with administrator rights. The Task Manager only ever runs once and brings its
            // own window back when it is started again; for the others there is what Alt+Tab of Windows does.
            if (!away && Native.SetForegroundWindow(h)) return;
            if (Native.ClassOf(h) == "TaskManagerWindow") TaskManager(); else Native.SwitchToThisWindow(h, true);
        }
        // Opens the Task Manager, or brings it to the front if it is already open.
        public static void TaskManager() => Overlays.Parts.Open(Path.Combine(Environment.SystemDirectory, "Taskmgr.exe"));
        public static void Close(IntPtr h) => Native.PostMessage(h, 0x10, IntPtr.Zero, IntPtr.Zero);
    }
}
