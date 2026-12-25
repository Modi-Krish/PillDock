using System;
using System.Runtime.InteropServices;
using System.Threading;

namespace PillDock
{
    // Lets a press of the Windows key on its own open the glass Start instead of the Windows one. Shortcuts such as Win+E or Win+L are
    // passed on untouched. Which other keys are pressed is only used to tell a shortcut from a single press; nothing is kept.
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

        const uint LWIN = 0x5B, RWIN = 0x5C, SHIFT = 0x10, CTRL = 0x11, ALT = 0x12;
        readonly Action pressed; readonly Hook proc; readonly Thread thread; uint id; IntPtr hook; bool down, alone; readonly ManualResetEventSlim ready = new ManualResetEventSlim();
        public bool Working => hook != IntPtr.Zero;

        // The hook has a thread to itself, so typing never waits for whatever else the app is doing.
        public WinKey(Action pressed)
        {
            this.pressed = pressed; proc = Heard;
            thread = new Thread(() =>
            {
                id = GetCurrentThreadId(); hook = SetWindowsHookEx(13, proc, GetModuleHandle(null), 0); if (hook == IntPtr.Zero) Log.Error("windows key", new System.ComponentModel.Win32Exception()); ready.Set();
                while (GetMessage(out _, IntPtr.Zero, 0, 0) > 0) { }
                if (hook != IntPtr.Zero) UnhookWindowsHookEx(hook); hook = IntPtr.Zero;
            }) { IsBackground = true, Name = "Windows key", Priority = ThreadPriority.AboveNormal };
            thread.Start(); ready.Wait(2000);
        }

        IntPtr Heard(int code, IntPtr w, ref KEY k)
        {
            if (code == 0 && k.Extra != Native.Ours)
            {
                bool press = (int)w is 0x100 or 0x104;
                if (k.Vk is LWIN or RWIN)
                {
                    if (press)
                    {
                        // After Win+L the release goes to the lock screen and never arrives here, so a key that wasn't held counts as a new press.
                        if (!down || Native.GetAsyncKeyState((int)k.Vk) >= 0) { down = true; alone = !Held(SHIFT) && !Held(CTRL) && !Held(ALT); }
                    }
                    else if (down)
                    {
                        bool single = alone; down = alone = false;
                        if (single)
                        {
                            // Windows opens its Start when the key comes up with nothing pressed in between. An unused key in between prevents that.
                            Native.ReleaseWin((ushort)k.Vk); pressed(); return (IntPtr)1;
                        }
                    }
                }
                else if (press && down) alone = false;
            }
            return CallNextHookEx(hook, code, w, ref k);
            static bool Held(uint vk) => Native.GetAsyncKeyState((int)vk) < 0;
        }

        public void Dispose() { PostThreadMessage(id, 0x12, IntPtr.Zero, IntPtr.Zero); thread.Join(1000); }
    }
}
