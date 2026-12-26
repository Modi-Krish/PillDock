using System;
using System.Runtime.InteropServices;
using System.Windows.Interop;

namespace PillDock
{
    // One hidden window that turns Windows broadcasts into events, so nothing here has to poll.
    sealed class MessageHub : IDisposable
    {
        [StructLayout(LayoutKind.Sequential)] struct RAWINPUTDEVICE { public ushort Page, Usage; public uint Flags; public IntPtr Target; }
        [DllImport("user32.dll")] static extern bool RegisterRawInputDevices(RAWINPUTDEVICE[] d, uint count, uint size);
        [DllImport("user32.dll")] static extern bool RegisterShellHookWindow(IntPtr h);
        [DllImport("user32.dll")] static extern bool DeregisterShellHookWindow(IntPtr h);

        readonly HwndSource window;
        readonly uint shellHook = Native.RegisterWindowMessage("SHELLHOOK"), taskbarCreated = Native.RegisterWindowMessage("TaskbarCreated"), startAsked = Native.RegisterWindowMessage("PillDock.Start"), iconAsked = Native.RegisterWindowMessage("PillDock.Icon");
        POINT last;
        public bool SimulatedOnly; // the self-test ignores the real mouse

        public IntPtr Handle => window.Handle;
        public event Action<POINT> PointerMoved;
        public event Action<int, IntPtr> ShellEvent;
        public event Action<string> DriveCame, DriveWent; public event Action ClipboardChanged;
        public event Action<ushort, int> IconAsked; public event Action StartAsked, ExplorerRestarted, DisplaysChanged, WallpaperOrThemeChanged, WokeUp, SessionEnding;

        public MessageHub()
        {
            window = new HwndSource(new HwndSourceParameters("PillDock hub") { WindowStyle = unchecked((int)0x80000000), ExtendedWindowStyle = 0x80, Width = 0, Height = 0 });
            window.AddHook(OnMessage);
            // Mouse movement is delivered here without sitting in the input path, so it can't slow the pointer.
            const uint INPUTSINK = 0x100;
            RegisterRawInputDevices(new[] { new RAWINPUTDEVICE { Page = 1, Usage = 2, Flags = INPUTSINK, Target = window.Handle } }, 1, (uint)Marshal.SizeOf<RAWINPUTDEVICE>());
            RegisterShellHookWindow(window.Handle);
        }

        IntPtr OnMessage(IntPtr h, int msg, IntPtr w, IntPtr l, ref bool handled)
        {
            switch (msg)
            {
                case 0xFF: // WM_INPUT
                    if (!SimulatedOnly && Native.GetCursorPos(out var p) && (p.X != last.X || p.Y != last.Y)) { last = p; PointerMoved?.Invoke(p); }
                    break;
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
        public void Simulate(POINT p) => PointerMoved?.Invoke(p);

        public void Dispose() { DeregisterShellHookWindow(window.Handle); window.Dispose(); }
    }
}
