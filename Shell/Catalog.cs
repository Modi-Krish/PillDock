using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32;

namespace PillDock
{
    enum EntryKind { App, Setting, File, Web }

    // Something Start or Search can open.
    sealed class Entry
    {
        public EntryKind Kind; public string Id, Name, Detail, Target; public DateTime LastUsed; public int Uses; public DateTime? Added;
        public bool Packaged => Id.Contains('!');
        public string Open => Kind == EntryKind.App ? @"shell:AppsFolder\" + Id : Id;
    }

    // Everything on this PC that can be opened: apps with how often they are used, recent files, Windows settings
    // pages, and files from the Windows Search index. Read locally, kept in memory, never sent anywhere.
    static class Catalog
    {
        [ComImport, Guid("7E9FB0D3-919F-4307-AB2E-9B1860310C93"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IShellItem2
        {
            void BindToHandler(IntPtr ctx, ref Guid handler, ref Guid iid, [MarshalAs(UnmanagedType.IUnknown)] out object p); void GetParent(out IntPtr p);
            [PreserveSig] int GetDisplayName(uint form, [MarshalAs(UnmanagedType.LPWStr)] out string name); void GetAttributes(uint mask, out uint a); void Compare(IntPtr other, uint hint, out int order);
            void GetPropertyStore(int f, ref Guid iid, out IntPtr p); void GetPropertyStoreWithCreateObject(int f, IntPtr c, ref Guid iid, out IntPtr p); void GetPropertyStoreForKeys(IntPtr k, uint n, int f, ref Guid iid, out IntPtr p); void GetPropertyDescriptionList(IntPtr k, ref Guid iid, out IntPtr p);
            void Update(IntPtr ctx); void GetProperty(IntPtr k, IntPtr v); void GetCLSID(IntPtr k, out Guid g); void GetFileTime(IntPtr k, out long t); void GetInt32(IntPtr k, out int v);
            [PreserveSig] int GetString(ref KEY k, [MarshalAs(UnmanagedType.LPWStr)] out string s);
        }
        [ComImport, Guid("70629033-E363-4A28-A567-0DB78006E6D7"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IEnumShellItems { [PreserveSig] int Next(uint n, [MarshalAs(UnmanagedType.IUnknown)] out object item, out uint got); }
        [StructLayout(LayoutKind.Sequential)] struct KEY { public Guid Id; public int Pid; }
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern int SHCreateItemFromParsingName(string path, IntPtr ctx, ref Guid iid, [MarshalAs(UnmanagedType.IUnknown)] out object item);

        public static List<Entry> Apps { get; private set; } = new List<Entry>();
        public static event Action Changed; // raised on a background thread
        static int loading;

        public static Task Refresh()
        {
            if (Interlocked.Exchange(ref loading, 1) == 1) return Task.CompletedTask;
            var done = new TaskCompletionSource();
            var t = new Thread(() =>
            {
                try { var fresh = LoadApps(); bool same = fresh.Count == Apps.Count && fresh.Zip(Apps).All(p => p.First.Id == p.Second.Id && p.First.Uses == p.Second.Uses && p.First.LastUsed == p.Second.LastUsed); Apps = fresh; if (!same) Changed?.Invoke(); }
                catch (Exception ex) { Log.Error("apps", ex); }
                finally { loading = 0; done.TrySetResult(); }
            }) { IsBackground = true, Name = "Catalog" };
            t.SetApartmentState(ApartmentState.STA); t.Start(); return done.Task;
        }

        static List<Entry> LoadApps()
        {
            var iid = typeof(IShellItem2).GUID; var list = new List<Entry>();
            if (SHCreateItemFromParsingName("shell:AppsFolder", IntPtr.Zero, ref iid, out var folder) != 0) return list;
            Guid items = new Guid("94F60519-2850-4924-AA5A-D15E84868039"), enumId = typeof(IEnumShellItems).GUID; ((IShellItem2)folder).BindToHandler(IntPtr.Zero, ref items, ref enumId, out var o); var all = (IEnumShellItems)o;
            var usage = Usage(); var added = RecentlyAdded(); var link = new KEY { Id = new Guid("B9B4B3FC-2B51-4A42-B5D8-324146AFCF25"), Pid = 2 };
            while (all.Next(1, out var x, out uint got) == 0 && got == 1)
            {
                var i = (IShellItem2)x; i.GetDisplayName(0, out var name); i.GetDisplayName(0x80018001, out var id); string target = null; if (id != null && !id.Contains('!')) i.GetString(ref link, out target); Marshal.ReleaseComObject(x);
                if (string.IsNullOrWhiteSpace(name) || id == null || id.StartsWith("http", StringComparison.OrdinalIgnoreCase) || name.StartsWith("Uninstall", StringComparison.OrdinalIgnoreCase)) continue;
                usage.TryGetValue(id, out var u); list.Add(new Entry { Kind = EntryKind.App, Id = id, Name = name, Detail = "App", Target = target, Uses = u.count, LastUsed = u.last, Added = added.TryGetValue(name, out var when) ? when : null });
            }
            return list.OrderBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
        }

        // How often and when each app was opened, as Windows itself keeps it for this user.
        static Dictionary<string, (int count, DateTime last)> Usage()
        {
            var d = new Dictionary<string, (int, DateTime)>(StringComparer.OrdinalIgnoreCase);
            using var root = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\UserAssist"); if (root == null) return d;
            foreach (var g in root.GetSubKeyNames())
            {
                using var k = root.OpenSubKey(g + @"\Count"); if (k == null) continue;
                foreach (var n in k.GetValueNames())
                {
                    if (k.GetValue(n) is not byte[] b || b.Length < 68) continue;
                    string id = string.Concat(n.Select(c => c >= 'a' && c <= 'z' ? (char)('a' + (c - 'a' + 13) % 26) : c >= 'A' && c <= 'Z' ? (char)('A' + (c - 'A' + 13) % 26) : c));
                    long time = BitConverter.ToInt64(b, 60); int focus = BitConverter.ToInt32(b, 12);
                    // Windows gives some of its own apps a head start: whole minutes of use nobody ever had. Those don't count.
                    if (time > 0 && !(focus > 0 && focus % 60000 == 0)) d[id] = (BitConverter.ToInt32(b, 4), DateTime.FromFileTime(time));
                }
            }
            return d;
        }

        static Dictionary<string, DateTime> RecentlyAdded()
        {
            var d = new Dictionary<string, DateTime>(StringComparer.CurrentCultureIgnoreCase);
            foreach (var f in new[] { Environment.SpecialFolder.Programs, Environment.SpecialFolder.CommonPrograms })
                try
                {
                    foreach (var l in new DirectoryInfo(Environment.GetFolderPath(f)).EnumerateFiles("*.lnk", SearchOption.AllDirectories)) if (l.CreationTime > DateTime.Now.AddDays(-14)) d[Path.GetFileNameWithoutExtension(l.Name)] = l.CreationTime;
                }
                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { }
            return d;
        }

        // ---- recent files

        public static List<Entry> Samples; // the self-test shows these instead of the user's own files
        public static Task<List<Entry>> RecentFiles(int most) => Samples != null ? Task.FromResult(Samples.Take(most).ToList()) : Background(() =>
        {
            var list = new List<Entry>(); dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
            foreach (var l in new DirectoryInfo(Environment.GetFolderPath(Environment.SpecialFolder.Recent)).EnumerateFiles("*.lnk").OrderByDescending(l => l.LastWriteTime).Take(60))
            {
                string to = null; try { to = shell.CreateShortcut(l.FullName).TargetPath; } catch (COMException) { }
                // Network places can take many seconds to answer, so they are left out.
                if (string.IsNullOrEmpty(to) || to.StartsWith(@"\\") || !File.Exists(to) || list.Any(e => e.Id == to)) continue;
                list.Add(new Entry { Kind = EntryKind.File, Id = to, Name = Path.GetFileNameWithoutExtension(to), Detail = When(l.LastWriteTime), LastUsed = l.LastWriteTime }); if (list.Count == most) break;
            }
            return list;
        });

        public static string When(DateTime t) => t.Date == DateTime.Today ? "Today at " + t.ToString("t") : t.Date == DateTime.Today.AddDays(-1) ? "Yesterday at " + t.ToString("t") : t > DateTime.Today.AddDays(-7) ? t.ToString("dddd") + " at " + t.ToString("t") : t.ToString("d MMM yyyy");

        // ---- searching

        static readonly (string name, string page, string also)[] pages =
        {
            ("Display", "display", "screen resolution scale brightness night light"), ("Sound", "sound", "audio volume speaker microphone"), ("Notifications", "notifications", "do not disturb alerts"), ("Power & battery", "powersleep", "sleep energy saver"),
            ("Storage", "storagesense", "disk space cleanup"), ("Multitasking", "multitasking", "snap windows desktops"), ("Clipboard", "clipboard", "copy history"), ("About this PC", "about", "system specs rename version"), ("Activation", "activation", "product key licence"),
            ("Bluetooth & devices", "bluetooth", "pair headphones"), ("Printers & scanners", "printers", ""), ("Mouse", "mousetouchpad", "pointer speed"), ("Touchpad", "devices-touchpad", "gestures"), ("Typing", "typing", "keyboard autocorrect"),
            ("Wi-Fi", "network-wifi", "wireless internet"), ("Network & internet", "network-status", "ethernet connection"), ("VPN", "network-vpn", ""), ("Mobile hotspot", "network-mobilehotspot", "tethering share"), ("Airplane mode", "network-airplanemode", "flight"), ("Proxy", "network-proxy", ""),
            ("Personalisation", "personalization", "personalization theme"), ("Background", "personalization-background", "wallpaper"), ("Colours", "colors", "colors accent dark mode light"), ("Themes", "themes", ""), ("Lock screen", "lockscreen", ""), ("Taskbar", "taskbar", ""), ("Fonts", "fonts", ""),
            ("Installed apps", "appsfeatures", "uninstall remove programs"), ("Default apps", "defaultapps", "browser"), ("Startup apps", "startupapps", "autostart boot"), ("Optional features", "optionalfeatures", ""),
            ("Your account", "yourinfo", "user picture"), ("Sign-in options", "signinoptions", "password pin fingerprint hello"), ("Email & accounts", "emailandaccounts", ""), ("Date & time", "dateandtime", "clock time zone"), ("Language & region", "regionlanguage", "keyboard layout"),
            ("Game Mode", "gaming-gamemode", ""), ("Captures", "gaming-gamedvr", "record screen"), ("Accessibility", "easeofaccess", "ease of access"), ("Text size", "easeofaccess-display", "bigger font"), ("Magnifier", "easeofaccess-magnifier", "zoom"),
            ("Privacy & security", "privacy", "permissions"), ("Camera privacy", "privacy-webcam", "webcam"), ("Microphone privacy", "privacy-microphone", ""), ("Location", "privacy-location", "gps"), ("Windows Update", "windowsupdate", "updates"), ("Windows Security", "windowsdefender", "antivirus virus firewall defender"),
            ("Troubleshoot", "troubleshoot", "fix problems"), ("Recovery", "recovery", "reset this pc"), ("For developers", "developers", "developer mode"),
        };
        public static readonly List<Entry> Settings = pages.Select(p => new Entry { Kind = EntryKind.Setting, Id = "ms-settings:" + p.page, Name = p.name, Detail = "Windows settings", Target = p.also }).ToList();

        // Best first: starts with the words typed, then a later word does, then anywhere; well-used apps win ties.
        public static List<Entry> Find(string query)
        {
            query = query.Trim(); if (query.Length == 0) return new List<Entry>();
            const StringComparison any = StringComparison.CurrentCultureIgnoreCase;
            double Score(Entry e)
            {
                double s = e.Name.Equals(query, any) ? 130 : e.Name.StartsWith(query, any) ? 100 : e.Name.Split(' ', '-', '.').Any(w => w.StartsWith(query, any)) ? 80 : Initials(e.Name).StartsWith(query, any) && query.Length > 1 ? 70 : e.Name.Contains(query, any) ? 50 : 0;
                if (s == 0 && e.Kind == EntryKind.Setting && query.Length > 2 && e.Target.Split(' ').Any(w => w.StartsWith(query, any))) s = 45;
                return s == 0 ? 0 : s + (e.Kind == EntryKind.App ? 8 + Math.Min(20, 6 * Math.Log2(1 + e.Uses)) : 0) - e.Name.Length * .05;
            }
            static string Initials(string n) => string.Concat(n.Split(' ', '-').Where(w => w.Length > 0).Select(w => w[0]));
            return Apps.Concat(Settings).Select(e => (e, s: Score(e))).Where(x => x.s > 0).OrderByDescending(x => x.s).Select(x => x.e).ToList();
        }

        // Files and folders by name, from the index Windows keeps anyway.
        static readonly object gate = new object(); static dynamic index; static bool indexMissed;
        public static Task<List<Entry>> FindFiles(string query, int most) => Samples != null ? Task.FromResult(Samples.Where(e => e.Name.Contains(query, StringComparison.OrdinalIgnoreCase)).Take(most).ToList()) : Background(() =>
        {
            var list = new List<Entry>(); var words = new string(query.Where(c => char.IsLetterOrDigit(c) || c == ' ' || c == '_').ToArray()).Split(' ', StringSplitOptions.RemoveEmptyEntries); if (words.Length == 0) return list;
            string sql = $"SELECT TOP {most} System.ItemPathDisplay, System.DateModified, System.ItemType FROM SystemIndex WHERE SCOPE='file:' AND {string.Join(" AND ", words.Select(w => $"CONTAINS(System.FileName, '\"{w}*\"')"))} AND System.ItemType <> '.lnk' ORDER BY System.DateModified DESC";
            lock (gate)
            {
                try
                {
                    if (index == null) { dynamic c = Activator.CreateInstance(Type.GetTypeFromProgID("ADODB.Connection")); c.Open("Provider=Search.CollatorDSO;Extended Properties='Application=Windows';"); index = c; }
                    dynamic r = index.Execute(sql);
                    while (!r.EOF)
                    {
                        string path = r.Fields[0].Value as string;
                        if (path != null) list.Add(new Entry { Kind = EntryKind.File, Id = path, Name = Path.GetFileName(path), Detail = Path.GetDirectoryName(path), LastUsed = r.Fields[1].Value is DateTime t ? t.ToLocalTime() : default });
                        r.MoveNext();
                    }
                    r.Close();
                }
                catch (Exception ex) when (ex is COMException || ex is Microsoft.CSharp.RuntimeBinder.RuntimeBinderException) { index = null; if (!indexMissed) Log.Error("file index", ex); indexMissed = true; } // the index may be off or restarting
            }
            return list;
        });

        static Task<T> Background<T>(Func<T> work) where T : new() => Task.Run(() => { try { return work(); } catch (Exception ex) { Log.Error("catalog", ex); return new T(); } });

        // ---- the user's own Start pins, brought over once

        public static Task<List<string>> WindowsPins() => Background(() =>
        {
            string file = Path.Combine(Path.GetTempPath(), "PillDock-start.json"); var ids = new List<string>();
            try
            {
                using (var p = Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe"), $"-NoProfile -NonInteractive -Command \"Export-StartLayout -Path '{file.Replace("'", "''")}'\"") { UseShellExecute = false, CreateNoWindow = true })) if (!p.WaitForExit(15000)) { p.Kill(); return ids; }
                if (!File.Exists(file)) return ids;
                string text = File.ReadAllText(file);
                if (text.TrimStart().StartsWith('<'))
                {
                    // Windows 10 writes its tiles, not a list of pins.
                    foreach (var tile in System.Xml.Linq.XDocument.Parse(text).Descendants())
                    {
                        string id = (string)tile.Attribute("AppUserModelID") ?? (string)tile.Attribute("DesktopApplicationID"), link = (string)tile.Attribute("DesktopApplicationLinkPath"); if (id == null && link == null) continue;
                        var app = Apps.FirstOrDefault(x => id != null ? x.Id.Equals(id, StringComparison.OrdinalIgnoreCase) : x.Name.Equals(Path.GetFileNameWithoutExtension(link), StringComparison.CurrentCultureIgnoreCase)); if (app != null && !ids.Contains(app.Id)) ids.Add(app.Id);
                    }
                    return ids;
                }
                using var j = JsonDocument.Parse(text);
                foreach (var pin in j.RootElement.GetProperty("pinnedList").EnumerateArray())
                {
                    Entry e = null;
                    if (pin.TryGetProperty("packagedAppId", out var a) || pin.TryGetProperty("desktopAppId", out a)) e = Apps.FirstOrDefault(x => x.Id.Equals(a.GetString(), StringComparison.OrdinalIgnoreCase));
                    else if (pin.TryGetProperty("desktopAppLink", out var l)) e = Apps.FirstOrDefault(x => x.Name.Equals(Path.GetFileNameWithoutExtension(l.GetString()), StringComparison.CurrentCultureIgnoreCase));
                    if (e != null && !ids.Contains(e.Id)) ids.Add(e.Id);
                }
            }
            finally { File.Delete(file); }
            return ids;
        });
    }

    // Who is signed in, and the ways to leave.
    static class Account
    {
        [DllImport("netapi32.dll", CharSet = CharSet.Unicode)] static extern int NetUserGetInfo(string server, string user, int level, out IntPtr info);
        [DllImport("netapi32.dll")] static extern int NetApiBufferFree(IntPtr p);
        [StructLayout(LayoutKind.Sequential)] struct USER10 { public IntPtr Name, Comment, UserComment, FullName; }
        [DllImport("user32.dll")] static extern bool LockWorkStation();
        [DllImport("powrprof.dll")] static extern bool SetSuspendState(bool hibernate, bool force, bool noWake);

        internal static string Called { get; set; } // in the pictures of the self-test nobody's own name is seen
        public static string Name
        {
            get
            {
                if (Called != null) return Called; if (NetUserGetInfo(null, Environment.UserName, 10, out var p) != 0) return Environment.UserName;
                try { var full = Marshal.PtrToStringUni(Marshal.PtrToStructure<USER10>(p).FullName); return string.IsNullOrWhiteSpace(full) ? Environment.UserName : full; } finally { NetApiBufferFree(p); }
            }
        }
        public static string Picture
        {
            get
            {
                using var id = System.Security.Principal.WindowsIdentity.GetCurrent(); using var k = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\AccountPicture\Users\" + id.User);
                var f = (k?.GetValue("Image192") ?? k?.GetValue("Image96")) as string; return f != null && File.Exists(f) ? f : null;
            }
        }
        static void Shutdown(string how) => Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "shutdown.exe"), how) { UseShellExecute = false, CreateNoWindow = true })?.Dispose();
        public static void Lock() => LockWorkStation();
        public static void Sleep() => Task.Run(() => SetSuspendState(false, false, false));
        public static void SignOut() => Shutdown("/l");
        public static void Restart() => Shutdown("/r /t 0");
        public static void TurnOff() => Shutdown("/s /hybrid /t 0");
    }
}
