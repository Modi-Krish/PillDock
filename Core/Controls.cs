using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace PillDock
{
    // Brightness of the built-in display, through the same driver call the brightness keys use.
    static class Brightness
    {
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern SafeFileHandle CreateFile(string name, uint access, uint share, IntPtr sec, uint mode, uint flags, IntPtr template);
        [DllImport("kernel32.dll", SetLastError = true)] static extern bool DeviceIoControl(SafeFileHandle h, uint code, byte[] input, int inSize, byte[] output, int outSize, out int got, IntPtr o);
        const uint QUERY = 0x230498, SET = 0x23049C;

        static SafeFileHandle Open() => CreateFile(@"\\.\LCD", 0xC0000000, 3, IntPtr.Zero, 3, 0, IntPtr.Zero);

        // 0..100, or null when there is no display Windows can dim.
        public static int? Read()
        {
            using var h = Open(); if (h.IsInvalid) return null;
            var b = new byte[3]; if (!DeviceIoControl(h, QUERY, null, 0, b, 3, out int got, IntPtr.Zero) || got < 3) return null;
            return b[0] == 1 ? b[1] : b[2]; // 1: on mains, 2: on battery
        }
        public static bool Write(int percent)
        {
            using var h = Open(); if (h.IsInvalid) return false;
            byte v = (byte)Math.Clamp(percent, 0, 100); return DeviceIoControl(h, SET, new byte[] { 3, v, v }, 3, null, 0, out _, IntPtr.Zero);
        }
    }

    // Windows offers apps no way to switch airplane mode, only this record of its state.
    static class Airplane
    {
        public static bool On
        {
            get { using var k = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\RadioManagement\SystemRadioState"); return k?.GetValue("") is int v && v != 0; }
        }
    }

    // Applies only the newest of many quick changes, off the UI thread, e.g. while a slider is dragged.
    sealed class Latest
    {
        readonly Action<int> apply; readonly object gate = new object(); int wanted; bool busy;
        public Latest(Action<int> apply) { this.apply = apply; }
        public void Set(int value)
        {
            lock (gate) { wanted = value; if (busy) return; busy = true; }
            System.Threading.Tasks.Task.Run(() =>
            {
                while (true)
                {
                    int now; lock (gate) now = wanted;
                    try { apply(now); } catch (Exception ex) { Log.Error("control", ex); }
                    lock (gate) if (now == wanted) { busy = false; return; }
                }
            });
        }
    }

    // Windows' own dark mode, for its apps and for itself.
    static class DarkMode
    {
        [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)] static extern bool SendNotifyMessage(IntPtr h, uint m, IntPtr w, string l);
        const string Key = @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";
        public static bool On { get { using var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(Key); return k?.GetValue("AppsUseLightTheme") is int n && n == 0; } }
        public static void Set(bool dark)
        {
            try { using (var k = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(Key)) foreach (var name in new[] { "AppsUseLightTheme", "SystemUsesLightTheme" }) k.SetValue(name, dark ? 0 : 1, Microsoft.Win32.RegistryValueKind.DWord); SendNotifyMessage((IntPtr)0xFFFF, 0x1A, IntPtr.Zero, "ImmersiveColorSet"); } // everybody is told, as Windows' own settings do
            catch (Exception ex) when (ex is UnauthorizedAccessException || ex is System.Security.SecurityException || ex is System.IO.IOException) { Log.Error("dark mode", ex); }
        }
    }

    static class LiveCaptions
    {
        public static bool Running { get { var p = Process.GetProcessesByName("LiveCaptions"); foreach (var x in p) x.Dispose(); return p.Length > 0; } }
        public static void Toggle() => Native.WinKey(0x4C, true); // Win+Ctrl+L
    }
}
