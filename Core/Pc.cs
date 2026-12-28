using System;
using System.Runtime.InteropServices;

namespace PillDock
{
    // What kind of PC this is. Windows 10 lacks a few things Windows 11 brought, and on a PC with an ARM processor the version for Intel and AMD also runs,
    // only slower and without a way into Explorer.
    static class Pc
    {
        // The tests can look at the Windows 10 side of things on a newer Windows.
        static readonly bool pretend = Environment.GetEnvironmentVariable("PILLDOCK_AS_WINDOWS10") == "1";
        public static bool Able { get; } = OperatingSystem.IsWindowsVersionAtLeast(10, 0, 19041);
        public static bool Eleven { get; } = OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000) && !pretend;
        public static bool Arm { get; } = RuntimeInformation.OSArchitecture == Architecture.Arm64;
        public static bool WrongKind { get; } = RuntimeInformation.OSArchitecture != RuntimeInformation.ProcessArchitecture;
        // Only Windows 11 draws its taskbar in a way our library understands, and the library has to be of the same kind as Explorer.
        public static bool GlassTaskbar => Eleven && !WrongKind;

        [StructLayout(LayoutKind.Sequential)] struct ACCENT { public int State, Flags, Colour, Animation; }
        [StructLayout(LayoutKind.Sequential)] struct ATTRIBUTE { public int What; public IntPtr Data; public nint Size; }
        [DllImport("user32.dll")] static extern int SetWindowCompositionAttribute(IntPtr h, ref ATTRIBUTE a);
        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int attr, ref int value, int size);

        // Lets a window show the live picture of what is behind it. Windows 11 has a setting for that; Windows 10 only knows the way its own taskbar and Start use.
        public static unsafe void SeeThrough(IntPtr window)
        {
            int on = 1; if (Eleven) { DwmSetWindowAttribute(window, 17, ref on, 4); return; }
            var accent = new ACCENT { State = 5 }; var a = new ATTRIBUTE { What = 19, Data = (IntPtr)(&accent), Size = sizeof(ACCENT) }; SetWindowCompositionAttribute(window, ref a);
        }
    }
}
