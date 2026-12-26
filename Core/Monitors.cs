using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace PillDock
{
    // Brightness of external monitors. Most of them can be told over the picture cable (DDC/CI); the built-in display has a way of its own (Brightness).
    // Slow, up to a tenth of a second per question, so never asked on the window's own thread.
    static class Monitors
    {
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode, Pack = 1)] struct PHYSICAL { public IntPtr Handle; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Name; }
        [DllImport("dxva2.dll")] static extern bool GetNumberOfPhysicalMonitorsFromHMONITOR(IntPtr m, out uint n);
        [DllImport("dxva2.dll", CharSet = CharSet.Unicode)] static extern bool GetPhysicalMonitorsFromHMONITOR(IntPtr m, uint n, [Out] PHYSICAL[] all);
        [DllImport("dxva2.dll")] static extern bool DestroyPhysicalMonitor(IntPtr h);
        [DllImport("dxva2.dll")] static extern bool GetVCPFeatureAndVCPFeatureReply(IntPtr h, byte what, out int kind, out uint now, out uint most);
        [DllImport("dxva2.dll")] static extern bool SetVCPFeature(IntPtr h, byte what, uint value);

        public sealed class One : IDisposable
        {
            internal IntPtr Handle; internal uint Most; public string Name; public int Now; const byte LIGHT = 0x10;
            internal bool Read() { if (!GetVCPFeatureAndVCPFeatureReply(Handle, LIGHT, out _, out uint now, out uint most) || most == 0) return false; Most = most; Now = (int)Math.Round(now * 100.0 / most); return true; }
            public void Set(int percent) { if (Handle != IntPtr.Zero) SetVCPFeature(Handle, LIGHT, (uint)Math.Round(Math.Clamp(percent, 0, 100) * Most / 100.0)); }
            public void Dispose() { if (Handle != IntPtr.Zero) DestroyPhysicalMonitor(Handle); Handle = IntPtr.Zero; }
        }

        // Those that answer. A monitor that doesn't has the feature switched off in its own menu, or an adapter in between keeps it.
        public static List<One> Find()
        {
            var list = new List<One>(); int n = 0;
            foreach (var d in Display.All())
            {
                if (!GetNumberOfPhysicalMonitorsFromHMONITOR(d.Handle, out uint count) || count == 0) continue; var all = new PHYSICAL[count]; if (!GetPhysicalMonitorsFromHMONITOR(d.Handle, count, all)) continue;
                foreach (var p in all) { var o = new One { Handle = p.Handle, Name = string.IsNullOrWhiteSpace(p.Name) || p.Name.StartsWith("Generic", StringComparison.OrdinalIgnoreCase) ? "Monitor " + (++n) : p.Name.Trim() }; if (o.Read()) list.Add(o); else o.Dispose(); }
            }
            return list;
        }
    }
}
