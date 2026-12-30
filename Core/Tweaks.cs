using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32;

namespace PillDock
{
    // What the settings in glass read from Windows and change in it. Everything here belongs to the user alone and needs no administrator. Each part says how
    // things are, and tells whether a change was taken.

    // One screen: how many pixels it shows, and how often.
    sealed class Screen0
    {
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct MODE { [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Device; public ushort Spec, Driver, Size, Extra; public uint Fields; public int X, Y; public uint Turn, Fixed; public short Colour, Duplex, YRes, TT, Collate; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Form; public ushort Log; public uint Bits, Wide, High, Flags, Rate; public uint A, B, C, D, E, F, G, H; }
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] struct DEVICE { public int Size; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Name; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Text; public uint State; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Id; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Key; }
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool EnumDisplayDevices(string of, uint i, ref DEVICE d, uint flags);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool EnumDisplaySettings(string of, int i, ref MODE m);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int ChangeDisplaySettingsEx(string of, ref MODE m, IntPtr w, uint flags, IntPtr more);
        const uint WIDE = 0x80000, HIGH = 0x100000, RATE = 0x400000, SAVE = 1, TEST = 2;

        readonly string device; MODE now; readonly List<(int w, int h, int hz)> modes = new List<(int, int, int)>(); public string Name { get; private set; } public bool Main { get; private set; }
        public (int w, int h, int hz) Now => ((int)now.Wide, (int)now.High, (int)now.Rate);
        Screen0(string device) => this.device = device;

        public static List<Screen0> All()
        {
            var list = new List<Screen0>(); var d = new DEVICE { Size = Marshal.SizeOf<DEVICE>() };
            for (uint i = 0; EnumDisplayDevices(null, i, ref d, 0); i++) { if ((d.State & 1) != 0) { var s = new Screen0(d.Name) { Main = (d.State & 4) != 0 }; var m = new DEVICE { Size = d.Size }; s.Name = EnumDisplayDevices(d.Name, 0, ref m, 0) && !string.IsNullOrWhiteSpace(m.Text) && !m.Text.StartsWith("Generic", StringComparison.OrdinalIgnoreCase) ? m.Text : s.Main ? "Main display" : "Display " + (list.Count + 1); if (s.Read()) list.Add(s); } d.Size = Marshal.SizeOf<DEVICE>(); }
            return list.OrderByDescending(s => s.Main).ToList();
        }
        static MODE Blank() => new MODE { Size = (ushort)Marshal.SizeOf<MODE>() };
        public bool Read()
        {
            now = Blank(); if (!EnumDisplaySettings(device, -1, ref now)) return false; if (modes.Count > 0) return true;
            var m = Blank(); for (int i = 0; EnumDisplaySettings(device, i, ref m); i++) if (m.Bits == now.Bits && m.Turn == now.Turn && m.Fixed == 0 && m.High >= 600) modes.Add(((int)m.Wide, (int)m.High, (int)m.Rate)); return true;
        }
        // The largest first, and only those shaped like the screen, unless it shows another shape right now.
        public List<(int w, int h)> Sizes { get { var all = modes.Select(m => (m.w, m.h)).Distinct().OrderByDescending(m => m.w).ThenByDescending(m => m.h).ToList(); if (all.Count == 0) return all; double shape = (double)all[0].w / all[0].h; return all.Where(m => Math.Abs((double)m.w / m.h - shape) < .02 || m == (Now.w, Now.h)).ToList(); } }
        public List<int> Rates => modes.Where(m => m.w == Now.w && m.h == Now.h).Select(m => m.hz).Distinct().OrderByDescending(r => r).ToList();

        // For the moment only: signing out or a restart would bring the old one back, until "Keep" is called.
        public bool Try(int w, int h, int hz) { if (!modes.Contains((w, h, hz))) hz = modes.Where(m => m.w == w && m.h == h).Select(m => m.hz).DefaultIfEmpty(0).Max(); if (hz == 0) return false; var m = Of(w, h, hz); return ChangeDisplaySettingsEx(device, ref m, IntPtr.Zero, TEST, IntPtr.Zero) == 0 && ChangeDisplaySettingsEx(device, ref m, IntPtr.Zero, 0, IntPtr.Zero) == 0 && Read(); }
        public bool Keep() { var m = Of(Now.w, Now.h, Now.hz); return ChangeDisplaySettingsEx(device, ref m, IntPtr.Zero, SAVE, IntPtr.Zero) == 0; }
        internal bool Would(int w, int h, int hz) { var m = Of(w, h, hz); return ChangeDisplaySettingsEx(device, ref m, IntPtr.Zero, TEST, IntPtr.Zero) == 0; } // asks without changing anything
        MODE Of(int w, int h, int hz) { var m = Blank(); m.Fields = WIDE | HIGH | RATE; m.Wide = (uint)w; m.High = (uint)h; m.Rate = (uint)hz; return m; }
    }

    // Numbers and switches Windows keeps behind one call.
    static class Knobs
    {
        [DllImport("user32.dll", SetLastError = true)] static extern bool SystemParametersInfo(uint what, uint a, ref int b, uint how);
        [DllImport("user32.dll", SetLastError = true)] static extern bool SystemParametersInfo(uint what, uint a, IntPtr b, uint how);
        [DllImport("user32.dll", SetLastError = true)] static extern bool SystemParametersInfo(uint what, uint a, [In, Out] int[] b, uint how);
        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool SystemParametersInfo(uint what, uint a, StringBuilder b, uint how);
        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool SystemParametersInfo(uint what, uint a, string b, uint how);
        [DllImport("user32.dll")] static extern int GetSystemMetrics(int i);
        const uint KEEP = 3; // written down, and everybody is told
        static int Get(uint what) { int v = 0; SystemParametersInfo(what, 0, ref v, 0); return v; }

        // The mouse. Windows' own page shows the same twenty steps.
        public static int PointerSpeed { get => Get(0x70); set => SystemParametersInfo(0x71, 0, (IntPtr)Math.Clamp(value, 1, 20), KEEP); }
        public static int ScrollLines { get => Get(0x68); set => SystemParametersInfo(0x69, (uint)Math.Clamp(value, 1, 100), IntPtr.Zero, KEEP); }
        public static bool RightHandButton { get => GetSystemMetrics(23) != 0; set => SystemParametersInfo(0x21, value ? 1u : 0, IntPtr.Zero, KEEP); }
        public static bool Precise { get { var v = new int[3]; SystemParametersInfo(3, 0, v, 0); return v[2] != 0; } set => SystemParametersInfo(4, 0, value ? new[] { 6, 10, 1 } : new[] { 0, 0, 0 }, KEEP); }
        // The keyboard: how soon a held key repeats (0 is soonest, 3 latest), and how fast (0 to 31).
        public static int RepeatDelay { get => Get(0x16); set => SystemParametersInfo(0x17, (uint)Math.Clamp(value, 0, 3), IntPtr.Zero, KEEP); }
        public static int RepeatSpeed { get => Get(0x0A); set => SystemParametersInfo(0x0B, (uint)Math.Clamp(value, 0, 31), IntPtr.Zero, KEEP); }
        public static bool Animations { get => Get(0x1042) != 0; set => SystemParametersInfo(0x1043, 0, (IntPtr)(value ? 1 : 0), KEEP); }

        public static string Wallpaper { get { var s = new StringBuilder(520); return SystemParametersInfo(0x73, 520, s, 0) && s.Length > 0 ? s.ToString() : null; } }
        public static bool Hang(string picture) => File.Exists(picture) && SystemParametersInfo(0x14, 0, picture, KEEP);
        // Those Windows remembers as used lately.
        public static List<string> Wallpapers()
        {
            using var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\Wallpapers"); var list = new List<string>(); if (Wallpaper is string now) list.Add(now);
            for (int i = 0; i < 5; i++) if (k?.GetValue("BackgroundHistoryPath" + i) is string p && p.Length > 0) list.Add(p); return list.Where(File.Exists).Distinct(StringComparer.OrdinalIgnoreCase).Take(6).ToList();
        }
    }

    // How bright Windows and its apps are, and whether it lets things shine through.
    static class Shine
    {
        const string Key = @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"; [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool SendNotifyMessage(IntPtr h, uint m, IntPtr w, string l);
        static bool Is(string name, int which) { using var k = Registry.CurrentUser.OpenSubKey(Key); return k?.GetValue(name) is int n ? n == which : which == 1; }
        static void Set(string name, int v) { try { using (var k = Registry.CurrentUser.CreateSubKey(Key)) k.SetValue(name, v, RegistryValueKind.DWord); SendNotifyMessage((IntPtr)0xFFFF, 0x1A, IntPtr.Zero, "ImmersiveColorSet"); } catch (Exception ex) when (ex is UnauthorizedAccessException || ex is System.Security.SecurityException || ex is IOException) { Log.Error("look of Windows", ex); } }
        public static bool DarkApps { get => Is("AppsUseLightTheme", 0); set => Set("AppsUseLightTheme", value ? 0 : 1); }
        public static bool DarkWindows { get => Is("SystemUsesLightTheme", 0); set => Set("SystemUsesLightTheme", value ? 0 : 1); }
        public static bool Dark { get => DarkApps; set { DarkApps = value; DarkWindows = value; } }
        public static bool Transparent { get => Is("EnableTransparency", 1); set => Set("EnableTransparency", value ? 1 : 0); }
    }

    // How hard the PC works, and when it rests.
    static class Rest
    {
        [DllImport("powrprof.dll")] static extern uint PowerGetEffectiveOverlayScheme(out Guid g); [DllImport("powrprof.dll")] static extern uint PowerSetActiveOverlayScheme(Guid g);
        [DllImport("powrprof.dll")] static extern uint PowerGetActiveScheme(IntPtr root, out IntPtr g); [DllImport("powrprof.dll")] static extern uint PowerSetActiveScheme(IntPtr root, ref Guid g);
        [DllImport("powrprof.dll")] static extern uint PowerReadACValueIndex(IntPtr root, ref Guid g, ref Guid sub, ref Guid what, out uint v); [DllImport("powrprof.dll")] static extern uint PowerReadDCValueIndex(IntPtr root, ref Guid g, ref Guid sub, ref Guid what, out uint v);
        [DllImport("powrprof.dll")] static extern uint PowerWriteACValueIndex(IntPtr root, ref Guid g, ref Guid sub, ref Guid what, uint v); [DllImport("powrprof.dll")] static extern uint PowerWriteDCValueIndex(IntPtr root, ref Guid g, ref Guid sub, ref Guid what, uint v);
        [DllImport("kernel32.dll")] static extern IntPtr LocalFree(IntPtr p);
        static readonly Guid saves = new Guid("961cc777-2547-4f9d-8174-7d86181b8a7a"), runs = new Guid("ded574b5-45a0-4f42-8737-46345c09c238"), quick = new Guid("3af9b8d9-7c97-431d-ad78-34a8bfea439f");
        static Guid video = new Guid("7516b95f-f776-4464-8c53-06167f40cc99"), dark = new Guid("3c0bc021-c8a8-4e07-a973-6b14cbcb2b7e"), sleep = new Guid("238c9fa8-0aad-41ed-83f4-97be242c8f20"), idle = new Guid("29f6c1db-86da-48c5-9fdb-f2b67b1f44da");

        // 0 saves energy, 1 is balanced, 2 is as fast as it gets. Null where this PC has no such choice.
        public static int? Mode { get { try { return PowerGetEffectiveOverlayScheme(out var g) != 0 ? null : g == saves ? 0 : g == runs || g == quick ? 2 : 1; } catch (EntryPointNotFoundException) { return null; } } }
        public static bool SetMode(int m) { try { return PowerSetActiveOverlayScheme(m == 0 ? saves : m == 2 ? runs : Guid.Empty) == 0; } catch (EntryPointNotFoundException) { return false; } }

        static Guid? Plan() { if (PowerGetActiveScheme(IntPtr.Zero, out var p) != 0) return null; try { return Marshal.PtrToStructure<Guid>(p); } finally { LocalFree(p); } }
        // Seconds until the screen goes dark or the PC sleeps; 0 is never.
        public static int? After(bool screen, bool plugged)
        {
            if (Plan() is not Guid g) return null; ref Guid sub = ref screen ? ref video : ref sleep; ref Guid what = ref screen ? ref dark : ref idle; uint v; return (plugged ? PowerReadACValueIndex(IntPtr.Zero, ref g, ref sub, ref what, out v) : PowerReadDCValueIndex(IntPtr.Zero, ref g, ref sub, ref what, out v)) == 0 ? (int)v : null;
        }
        public static bool SetAfter(bool screen, bool plugged, int seconds)
        {
            if (Plan() is not Guid g) return false; ref Guid sub = ref screen ? ref video : ref sleep; ref Guid what = ref screen ? ref dark : ref idle; uint v = (uint)Math.Max(0, seconds); return (plugged ? PowerWriteACValueIndex(IntPtr.Zero, ref g, ref sub, ref what, v) : PowerWriteDCValueIndex(IntPtr.Zero, ref g, ref sub, ref what, v)) == 0 && PowerSetActiveScheme(IntPtr.Zero, ref g) == 0;
        }
    }

    // The clock with 24 or with twice 12 hours.
    static class Hours
    {
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool SetLocaleInfo(uint of, uint what, string v); [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool SendNotifyMessage(IntPtr h, uint m, IntPtr w, string l);
        public static bool All24 => CultureInfo.CurrentCulture.DateTimeFormat.ShortTimePattern.Contains('H');
        internal static string Turned(string pattern, bool all) { string s = pattern.Replace("tt", "").Replace("t", "").Trim(); s = all ? s.Replace("hh", "HH").Replace("h", "H") : s.Replace("HH", "h").Replace("H", "h"); if (all && !s.Contains("HH")) s = s.Replace("H", "HH"); return all ? s : s + " tt"; }
        public static bool Set(bool all)
        {
            var f = CultureInfo.CurrentCulture.DateTimeFormat; bool ok = SetLocaleInfo(0x400, 0x79, Turned(f.ShortTimePattern, all)) & SetLocaleInfo(0x400, 0x1003, Turned(f.LongTimePattern, all)); if (!ok) return false; // short and long time of the user
            CultureInfo.CurrentCulture.ClearCachedData(); SendNotifyMessage((IntPtr)0xFFFF, 0x1A, IntPtr.Zero, "intl"); return true;
        }
    }

    // An installed desktop program, as listed by Windows, with its own way to be removed.
    sealed class Installed { public string Name, Maker, Version, Icon, Remove; public long Size; public bool Msi; }
    static class Programs
    {
        public static List<Installed> All()
        {
            var list = new List<Installed>(); const string Where = @"Software\Microsoft\Windows\CurrentVersion\Uninstall";
            foreach (var (hive, view) in new[] { (RegistryHive.LocalMachine, RegistryView.Registry64), (RegistryHive.LocalMachine, RegistryView.Registry32), (RegistryHive.CurrentUser, RegistryView.Default) })
                try
                {
                    using var root = RegistryKey.OpenBaseKey(hive, view); using var all = root.OpenSubKey(Where); if (all == null) continue;
                    foreach (var n in all.GetSubKeyNames())
                    {
                        using var k = all.OpenSubKey(n); if (k?.GetValue("DisplayName") is not string name || name.Trim().Length == 0 || k.GetValue("SystemComponent") is int hidden && hidden == 1 || k.GetValue("ParentKeyName") is string || k.GetValue("UninstallString") is not string gone || gone.Trim().Length == 0) continue;
                        string icon = (k.GetValue("DisplayIcon") as string)?.Split(',')[0].Trim('"', ' '); list.Add(new Installed { Name = name.Trim(), Maker = (k.GetValue("Publisher") as string)?.Trim(), Version = k.GetValue("DisplayVersion") as string, Size = k.GetValue("EstimatedSize") is int kb ? (uint)kb * 1024L : 0, Remove = gone.Trim(), Msi = gone.Contains("msiexec", StringComparison.OrdinalIgnoreCase) && n.StartsWith('{'), Icon = icon != null && File.Exists(icon) ? icon : null });
                        if (list[^1].Msi) list[^1].Remove = "msiexec.exe /X" + n; // some name the way to change it instead
                    }
                }
                catch (Exception ex) when (ex is System.Security.SecurityException || ex is UnauthorizedAccessException || ex is IOException) { Log.Error("programs", ex); }
            return list.GroupBy(p => (p.Name.ToLowerInvariant(), p.Version)).Select(g => g.OrderByDescending(p => p.Size).First()).OrderBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
        }
        // The program and its words out of the line Windows keeps. Paths with spaces often come without quotes.
        internal static (string exe, string words) Split(string line)
        {
            line = Environment.ExpandEnvironmentVariables(line.Trim()); if (line.StartsWith('"')) { int end = line.IndexOf('"', 1); return end < 0 ? (line.Trim('"'), "") : (line[1..end], line[(end + 1)..].Trim()); }
            int exe = line.IndexOf(".exe", StringComparison.OrdinalIgnoreCase); if (exe > 0) return (line[..(exe + 4)], line[(exe + 4)..].Trim()); int gap = line.IndexOf(' '); return gap < 0 ? (line, "") : (line[..gap], line[(gap + 1)..].Trim());
        }
        // Starts the program's own uninstaller, which asks everything else itself.
        public static bool Uninstall(Installed p)
        {
            var (exe, words) = Split(p.Remove); try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(exe, words) { UseShellExecute = true })?.Dispose(); return true; }
            catch (Exception ex) when (ex is System.ComponentModel.Win32Exception || ex is FileNotFoundException) { if ((ex as System.ComponentModel.Win32Exception)?.NativeErrorCode != 1223) Log.Error("uninstall", ex); return false; }
        }
    }

    // What kind of Windows this is, in words.
    static class About
    {
        public static string Windows
        {
            get
            {
                using var k = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion"); string kind = (k?.GetValue("EditionID") as string) switch { "Core" or "CoreSingleLanguage" or "CoreN" => "Home", "Professional" or "ProfessionalN" => "Pro", "Enterprise" => "Enterprise", "Education" => "Education", var x => x };
                return $"Windows {(Pc.Eleven ? 11 : 10)} {kind}, version {k?.GetValue("DisplayVersion")}, build {k?.GetValue("CurrentBuild")}.{k?.GetValue("UBR")}".Replace("  ", " ");
            }
        }
    }
}
