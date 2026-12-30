using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace PillDock
{
    sealed class Card { public string Name; public double Busy; public ulong Memory; } // a graphics chip
    sealed class Drive { public string Root, Name, Health; public long Free, All; public double Full => All > 0 ? 1 - (double)Free / All : 0; }
    sealed class Reading
    {
        public double Cpu; public ulong MemoryUsed, MemoryAll; public List<Card> Cards = new List<Card>(); public double DiskBusy = -1, Down, Up; public string Network; public bool Wireless;
        public double Memory => MemoryAll > 0 ? (double)MemoryUsed / MemoryAll : 0;
    }

    // How busy the PC is right now. Everything comes from counters Windows keeps anyway; they are only read while somebody looks, and never on the UI thread.
    sealed class Meter : IDisposable
    {
        [StructLayout(LayoutKind.Sequential)] struct MEMORY { public uint Size, Load; public ulong All, Free, PageAll, PageFree, VirtualAll, VirtualFree, Extended; }
        [StructLayout(LayoutKind.Sequential)] struct ITEM { public IntPtr Name; public uint Status, Pad; public double Value; }
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] struct ADAPTER { [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Name; public uint Vendor, Device, Sub, Revision; public nuint Video, System, Shared; public uint Low; public int High; public uint Flags; }
        [ComImport, Guid("770aae78-f26f-4dba-a829-253c83d1b387"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IFactory { void A(); void B(); void C(); void D(); void E(); void F(); void G(); void H(); void I(); [PreserveSig] int EnumAdapters1(uint i, out IAdapter a); }
        [ComImport, Guid("29038f61-3839-4626-91fd-086879011a05"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IAdapter { void A(); void B(); void C(); void D(); void E(); void F(); void G(); [PreserveSig] int GetDesc1(out ADAPTER d); }
        [DllImport("kernel32.dll")] static extern bool GetSystemTimes(out long idle, out long kernel, out long user);
        [DllImport("kernel32.dll")] static extern bool GlobalMemoryStatusEx(ref MEMORY m);
        [DllImport("dxgi.dll")] static extern int CreateDXGIFactory1(ref Guid id, out IFactory f);
        [DllImport("pdh.dll", CharSet = CharSet.Unicode)] static extern uint PdhOpenQuery(string source, IntPtr user, out IntPtr q);
        [DllImport("pdh.dll", CharSet = CharSet.Unicode)] static extern uint PdhAddEnglishCounter(IntPtr q, string path, IntPtr user, out IntPtr c);
        [DllImport("pdh.dll")] static extern uint PdhCollectQueryData(IntPtr q);
        [DllImport("pdh.dll", CharSet = CharSet.Unicode)] static extern uint PdhGetFormattedCounterArray(IntPtr c, uint format, ref uint size, out uint count, IntPtr items);
        [DllImport("pdh.dll")] static extern uint PdhCloseQuery(IntPtr q);

        IntPtr query, engines, disks; bool open; long idle, busy; long down, up, at; string wire; Dictionary<string, (string name, ulong memory)> cards;

        public static string Processor => (Registry.GetValue(@"HKEY_LOCAL_MACHINE\HARDWARE\DESCRIPTION\System\CentralProcessor\0", "ProcessorNameString", null) as string)?.Replace("(R)", "").Replace("(TM)", "").Split('@')[0].Split(" with ")[0].Trim() ?? "Processor";

        // The first reading only starts the count; what is measured between two of them comes with the second. The short one knows about processor and memory only.
        public Reading Read() => Read(false);
        public Reading Read(bool brief)
        {
            var r = new Reading();
            if (GetSystemTimes(out long i, out long k, out long u)) { long all = k + u; if (busy > 0 && all > busy) r.Cpu = Math.Clamp(1 - (double)(i - idle) / (all - busy), 0, 1); idle = i; busy = all; }
            var m = new MEMORY { Size = (uint)Marshal.SizeOf<MEMORY>() }; if (GlobalMemoryStatusEx(ref m)) { r.MemoryAll = m.All; r.MemoryUsed = m.All - m.Free; } if (brief) return r;
            if (!open) { open = true; if (PdhOpenQuery(null, IntPtr.Zero, out query) == 0) { if (PdhAddEnglishCounter(query, @"\GPU Engine(*)\Utilization Percentage", IntPtr.Zero, out engines) != 0) engines = IntPtr.Zero; if (PdhAddEnglishCounter(query, @"\PhysicalDisk(_Total)\% Idle Time", IntPtr.Zero, out disks) != 0) disks = IntPtr.Zero; } else query = IntPtr.Zero; }
            if (query != IntPtr.Zero && PdhCollectQueryData(query) == 0)
            {
                foreach (var (_, v) in Values(disks)) r.DiskBusy = Math.Clamp(1 - v / 100, 0, 1);
                // Every program has a counter for each part of a graphics chip. The busiest part says how busy the chip is, as in the Task Manager.
                var parts = new Dictionary<(string chip, string part), double>(); foreach (var (name, v) in Values(engines)) { int a = name.IndexOf("luid_"), b = name.IndexOf("_phys"), c = name.IndexOf("_eng_"), d = name.IndexOf("_engtype"); if (a < 0 || b < a || c < 0 || d < c) continue; var key = (name[(a + 5)..b], name[c..d]); parts[key] = parts.GetValueOrDefault(key) + v; }
                foreach (var chip in Cards()) { var mine = parts.Where(p => string.Equals(p.Key.chip, chip.Key, StringComparison.OrdinalIgnoreCase)).Select(p => p.Value).ToList(); r.Cards.Add(new Card { Name = chip.Value.name, Memory = chip.Value.memory, Busy = Math.Clamp(mine.Count > 0 ? mine.Max() / 100 : 0, 0, 1) }); }
            }
            Traffic(r); return r;
        }

        static List<(string, double)> Values(IntPtr counter)
        {
            var list = new List<(string, double)>(); if (counter == IntPtr.Zero) return list; const uint DOUBLE = 0x200, MORE = 0x800007D2; uint size = 0; if (PdhGetFormattedCounterArray(counter, DOUBLE, ref size, out _, IntPtr.Zero) != MORE || size == 0) return list;
            var buffer = Marshal.AllocHGlobal((int)size); try { if (PdhGetFormattedCounterArray(counter, DOUBLE, ref size, out uint n, buffer) == 0) for (int i = 0; i < n; i++) { var x = Marshal.PtrToStructure<ITEM>(buffer + i * Marshal.SizeOf<ITEM>()); if (x.Status is 0 or 1) list.Add((Marshal.PtrToStringUni(x.Name), x.Value)); } } finally { Marshal.FreeHGlobal(buffer); }
            return list;
        }

        // Chips by the number their counters go by. Windows' own drawing without a chip is left out.
        Dictionary<string, (string name, ulong memory)> Cards()
        {
            if (cards != null) return cards; cards = new Dictionary<string, (string, ulong)>(); var id = typeof(IFactory).GUID; if (CreateDXGIFactory1(ref id, out var f) != 0) return cards;
            for (uint i = 0; i < 8 && f.EnumAdapters1(i, out var a) == 0; i++) if (a.GetDesc1(out var d) == 0 && (d.Flags & 2) == 0) cards[$"0x{d.High:X8}_0x{d.Low:X8}"] = (d.Name.Replace("(R)", "").Replace("(TM)", "").Trim(), d.Video); return cards;
        }

        void Traffic(Reading r)
        {
            var n = NetworkInterface.GetAllNetworkInterfaces().Where(x => x.OperationalStatus == OperationalStatus.Up && x.NetworkInterfaceType is not (NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel) && x.GetIPProperties().GatewayAddresses.Count > 0).OrderByDescending(x => x.Speed).FirstOrDefault(); if (n == null) { wire = null; return; }
            var s = n.GetIPStatistics(); long now = Environment.TickCount64; if (wire == n.Id && now > at) { r.Down = Math.Max(0, (s.BytesReceived - down) * 1000.0 / (now - at)); r.Up = Math.Max(0, (s.BytesSent - up) * 1000.0 / (now - at)); }
            wire = n.Id; down = s.BytesReceived; up = s.BytesSent; at = now; r.Wireless = n.NetworkInterfaceType == NetworkInterfaceType.Wireless80211; r.Network = r.Wireless ? "Wi-Fi" : "Cable";
        }

        public static List<Drive> Drives()
        {
            var list = new List<Drive>(); foreach (var d in DriveInfo.GetDrives()) try { if (d.DriveType == DriveType.Fixed && d.IsReady && d.TotalSize > 0) list.Add(new Drive { Root = d.RootDirectory.FullName, Name = string.IsNullOrEmpty(d.VolumeLabel) ? "Drive" : d.VolumeLabel, Free = d.AvailableFreeSpace, All = d.TotalSize }); } catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { } return list;
        }

        // What each disk says about itself: "Healthy", "Warning" or "Unhealthy". Takes a moment, so it is asked once.
        public static List<(string name, string health)> Disks()
        {
            var list = new List<(string, string)>(); var kind = Type.GetTypeFromProgID("WbemScripting.SWbemLocator"); if (kind == null) return list;
            try { dynamic w = ((dynamic)Activator.CreateInstance(kind)).ConnectServer(".", @"root\Microsoft\Windows\Storage"); foreach (dynamic d in w.ExecQuery("SELECT FriendlyName, HealthStatus FROM MSFT_PhysicalDisk")) { int h = Convert.ToInt32(d.HealthStatus); list.Add(((string)d.FriendlyName, h == 0 ? "Healthy" : h == 1 ? "Warning" : h == 2 ? "Unhealthy" : "Unknown")); } }
            catch (Exception ex) when (ex is COMException || ex is Microsoft.CSharp.RuntimeBinder.RuntimeBinderException || ex is UnauthorizedAccessException || ex is InvalidCastException) { Log.Trace("disks: " + ex.Message); } return list;
        }

        // How much a full battery still holds of what it held when it was new, or null.
        public static double? Wear() { try { var b = Windows.Devices.Power.Battery.AggregateBattery.GetReport(); return b.DesignCapacityInMilliwattHours is int was && was > 0 && b.FullChargeCapacityInMilliwattHours is int now ? Math.Min(1, (double)now / was) : null; } catch (COMException) { return null; } }

        public static string Size(double bytes) { string[] u = { "bytes", "KB", "MB", "GB", "TB" }; int i = 0; while (bytes >= 1000 && i < 4) { bytes /= 1024; i++; } return i == 0 ? $"{bytes:0} bytes" : $"{bytes.ToString(bytes >= 100 || i < 2 ? "0" : bytes >= 10 ? "0.#" : "0.##")} {u[i]}"; }
        public void Dispose() { if (query != IntPtr.Zero) PdhCloseQuery(query); query = IntPtr.Zero; }
    }
}
