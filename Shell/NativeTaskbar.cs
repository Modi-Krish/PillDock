using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Threading;

namespace PillDock
{
    // Steps the real taskbar aside while the glass dock replaces it. It keeps running underneath, so Win-key
    // shortcuts still work. What it was like before is written to disk first, so it can always be put back.
    static class NativeTaskbar
    {
        [StructLayout(LayoutKind.Sequential)] struct APPBARDATA { public int Size; public IntPtr Window; public uint Callback, Edge; public RECT Rect; public IntPtr Param; }
        [DllImport("shell32.dll")] static extern IntPtr SHAppBarMessage(uint msg, ref APPBARDATA d);
        [DllImport("user32.dll")] static extern int SetWindowRgn(IntPtr h, IntPtr rgn, bool redraw);
        [DllImport("gdi32.dll")] static extern IntPtr CreateRectRgn(int l, int t, int r, int b);

        const uint ABM_NEW = 0, ABM_REMOVE = 1, ABM_SETPOS = 3, ABM_GETSTATE = 4, ABM_SETSTATE = 10;
        const int AUTOHIDE = 1;
        static readonly string Marker = Store.File("taskbar.state");

        public static bool TakenOver => File.Exists(Marker);

        // Switching auto-hide takes Explorer about a second, and Windows holds up every program on the desktop meanwhile.
        // So it is only switched when it has to be, and all of this happens in order, off the UI thread.
        static readonly object changing = new object(); static Task queue = Task.CompletedTask; static volatile bool away;
        static void Later(Action work) { lock (changing) queue = queue.ContinueWith(t => { try { work(); } catch (Exception ex) { Log.Error("taskbar", ex); } }, TaskScheduler.Default); }

        public static bool Settled => queue.IsCompleted;

        // ---- space of our own: Windows keeps maximised and snapped windows out of it, as it does for its own taskbar

        static readonly Dictionary<IntPtr, RECT> held = new Dictionary<IntPtr, RECT>();
        public static void Reserve(IntPtr window, RECT area, bool top, uint message) => Later(() =>
        {
            var d = Data(); d.Window = window; d.Callback = message; SHAppBarMessage(ABM_NEW, ref d); // refused if it is known already, which is fine
            d.Edge = top ? 1u : 3u; d.Rect = area; SHAppBarMessage(ABM_SETPOS, ref d); held[window] = area;
        });
        public static void Free(IntPtr window) => Later(() => Release(window));
        static void Release(IntPtr window) { if (!held.Remove(window)) return; var d = Data(); d.Window = window; SHAppBarMessage(ABM_REMOVE, ref d); }
        // Before the app ends in any way that isn't the usual one.
        public static void FreeAll(bool wait) { Later(() => { foreach (var h in new List<IntPtr>(held.Keys)) Release(h); }); if (wait) queue.Wait(3000); }

        // Safe to call often; only the first call changes anything.
        public static void TakeOver()
        {
            bool first = !away; away = true; Watch();
            if (!first) { KeepAway(); return; }
            Later(() =>
            {
                if (!away) return;
                // A marker left by a crash already holds the true original state.
                if (!File.Exists(Marker)) File.WriteAllText(Marker, State().ToString());
                Empty(); int state = State(); if ((state & AUTOHIDE) != 0) return;
                SetState(state | AUTOHIDE); // frees the space the taskbar reserves
            });
        }

        // "wait" is for when the app is about to end.
        public static void Restore(bool wait = false)
        {
            away = false; Unwatch();
            Later(() =>
            {
                if (away || !File.Exists(Marker)) return;
                lock (region) foreach (var h in Bars()) SetWindowRgn(h, IntPtr.Zero, true);
                if (int.TryParse(File.ReadAllText(Marker), out int original) && original != State()) SetState(original);
                File.Delete(Marker);
            });
            if (wait) queue.Wait(5000);
        }

        // ---- with our glass on it: whether it hides is then our setting, and what it was before comes back afterwards

        static readonly string Before = Store.File("taskbar.hide");
        public static bool Changed => TakenOver || File.Exists(Before);
        public static void Hide(bool on) => Later(() =>
        {
            int now = State(), want = on ? now | AUTOHIDE : now & ~AUTOHIDE; if (now == want) return; // nothing to change, nothing to remember
            if (!File.Exists(Before)) File.WriteAllText(Before, now.ToString()); Insist(want);
        });
        // A busy Explorer can let a request go by, so it is asked again until it has taken it.
        static void Insist(int want) { for (int i = 0; i < 5; i++) { SetState(want); Thread.Sleep(150); if (State() == want) return; } Log.Error("taskbar", new InvalidOperationException($"Windows kept its auto-hide at {State()} instead of {want}")); }
        public static void GiveBack() => Later(() => { if (!File.Exists(Before)) return; if (int.TryParse(File.ReadAllText(Before), out int was) && was != State()) Insist(was); File.Delete(Before); });

        // Emptying the bar makes it invisible and unclickable at once. Even this can wait on a busy Explorer.
        static readonly object region = new object(); static int emptying;
        static void Empty()
        {
            const int EMPTY = 1;
            lock (region) if (away) foreach (var h in Bars()) if (GetWindowRgnBox(h, out _) != EMPTY) { SetWindowRgn(h, CreateRectRgn(0, 0, 0, 0), true); Interlocked.Increment(ref fixes); }
        }
        static void EmptySoon() { if (Interlocked.Exchange(ref emptying, 1) == 0) Task.Run(() => { try { Empty(); } finally { emptying = 0; } }); }

        // Runs on the UI thread once Explorer has dealt with everything asked so far.
        public static void WhenSettled(Action then) { var ui = Dispatcher.CurrentDispatcher; Later(() => ui.BeginInvoke(then)); }

        // ---- keeping it away

        // Windows brings the taskbar back on its own at times: when auto-hide is switched off in Settings, after some
        // theme or display changes, or when Explorer redraws it. It announces every such move, so nothing has to poll.
        delegate void WinEvent(IntPtr hook, uint what, IntPtr window, int obj, int child, uint thread, uint time);
        [DllImport("user32.dll")] static extern IntPtr SetWinEventHook(uint min, uint max, IntPtr module, WinEvent proc, uint pid, uint thread, uint flags);
        [DllImport("user32.dll")] static extern bool UnhookWinEvent(IntPtr hook);
        [DllImport("user32.dll")] static extern int GetWindowRgnBox(IntPtr h, out RECT r);

        static readonly WinEvent moved = (hook, what, window, obj, child, thread, time) => { if (obj == 0 && bars.Contains(window)) Disturbed(); };
        static readonly HashSet<IntPtr> bars = new HashSet<IntPtr>();
        static IntPtr watch; static uint watched; static DispatcherTimer settle; static DateTime since, last; static int fixes;

        static void Watch()
        {
            bars.Clear(); foreach (var h in Bars()) bars.Add(h);
            var main = Native.FindWindow("Shell_TrayWnd", null); uint thread = main == IntPtr.Zero ? 0 : Native.GetWindowThreadProcessId(main, out _);
            if (thread == watched && watch != IntPtr.Zero) return;
            Unwatch(); if (thread == 0) return; // Explorer is restarting; its return is announced separately
            const uint SHOW = 0x8002, LOCATIONCHANGE = 0x800B; Native.GetWindowThreadProcessId(main, out uint pid);
            foreach (var h in Bars()) bars.Add(h);
            watch = SetWinEventHook(SHOW, LOCATIONCHANGE, IntPtr.Zero, moved, pid, thread, 0); watched = thread;
            if (settle == null) { settle = new DispatcherTimer(DispatcherPriority.Send); settle.Tick += (s, e) => { KeepAway(); if (DateTime.UtcNow - last > TimeSpan.FromSeconds(2)) settle.Stop(); else Pace(); }; }
        }
        static void Unwatch() { if (watch != IntPtr.Zero) UnhookWinEvent(watch); watch = IntPtr.Zero; watched = 0; bars.Clear(); settle?.Stop(); }

        // Reacts at once, then keeps an eye on it for two seconds, because Explorer often finishes a moment later.
        public static void Disturbed()
        {
            if (watch == IntPtr.Zero) return;
            if (DateTime.UtcNow - since > TimeSpan.FromSeconds(10)) { since = DateTime.UtcNow; fixes = 0; }
            last = DateTime.UtcNow; if (fixes < 30) KeepAway();
            Pace(); settle.Start();
        }

        // If something keeps fighting back, step back rather than race it.
        static void Pace() => settle.Interval = TimeSpan.FromMilliseconds(fixes < 30 ? 15 : 500);

        static volatile bool asking; static DateTime asked;

        static void KeepAway()
        {
            if (!away || !File.Exists(Marker)) return; // the first takeover is still on its way
            EmptySoon(); // out of sight first, whatever else has to happen
            if (asking || DateTime.UtcNow - asked < TimeSpan.FromMilliseconds(200)) return;
            asking = true; asked = DateTime.UtcNow;
            Later(() =>
            {
                try
                {
                    int state; if (!away || ((state = State()) & AUTOHIDE) != 0) return;
                    // Switched off while the dock was running: that is the user's newest choice, so it is what comes back later.
                    File.WriteAllText(Marker, state.ToString()); SetState(state | AUTOHIDE);
                }
                finally { asking = false; }
            });
        }

        internal static IEnumerable<IntPtr> Bars()
        {
            var main = Native.FindWindow("Shell_TrayWnd", null);
            if (main != IntPtr.Zero) yield return main;
            for (var h = IntPtr.Zero; (h = Native.FindWindowEx(IntPtr.Zero, h, "Shell_SecondaryTrayWnd", null)) != IntPtr.Zero;) yield return h;
        }

        static int State() { var d = Data(); return (int)SHAppBarMessage(ABM_GETSTATE, ref d); }
        static void SetState(int s) { var d = Data(); d.Window = Native.FindWindow("Shell_TrayWnd", null); d.Param = (IntPtr)s; SHAppBarMessage(ABM_SETSTATE, ref d); }
        static APPBARDATA Data() => new APPBARDATA { Size = Marshal.SizeOf<APPBARDATA>() };
    }
}
