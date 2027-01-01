using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Threading.Tasks;
using Microsoft.Win32;
using PillDock.Overlays;

namespace PillDock.Phone
{
    // The Android app and this PC: switched on and off with the setting, and what one sees of it here.
    static class Phones
    {
        static Host host; static Trust trust; static Moment moment; static SystemInfo info; static bool failed; static Radio radio; static bool byRadio, tuning;
        public static event Action Changed; public static string Problem { get; private set; }

        public static List<Paired> All => host == null ? new List<Paired>() : trust.Phones;
        public static string Code => host == null ? null : trust.Code; public static DateTime Until => trust?.Until ?? default;
        public static bool IsHere(string id) => host?.IsHere(id) == true; public static int Waiting(string id) => host?.Waiting(id) ?? 0;
        public static void BeginPairing() { if (host != null) trust.Begin(); } public static void EndPairing() { if (trust?.Pairing == true) trust.End(); }
        public static void Forget(string id) { host?.Forget(id); Changed?.Invoke(); }

        // Called whenever a setting has changed, so mostly there is nothing to do.
        public static void Apply(Settings settings, Moment show, SystemInfo info)
        {
            bool on = settings.PhoneRemote, bluetooth = settings.PhoneBluetooth; moment = show; Phones.info = info; byRadio = bluetooth; if (!on) { failed = false; Stop(); return; } if (host != null) Tune(); if (host != null || failed) return; Problem = null;
            try
            {
                if (trust == null) { trust = new Trust(Certificate(), Store.Read<List<Paired>>("phones.json"), all => Store.Write("phones.json", all)); trust.Changed += () => Changed?.Invoke(); }
                var h = new Host(trust, new Hands(info, settings), () => Files.Places.Own().FirstOrDefault(p => p.name == "Downloads").path ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads"), Environment.MachineName);
                h.Trouble += ex => Log.Error("phone", ex);
                h.Came += name => Tell("phone", "\uE8EA", name, "Connected", null, true); h.Went += name => Changed?.Invoke();
                h.Received += (name, file) => Tell("phone file", "\uE896", Path.GetFileName(file), "From " + name, () => Files.FilesApp.Launch(Path.GetDirectoryName(file), file), true); h.Watched += (name, begins) => Tell("phone screen", "\uE7F4", name, begins ? "Sees this screen now" : "No longer sees this screen", null, false); h.Delivered += (name, file) => Tell("phone file", "\uE898", file, "Sent to " + name, null, true);
                try { h.Start(); } catch { h.Dispose(); throw; } host = h; SystemEvents.SessionSwitch += Switched; info.Changed += Stirred; info.Media.Changed += Stirred; Tune();
            }
            catch (Exception ex) when (ex is SocketException || ex is CryptographicException || ex is IOException || ex is UnauthorizedAccessException)
            {
                failed = true; Log.Error("phone", ex); Problem = ex is SocketException ? "Another program uses the same way into this PC. Close it, then switch this off and on again." : "Windows didn't let PillDock make its key. Switch this off and on again.";
            }
            Changed?.Invoke();
        }
        public static void Stop() { if (host == null) return; SystemEvents.SessionSwitch -= Switched; info.Changed -= Stirred; info.Media.Changed -= Stirred; trust.End(); radio?.Dispose(); radio = null; host.Dispose(); host = null; Changed?.Invoke(); }
        static void Stirred() { host?.TellState(); Tune(); }

        // Bluetooth comes and goes: it may be switched off, or its stick pulled out. Called on the thread of the windows, as everything here is.
        public static bool Radio => radio != null;
        static async void Tune()
        {
            bool want = host != null && byRadio && info.BluetoothOn; if (tuning || want == (radio != null)) return; if (!want) { radio.Dispose(); radio = null; if (host != null) host.Radio = null; Changed?.Invoke(); return; }
            tuning = true; var h = host; Radio r = null;
            try { r = await Phone.Radio.Open(h.Welcome); } catch (Exception ex) { Log.Error("bluetooth", ex); byRadio = false; } // not every Bluetooth can do this; asked again with the next change of a setting
            finally { tuning = false; }
            if (r == null) { byRadio = false; return; } if (host != h || !info.BluetoothOn) { r.Dispose(); Tune(); return; } radio = r; h.Radio = r.Address; Changed?.Invoke();
        }
        static void Switched(object s, SessionSwitchEventArgs e) { if (e.Reason is SessionSwitchReason.SessionLock or SessionSwitchReason.SessionUnlock) host?.TellLocked(e.Reason == SessionSwitchReason.SessionLock); }

        static void Tell(string kind, string glyph, string title, string more, Action click, bool good) { Changed?.Invoke(); System.Windows.Application.Current?.Dispatcher.BeginInvoke(new Action(() => moment?.Show(kind, glyph, title, more, null, click, good, click == null ? 2200 : 6000, true))); }

        // Which files go to the phone.
        public static void Pick(Paired p)
        {
            var d = new OpenFileDialog { Multiselect = true, Title = "Send to " + p.Name }; Native.MayComeForward(); if (d.ShowDialog() != true || host == null) return; host.Send(p.Id, d.FileNames); Changed?.Invoke();
            if (!host.IsHere(p.Id)) Tell("phone file", "\uE8EA", d.FileNames.Length == 1 ? Path.GetFileName(d.FileNames[0]) : $"{d.FileNames.Length} files", $"Open PillDock on {p.Name} to get {(d.FileNames.Length == 1 ? "it" : "them")}", null, false);
        }

        internal static void SendForTest(string id, string file) => host.Send(id, new[] { file });

        // Made once. Windows keeps it locked with this user's own password, so a copy of the file is worth nothing elsewhere.
        static X509Certificate2 Certificate()
        {
            string file = Store.File("phones.key");
            if (File.Exists(file)) try { return Open(ProtectedData.Unprotect(File.ReadAllBytes(file), null, DataProtectionScope.CurrentUser)); } catch (CryptographicException ex) { Log.Error("phone key", ex); } // from another PC or user: the phones have to be paired anew
            var pfx = Trust.NewCertificate(); File.WriteAllBytes(file, ProtectedData.Protect(pfx, null, DataProtectionScope.CurrentUser)); return Open(pfx);
            static X509Certificate2 Open(byte[] pfx) => new X509Certificate2(pfx, (string)null, X509KeyStorageFlags.UserKeySet); // Windows can't answer a connection with a key that is only in memory
        }
    }
}
