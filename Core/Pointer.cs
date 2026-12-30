using System;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Threading;

namespace PillDock
{
    // Follows the mouse on a small thread of its own. A mouse reports up to a thousand movements a second, wherever it is, and nearly all of them are none of
    // our business: only those in the places that matter right now, and the one that leaves them, reach the rest of the app, and no more often than a screen
    // can show. It listens beside the way input takes, so it can't slow the pointer.
    sealed class Pointer : IDisposable
    {
        [StructLayout(LayoutKind.Sequential)] struct RAWINPUTDEVICE { public ushort Page, Usage; public uint Flags; public IntPtr Target; }
        [StructLayout(LayoutKind.Sequential)] struct RAWMOUSE { public uint Type, Size; public IntPtr Device, W; public ushort Flags, Pad, Buttons, Data; public uint Raw; public int X, Y; public uint Extra; }
        [StructLayout(LayoutKind.Sequential)] struct MSG { public IntPtr Window; public uint Message; public IntPtr W, L; public uint Time; public int X, Y, More; }
        [DllImport("user32.dll", SetLastError = true)] static extern bool RegisterRawInputDevices(RAWINPUTDEVICE[] d, uint count, uint size);
        [DllImport("user32.dll")] static extern uint GetRawInputData(IntPtr input, uint what, out RAWMOUSE data, ref uint size, uint header);
        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern IntPtr CreateWindowEx(int ex, string cls, string title, int style, int x, int y, int w, int h, IntPtr parent, IntPtr menu, IntPtr inst, IntPtr param);
        [DllImport("user32.dll")] static extern bool DestroyWindow(IntPtr h);
        [DllImport("user32.dll")] static extern bool PeekMessage(out MSG m, IntPtr h, uint from, uint to, uint remove);
        [DllImport("user32.dll")] static extern IntPtr DispatchMessage(ref MSG m);
        [DllImport("user32.dll")] static extern bool WaitMessage(); [DllImport("user32.dll")] static extern uint MsgWaitForMultipleObjectsEx(uint count, IntPtr handles, uint ms, uint wake, uint flags);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr CreateWaitableTimerEx(IntPtr attributes, string name, uint flags, uint access);
        [DllImport("kernel32.dll")] static extern bool SetWaitableTimer(IntPtr timer, ref long due, int period, IntPtr done, IntPtr arg, bool resume);
        [DllImport("kernel32.dll")] static extern uint WaitForSingleObject(IntPtr h, uint ms);
        [DllImport("user32.dll")] static extern bool PostThreadMessage(uint thread, uint m, IntPtr w, IntPtr l);
        [DllImport("kernel32.dll")] static extern uint GetCurrentThreadId();

        // It is awake for the first movement at once and then gathers what comes, for these many milliseconds: near a place that matters, elsewhere, and
        // between two signs of life. A thousand separate wake-ups a second would cost far more than what there is to do.
        const uint INPUT = 0xFF, QUIT = 0x12, NONE = 0xFFFFFFFF; const int Near = 4, Elsewhere = 8, Calm = 250;
        readonly Dispatcher ui = Dispatcher.CurrentDispatcher; readonly Thread thread; readonly ManualResetEventSlim ready = new ManualResetEventSlim(); readonly Action<POINT, int> moved; readonly Action<bool> stirred;
        volatile RECT[] zones = Array.Empty<RECT>(); int pushed; volatile bool underway; uint id;
        public bool Deaf; // the self-test ignores the real mouse
        public static bool Holds(RECT[] all, POINT p) { foreach (var r in all) if (r.Contains(p)) return true; return false; }

        // "moved" gets the place and how far the mouse was pushed on, up or down, while the edge of the screen held the pointer back. "stirred" comes now and
        // then while the mouse is used at all; true means a button or the wheel. Both are called on the thread this is made on.
        public Pointer(Action<POINT, int> moved, Action<bool> stirred)
        {
            this.moved = moved; this.stirred = stirred;
            thread = new Thread(Run) { IsBackground = true, Name = "Pointer", Priority = ThreadPriority.AboveNormal }; thread.Start(); ready.Wait(2000);
        }

        // The places in which every movement counts.
        public void Watch(RECT[] places) => zones = places;

        void Run()
        {
            id = GetCurrentThreadId(); const int MESSAGE_ONLY = -3; const uint INPUTSINK = 0x100;
            var window = CreateWindowEx(0, "Static", "PillDock pointer", 0, 0, 0, 0, 0, (IntPtr)MESSAGE_ONLY, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
            if (!RegisterRawInputDevices(new[] { new RAWINPUTDEVICE { Page = 1, Usage = 2, Flags = INPUTSINK, Target = window } }, 1, (uint)Marshal.SizeOf<RAWINPUTDEVICE>())) Log.Error("pointer", new System.ComponentModel.Win32Exception());
            // The finer timer came with a later Windows 10; without it a pause may last up to 16 ms.
            var timer = CreateWaitableTimerEx(IntPtr.Zero, null, 2, 0x1F0003); if (timer == IntPtr.Zero) timer = CreateWaitableTimerEx(IntPtr.Zero, null, 0, 0x1F0003); void Pause(int ms) { long due = -10000L * ms; if (SetWaitableTimer(timer, ref due, 0, IntPtr.Zero, IntPtr.Zero, false)) WaitForSingleObject(timer, 100); else Thread.Sleep(ms); }
            ready.Set(); var last = new POINT { X = int.MinValue }; bool inside = false, news = false, due = false; long sign = 0, pressed = 0; Action tell = Tell, used = () => stirred(true), alive = () => stirred(false);
            while (true)
            {
                bool heard = false, turned = false; int down = 0;
                while (PeekMessage(out var m, IntPtr.Zero, 0, 0, 1))
                {
                    if (m.Message == QUIT) { DestroyWindow(window); Native.CloseHandle(timer); return; } if (m.Message != INPUT) { DispatchMessage(ref m); continue; }
                    uint size = (uint)Marshal.SizeOf<RAWMOUSE>(); if (GetRawInputData(m.L, 0x10000003, out var r, ref size, 24) == NONE) continue; heard = true;
                    if ((r.Flags & 1) == 0) down += r.Y; if ((r.Buttons & (0x400 | 0x2 | 0x8)) != 0) turned = true; // wheel, left up, right up
                }
                long now = Environment.TickCount64;
                if ((heard || due) && !Deaf && Native.GetCursorPos(out var p))
                {
                    bool went = p.X != last.X || p.Y != last.Y; int held = p.Y == last.Y ? down : 0; last = p; if (due && !went) { due = false; continue; } due = false;
                    bool here = Holds(zones, p); if ((here || inside) && (went || held != 0)) { if (held != 0) Interlocked.Add(ref pushed, held); news = true; } inside = here;
                    if (turned ? now - pressed >= 60 : now >= sign) { sign = now + Calm; if (turned) pressed = now; ui.BeginInvoke(DispatcherPriority.Normal, turned ? used : alive); }
                }
                if (news && !underway) { news = false; underway = true; ui.BeginInvoke(DispatcherPriority.Normal, tell); }
                // A program can put the pointer elsewhere without any movement of the mouse. So while it is in a place that matters, one look a second makes sure.
                if (heard || news) Pause(inside ? Near : Elsewhere); else if (!inside) WaitMessage(); else due = MsgWaitForMultipleObjectsEx(0, IntPtr.Zero, 1000, 0x4FF, 0) == 0x102;
            }
        }
        // Where the pointer is by now, which may be further than when this was sent.
        void Tell() { underway = false; int push = Interlocked.Exchange(ref pushed, 0); if (!Deaf && Native.GetCursorPos(out var p)) moved(p, push); }

        public void Dispose() { if (id != 0) { PostThreadMessage(id, QUIT, IntPtr.Zero, IntPtr.Zero); thread.Join(1000); } }
    }
}
