using System;
using System.Runtime.InteropServices;
using System.Threading;

namespace PillDock
{
    // Listens for a few keys that PillDock answers instead of Windows: the Windows key on its own (Start), Win+. (emoji), Win+V (what was copied), Win+I (settings) and
    // Alt+Tab. Everything else is passed on untouched. Other keys are only looked at to tell a shortcut from a single press; nothing is kept.
    sealed class WinKey : IDisposable
    {
        delegate IntPtr Hook(int code, IntPtr w, ref KEY k);
        [StructLayout(LayoutKind.Sequential)] struct KEY { public uint Vk, Scan, Flags, Time; public UIntPtr Extra; }
        [StructLayout(LayoutKind.Sequential)] struct MSG { public IntPtr Window; public uint Message; public IntPtr W, L; public uint Time; public int X, Y, More; }
        [DllImport("user32.dll")] static extern IntPtr SetWindowsHookEx(int kind, Hook proc, IntPtr module, uint thread);
        [DllImport("user32.dll")] static extern bool UnhookWindowsHookEx(IntPtr h);
        [DllImport("user32.dll")] static extern IntPtr CallNextHookEx(IntPtr h, int code, IntPtr w, ref KEY k);
        [DllImport("user32.dll")] static extern int GetMessage(out MSG m, IntPtr h, uint from, uint to);
        [DllImport("user32.dll")] static extern bool PostThreadMessage(uint thread, uint m, IntPtr w, IntPtr l);
        [DllImport("kernel32.dll")] static extern uint GetCurrentThreadId();
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr GetModuleHandle(string name);

        const uint Mask = 0x8001, TAB = 9, SHIFT = 0x10, CTRL = 0x11, ALT = 0x12, ESC = 0x1B, LEFT = 0x25, RIGHT = 0x27, I = 0x49, V = 0x56, LWIN = 0x5B, RWIN = 0x5C, LALT = 0xA4, RALT = 0xA5, SEMICOLON = 0xBA, DOT = 0xBE;
        readonly Action<string> pressed; readonly Hook proc; readonly Thread thread; uint id, eaten; IntPtr hook; bool down, alone, used, switching; readonly ManualResetEventSlim ready = new ManualResetEventSlim();
        public bool Working => hook != IntPtr.Zero;
        public volatile bool Start, Emoji, Copied, Switch, Control; // which of them PillDock answers
        internal static int Brake; // for the tests: letting go of the Windows key is noticed this many milliseconds late

        // Tells "start", "emoji", "clips", "settings", and for Alt+Tab "next", "back", "done" or "cancel". The hook has a thread to itself, so typing never waits for
        // whatever else the app is doing.
        public WinKey(Action<string> pressed)
        {
            this.pressed = pressed; proc = Heard;
            thread = new Thread(() =>
            {
                id = GetCurrentThreadId(); hook = SetWindowsHookEx(13, proc, GetModuleHandle(null), 0); if (hook == IntPtr.Zero) Log.Error("windows key", new System.ComponentModel.Win32Exception()); ready.Set();
                while (GetMessage(out var m, IntPtr.Zero, 0, 0) > 0) if (m.Message == Mask && down) Native.Tap(0xE8);
                if (hook != IntPtr.Zero) UnhookWindowsHookEx(hook); hook = IntPtr.Zero;
            }) { IsBackground = true, Name = "Windows key", Priority = ThreadPriority.AboveNormal };
            thread.Start(); ready.Wait(2000);
        }

        IntPtr Heard(int code, IntPtr w, ref KEY k)
        {
            if (code == 0 && k.Extra != Native.Ours)
            {
                bool press = (int)w is 0x100 or 0x104;
                // Letting go of a key isn't always heard here: not on the lock screen, nor while a program with administrator rights is in front. So before anything
                // is made of it, Windows is asked whether the key is really still held. Without this a plain V would be taken for Win+V from then on.
                if (down && k.Vk is not (LWIN or RWIN) && !Held(LWIN) && !Held(RWIN)) down = alone = used = false;
                if (switching && k.Vk is not (LALT or RALT or ALT) && !Held(ALT)) { switching = false; pressed("cancel"); }
                if (!press && eaten != 0 && k.Vk == eaten) { eaten = 0; return (IntPtr)1; } // the other half of a key that was taken
                if (k.Vk is LWIN or RWIN)
                {
                    if (press)
                    {
                        // After Win+L the release goes to the lock screen and never arrives here, so a key that wasn't held counts as a new press.
                        if (!down || !Held(k.Vk)) { down = true; used = false; alone = !Held(SHIFT) && !Held(CTRL) && !Held(ALT); if (Start && alone) PostThreadMessage(id, Mask, IntPtr.Zero, IntPtr.Zero); }
                    }
                    else if (down)
                    {
                        if (Brake > 0) Thread.Sleep(Brake);
                        bool single = alone && Start, taken = used; down = alone = used = false;
                        // Windows opens its Start when the key comes up with nothing pressed in between, and it knows nothing of a key that was taken. An
                        // unused key in between prevents that. It is also pressed as early as possible, because Windows doesn't wait for this when the PC is busy.
                        if (single || taken) { Native.ReleaseWin((ushort)k.Vk); if (single) pressed("start"); return (IntPtr)1; }
                    }
                }
                else if (press && down)
                {
                    alone = false; bool plain = !Held(SHIFT) && !Held(CTRL) && !Held(ALT);
                    if (plain && (k.Vk == V && Copied || k.Vk == I && Control || k.Vk is DOT or SEMICOLON && Emoji)) { if (eaten != k.Vk) { eaten = k.Vk; used = true; Native.Tap(0xE8); pressed(k.Vk == V ? "clips" : k.Vk == I ? "settings" : "emoji"); } return (IntPtr)1; }
                }
                // Alt+Tab. The program in front has seen Alt go down and will see it come up; the unused key keeps it from opening its menu then.
                else if (k.Vk == TAB && press && Switch && (k.Flags & 0x20) != 0 && !Held(CTRL)) { if (!switching) { switching = true; Native.Tap(0xE8); } eaten = TAB; pressed(Held(SHIFT) ? "back" : "next"); return (IntPtr)1; }
                else if (switching)
                {
                    if (k.Vk is LALT or RALT or ALT) { if (!press) { switching = false; pressed("done"); } }
                    else if (press && k.Vk is ESC or LEFT or RIGHT) { eaten = k.Vk; if (k.Vk == ESC) switching = false; pressed(k.Vk == ESC ? "cancel" : k.Vk == LEFT ? "back" : "next"); return (IntPtr)1; }
                }
            }
            return CallNextHookEx(hook, code, w, ref k);
            static bool Held(uint vk) => Holds(vk);
        }
        internal static Func<uint, bool> Holds = vk => Native.GetAsyncKeyState((int)vk) < 0; // the tests put their own in place, so nobody's keyboard is needed

        public void Dispose() { PostThreadMessage(id, 0x12, IntPtr.Zero, IntPtr.Zero); thread.Join(1000); }
    }
}
