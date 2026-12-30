using System;
using System.Runtime.InteropServices;
using System.Windows.Interop;

namespace PillDock
{
    // One hidden window that turns Windows broadcasts into events, so nothing here has to poll.
    sealed class MessageHub : IDisposable
    {
        [DllImport("user32.dll")] static extern bool RegisterShellHookWindow(IntPtr h);
        [DllImport("user32.dll")] static extern bool DeregisterShellHookWindow(IntPtr h);

        readonly HwndSource window; readonly Pointer pointer;
        readonly uint shellHook = Native.RegisterWindowMessage("SHELLHOOK"), taskbarCreated = Native.RegisterWindowMessage("TaskbarCreated"), startAsked = Native.RegisterWindowMessage("PillDock.Start"), iconAsked = Native.RegisterWindowMessage("PillDock.Icon");
        public bool SimulatedOnly { set => pointer.Deaf = value; } // the self-test ignores the real mouse

        public IntPtr Handle => window.Handle;
        public event Action<POINT, int> PointerMoved; // and how far it was pushed on, up or down, against the edge of the screen
        public event Action<bool> Stirred;            // now and then while the mouse is used; true for a button or the wheel
        // Which places want to know of every movement. Asked again whenever something may have changed that.
        public Func<RECT[]> Places; public void Watch() { if (Places != null) pointer.Watch(Places()); }
        public event Action<int, IntPtr> ShellEvent;
        public event Action<string> DriveCame, DriveWent; public event Action ClipboardChanged;
        public event Action<ushort, int> IconAsked; public event Action StartAsked, ExplorerRestarted, DisplaysChanged, WallpaperOrThemeChanged, WokeUp, SessionEnding;

        public MessageHub()
        {
            window = new HwndSource(new HwndSourceParameters("PillDock hub") { WindowStyle = unchecked((int)0x80000000), ExtendedWindowStyle = 0x80, Width = 0, Height = 0 });
            window.AddHook(OnMessage);
            RegisterShellHookWindow(window.Handle);
            pointer = new Pointer((p, push) => { PointerMoved?.Invoke(p, push); Watch(); }, turned => { Watch(); Stirred?.Invoke(turned); });
        }

        IntPtr OnMessage(IntPtr h, int msg, IntPtr w, IntPtr l, ref bool handled)
        {
            switch (msg)
            {

                case 0x7E: DisplaysChanged?.Invoke(); break;                      // WM_DISPLAYCHANGE
                case 0x1A: case 0x31A: WallpaperOrThemeChanged?.Invoke(); break;  // WM_SETTINGCHANGE, WM_THEMECHANGED
                case 0x218: if ((int)w == 0x12 || (int)w == 7) WokeUp?.Invoke(); break; // WM_POWERBROADCAST: resumed
                case 0x31D: ClipboardChanged?.Invoke(); break;                    // WM_CLIPBOARDUPDATE, only when asked for
                case 0x219:                                                       // WM_DEVICECHANGE: a drive with a letter has come or gone
                    if ((int)w is 0x8000 or 0x8004 && l != IntPtr.Zero && Marshal.ReadInt32(l, 4) == 2) { int letters = Marshal.ReadInt32(l, 12); for (int i = 0; i < 26; i++) if ((letters >> i & 1) != 0) ((int)w == 0x8000 ? DriveCame : DriveWent)?.Invoke((char)('A' + i) + @":\"); }
                    break;
                case 0x16: if (w != IntPtr.Zero) SessionEnding?.Invoke(); break;  // WM_ENDSESSION
                default:
                    if (msg == shellHook) ShellEvent?.Invoke((int)w, l);
                    else if (msg == startAsked) StartAsked?.Invoke();
                    else if (msg == iconAsked) IconAsked?.Invoke((ushort)w, (int)l);
                    else if (msg == taskbarCreated) { RegisterShellHookWindow(window.Handle); ExplorerRestarted?.Invoke(); }
                    break;
            }
            return IntPtr.Zero;
        }

        // Same path as real mouse movement; used by the self-test.
        public void Simulate(POINT p, int push = 0) => PointerMoved?.Invoke(p, push);

        public void Dispose() { pointer.Dispose(); DeregisterShellHookWindow(window.Handle); window.Dispose(); }
    }
}
