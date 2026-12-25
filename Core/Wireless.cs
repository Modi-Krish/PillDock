using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Windows.Devices.WiFi;
using Windows.Security.Credentials;

namespace PillDock
{
    enum WifiLock { Open, Password, Work }
    enum WifiResult { Connected, WrongPassword, OutOfReach, NeedsSettings, Failed }

    sealed class WifiNetwork
    {
        public string Name, Profile; public int Quality; public WifiLock Lock; public bool Connected, Usable = true; public Guid Adapter;
        public bool Saved => Profile != null;
        public int Bars => Quality >= 75 ? 4 : Quality >= 50 ? 3 : Quality >= 25 ? 2 : 1;
    }

    // Wi-Fi networks in reach, through the same service as Windows' own list: what is there, what is saved, joining and leaving.
    // Passwords go straight to Windows and are never kept or written down here.
    static class Wireless
    {
        const int SSID = 36; // length and 32 bytes of name
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct NETWORK
        {
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string Profile; [MarshalAs(UnmanagedType.ByValArray, SizeConst = SSID)] public byte[] Ssid; public int BssType; public uint Bssids; public int Connectable; public uint Reason, PhyCount;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 8)] public int[] Phy; public int More; public uint Quality; public int Secured, Auth, Cipher; public uint Flags, Reserved;
        }
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] struct INTERFACE { public Guid Id; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string Name; public int State; }
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] struct CONNECT { public int Mode; [MarshalAs(UnmanagedType.LPWStr)] public string Profile; public IntPtr Ssid, Bssids; public int BssType; public uint Flags; }
        [StructLayout(LayoutKind.Sequential)] struct NOTIFY { public uint Source, Code; public Guid Adapter; public uint Size; public IntPtr Data; }
        delegate void Heard(ref NOTIFY n, IntPtr context);

        [DllImport("wlanapi.dll")] static extern int WlanOpenHandle(uint version, IntPtr r, out uint agreed, out IntPtr handle);
        [DllImport("wlanapi.dll")] static extern int WlanEnumInterfaces(IntPtr h, IntPtr r, out IntPtr list);
        [DllImport("wlanapi.dll")] static extern int WlanGetAvailableNetworkList(IntPtr h, ref Guid adapter, uint flags, IntPtr r, out IntPtr list);
        [DllImport("wlanapi.dll")] static extern int WlanScan(IntPtr h, ref Guid adapter, IntPtr ssid, IntPtr data, IntPtr r);
        [DllImport("wlanapi.dll")] static extern int WlanConnect(IntPtr h, ref Guid adapter, ref CONNECT how, IntPtr r);
        [DllImport("wlanapi.dll")] static extern int WlanDisconnect(IntPtr h, ref Guid adapter, IntPtr r);
        [DllImport("wlanapi.dll", CharSet = CharSet.Unicode)] static extern int WlanDeleteProfile(IntPtr h, ref Guid adapter, string profile, IntPtr r);
        [DllImport("wlanapi.dll")] static extern int WlanRegisterNotification(IntPtr h, uint source, bool skipSame, Heard callback, IntPtr context, IntPtr r, out uint before);
        [DllImport("wlanapi.dll")] static extern void WlanFreeMemory(IntPtr p);

        static IntPtr handle; static readonly object gate = new object(); static readonly Heard heard = Hear; // kept alive for Windows
        public static List<WifiNetwork> Samples; // the self-test shows these instead of the neighbours' networks
        public static bool Blocked { get; private set; } // Windows hides networks from apps when location access is off
        public static event Action Changed; // on any thread: a scan finished, or a connection came or went
        static event Action<uint, uint> Outcome;

        static IntPtr Handle
        {
            get { lock (gate) { if (handle == IntPtr.Zero && WlanOpenHandle(2, IntPtr.Zero, out _, out handle) == 0) WlanRegisterNotification(handle, 8, false, heard, IntPtr.Zero, IntPtr.Zero, out _); return handle; } }
        }
        static void Hear(ref NOTIFY n, IntPtr context)
        {
            const uint SCANNED = 7, SCANFAILED = 8, CONNECTED = 10, REFUSED = 11, LEFT = 21, LIST = 26;
            if (n.Code is CONNECTED or REFUSED) { uint why = 0; int at = 4 + 512 + SSID + 4 + 4; if (n.Data != IntPtr.Zero && n.Size >= at + 4) why = (uint)Marshal.ReadInt32(n.Data, at); Outcome?.Invoke(n.Code, why); }
            if (n.Code is SCANNED or SCANFAILED or CONNECTED or REFUSED or LEFT or LIST) Changed?.Invoke();
        }

        static List<Guid> Adapters()
        {
            var all = new List<Guid>(); if (Handle == IntPtr.Zero || WlanEnumInterfaces(Handle, IntPtr.Zero, out var p) != 0) return all;
            try { int n = Marshal.ReadInt32(p), size = Marshal.SizeOf<INTERFACE>(); for (int i = 0; i < n; i++) all.Add(Marshal.PtrToStructure<INTERFACE>(p + 8 + i * size).Id); } finally { WlanFreeMemory(p); }
            return all;
        }

        // Windows looks around for about four seconds; Changed tells when it is done.
        public static Task Scan() => Samples != null ? Task.CompletedTask : Task.Run(() => { foreach (var a in Adapters()) { var id = a; WlanScan(Handle, ref id, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero); } });

        // The connected one first, then the strongest.
        public static Task<List<WifiNetwork>> Nearby() => Samples != null ? Task.FromResult(Samples.ToList()) : Task.Run(() =>
        {
            var all = new List<WifiNetwork>(); bool blocked = false;
            foreach (var adapter in Adapters())
            {
                var id = adapter; int hr = WlanGetAvailableNetworkList(Handle, ref id, 0, IntPtr.Zero, out var p); if (hr == 5) blocked = true; if (hr != 0) continue;
                try
                {
                    int n = Marshal.ReadInt32(p), size = Marshal.SizeOf<NETWORK>();
                    for (int i = 0; i < n; i++)
                    {
                        var x = Marshal.PtrToStructure<NETWORK>(p + 8 + i * size); int length = Math.Min(32, BitConverter.ToInt32(x.Ssid, 0)); string name = Encoding.UTF8.GetString(x.Ssid, 4, length).Trim('\0', ' '); if (name.Length == 0) continue; // hidden
                        // 1 open, 10 open with encryption; 4 and 7 WPA and WPA2 with a password, 9 WPA3; the rest ask for an account.
                        var w = new WifiNetwork { Name = name, Profile = string.IsNullOrEmpty(x.Profile) ? null : x.Profile, Quality = (int)x.Quality, Connected = (x.Flags & 1) != 0, Usable = x.Connectable != 0, Adapter = adapter, Lock = x.Secured == 0 || x.Auth == 10 ? WifiLock.Open : x.Auth is 1 or 2 or 4 or 7 or 9 ? WifiLock.Password : WifiLock.Work };
                        // Saved networks are listed twice, once for the profile and once for what is in the air.
                        var same = all.FirstOrDefault(o => o.Name == w.Name); if (same == null) all.Add(w); else { same.Profile ??= w.Profile; same.Connected |= w.Connected; same.Usable |= w.Usable; same.Quality = Math.Max(same.Quality, w.Quality); }
                    }
                }
                finally { WlanFreeMemory(p); }
            }
            Blocked = blocked && all.Count == 0; return all.OrderByDescending(w => w.Connected).ThenByDescending(w => w.Bars).ThenByDescending(w => w.Saved).ThenBy(w => w.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
        });

        public static async Task<WifiResult> Join(WifiNetwork w, string password, bool byItself)
        {
            if (Samples != null) return await Pretend(w, password);
            try { return w.Saved && password == null ? await JoinSaved(w) : await JoinNew(w, password, byItself); }
            catch (Exception ex) when (ex is COMException || ex is UnauthorizedAccessException || ex is ArgumentException) { Log.Error("wifi join", ex); return WifiResult.Failed; }
        }

        static async Task<WifiResult> JoinSaved(WifiNetwork w)
        {
            var done = new TaskCompletionSource<WifiResult>(TaskCreationOptions.RunContinuationsAsynchronously);
            void Told(uint code, uint why) => done.TrySetResult(code == 10 && why == 0 ? WifiResult.Connected : Password(why) ? WifiResult.WrongPassword : WifiResult.OutOfReach);
            Outcome += Told;
            try
            {
                int hr = await Task.Run(() => { var id = w.Adapter; var how = new CONNECT { Mode = 0, Profile = w.Profile, BssType = 1 }; return WlanConnect(Handle, ref id, ref how, IntPtr.Zero); });
                if (hr != 0) { Log.Error("wifi join", new System.ComponentModel.Win32Exception(hr)); return WifiResult.Failed; }
                return await Task.WhenAny(done.Task, Task.Delay(20000)) == done.Task ? done.Task.Result : WifiResult.OutOfReach;
            }
            finally { Outcome -= Told; }
        }
        static bool Password(uint why) => why == 0x48005; // "the key doesn't match"

        // Windows tries the password, and saves the network only if it works.
        static async Task<WifiResult> JoinNew(WifiNetwork w, string password, bool byItself)
        {
            if (await WiFiAdapter.RequestAccessAsync() != WiFiAccessStatus.Allowed) return WifiResult.NeedsSettings;
            foreach (var a in await WiFiAdapter.FindAllAdaptersAsync())
            {
                var found = a.NetworkReport.AvailableNetworks.Where(n => n.Ssid == w.Name).OrderByDescending(n => n.NetworkRssiInDecibelMilliwatts).FirstOrDefault(); if (found == null) { await a.ScanAsync(); found = a.NetworkReport.AvailableNetworks.Where(n => n.Ssid == w.Name).OrderByDescending(n => n.NetworkRssiInDecibelMilliwatts).FirstOrDefault(); }
                if (found == null) continue;
                var kind = byItself ? WiFiReconnectionKind.Automatic : WiFiReconnectionKind.Manual; var r = string.IsNullOrEmpty(password) ? await a.ConnectAsync(found, kind) : await a.ConnectAsync(found, kind, new PasswordCredential { Password = password });
                return r.ConnectionStatus switch { WiFiConnectionStatus.Success => WifiResult.Connected, WiFiConnectionStatus.InvalidCredential => WifiResult.WrongPassword, WiFiConnectionStatus.NetworkNotAvailable or WiFiConnectionStatus.Timeout => WifiResult.OutOfReach, WiFiConnectionStatus.UnsupportedAuthenticationProtocol or WiFiConnectionStatus.AccessRevoked => WifiResult.NeedsSettings, _ => WifiResult.Failed };
            }
            return WifiResult.OutOfReach;
        }

        public static Task Leave(WifiNetwork w)
        {
            if (Samples != null) { w.Connected = false; Changed?.Invoke(); return Task.CompletedTask; }
            return Task.Run(() => { var id = w.Adapter; int hr = WlanDisconnect(Handle, ref id, IntPtr.Zero); if (hr != 0) Log.Error("wifi leave", new System.ComponentModel.Win32Exception(hr)); });
        }
        public static Task<bool> Forget(WifiNetwork w)
        {
            if (Samples != null) { w.Profile = null; w.Connected = false; Changed?.Invoke(); return Task.FromResult(true); }
            return Task.Run(() => { var id = w.Adapter; int hr = WlanDeleteProfile(Handle, ref id, w.Profile, IntPtr.Zero); if (hr != 0) Log.Error("wifi forget", new System.ComponentModel.Win32Exception(hr)); Changed?.Invoke(); return hr == 0; });
        }

        static async Task<WifiResult> Pretend(WifiNetwork w, string password)
        {
            await Task.Delay(500); if (w.Lock == WifiLock.Password && !w.Saved && password != "correct horse") { Changed?.Invoke(); return WifiResult.WrongPassword; }
            foreach (var o in Samples) o.Connected = o == w; w.Profile = w.Name; Changed?.Invoke(); return WifiResult.Connected;
        }
    }
}
