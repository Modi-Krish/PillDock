using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Threading;
using Microsoft.Win32;

namespace PillDock
{
    // Which programs use the microphone or the camera right now. Windows writes that down for its own privacy page; here it is read whenever Windows changes it.
    sealed class Senses : IDisposable
    {
        [DllImport("advapi32.dll")] static extern int RegNotifyChangeKeyValue(Microsoft.Win32.SafeHandles.SafeRegistryHandle k, bool below, uint what, SafeHandle e, bool later);
        internal static string Base = @"Software\Microsoft\Windows\CurrentVersion\CapabilityAccessManager\ConsentStore"; // the self-test has a list of its own
        readonly Dispatcher ui = Dispatcher.CurrentDispatcher; readonly ManualResetEvent stop = new ManualResetEvent(false); static string was = "";
        public static IReadOnlyList<string> Camera { get; private set; } = Array.Empty<string>(); public static IReadOnlyList<string> Microphone { get; private set; } = Array.Empty<string>();
        public static event Action Changed; public static event Action<bool, string> Began; // true for the camera, and the program

        public Senses()
        {
            new Thread(() =>
            {
                try
                {
                    using var k = Registry.CurrentUser.OpenSubKey(Base); if (k == null) return; using var news = new AutoResetEvent(false);
                    while (true) { if (RegNotifyChangeKeyValue(k.Handle, true, 5, news.SafeWaitHandle, true) != 0) return; var cam = Using(k, "webcam"); var mic = Using(k, "microphone"); ui.BeginInvoke(new Action(() => Take(cam, mic))); if (WaitHandle.WaitAny(new WaitHandle[] { stop, news }) == 0) return; Thread.Sleep(120); } // it writes several values for one change
                }
                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is System.Security.SecurityException || ex is ObjectDisposedException) { Log.Error("senses", ex); }
            }) { IsBackground = true, Name = "Senses" }.Start();
        }

        // In use means: it has a beginning and no end yet.
        static List<string> Using(RegistryKey k, string what)
        {
            var list = new List<string>(); using var all = k.OpenSubKey(what); if (all == null) return list; void Look(RegistryKey at, bool plain) { foreach (var n in at.GetSubKeyNames()) { if (n == "NonPackaged") continue; using var a = at.OpenSubKey(n); if (a?.GetValue("LastUsedTimeStart") is long from && from > 0 && a.GetValue("LastUsedTimeStop") is long to && to == 0) list.Add(plain ? n.Replace('#', '\\') : n); } }
            Look(all, false); using var other = all.OpenSubKey("NonPackaged"); if (other != null) Look(other, true); return list.Where(p => !string.Equals(p, Environment.ProcessPath, StringComparison.OrdinalIgnoreCase)).ToList();
        }
        void Take(List<string> cam, List<string> mic) { if (!stop.WaitOne(0)) Tell(cam, mic); }
        internal static void Tell(List<string> cam, List<string> mic)
        {
            string now = string.Join("|", cam) + "/" + string.Join("|", mic); if (now == was) return; was = now; var newCam = cam.Except(Camera).ToList(); var newMic = mic.Except(Microphone).ToList(); Camera = cam; Microphone = mic; Changed?.Invoke();
            if (newCam.Count > 0) Began?.Invoke(true, Name(newCam[0])); else if (newMic.Count > 0) Began?.Invoke(false, Name(newMic[0]));
        }
        public static string Name(string who)
        {
            if (who.Contains('\\')) { try { if (File.Exists(who)) { var d = System.Diagnostics.FileVersionInfo.GetVersionInfo(who).FileDescription; if (!string.IsNullOrWhiteSpace(d)) return d.Trim(); } } catch (IOException) { } return Path.GetFileNameWithoutExtension(who); }
            return Catalog.Apps.FirstOrDefault(a => a.Id?.StartsWith(who, StringComparison.OrdinalIgnoreCase) == true)?.Name ?? who.Split('_')[0].Split('.').Last();
        }
        public void Dispose() => stop.Set();
    }

    // Finds the code in "482913 is your verification code", so that it can be copied with one click. Years, prices and phone numbers are none.
    static class Codes
    {
        static readonly System.Text.RegularExpressions.Regex number = new(@"(?<![\d.,:/+\-#])(\d{3}[ \-]\d{3}|\d{4,8})(?![\d/:]|[.,]\d)", System.Text.RegularExpressions.RegexOptions.Compiled);
        static readonly System.Text.RegularExpressions.Regex words = new(@"\b(code|codes|otp|pin|passcode|verification|verify|one[- ]time|2fa|log-?in|sign[- ]in|kod|código|codice)\b|код|कोड|ओटीपी|验证码|認証|인증", System.Text.RegularExpressions.RegexOptions.Compiled | System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        public static string In(string title, string body)
        {
            string all = title + "\n" + body; if (!words.IsMatch(all)) return null; var found = number.Matches(all).Select(m => m.Value).Where(v => !(v.Length == 4 && int.Parse(v) is >= 1990 and <= 2035)).Distinct().ToList(); return found.Count == 1 ? new string(found[0].Where(char.IsDigit).ToArray()) : null; // two of them: nobody knows which
        }
        public static string Nice(string code) => code.Length == 6 ? code[..3] + " " + code[3..] : code;

        // The last one that came, for a few minutes or until it was copied. It is only ever kept in memory.
        static readonly DispatcherTimer end = new DispatcherTimer(); public static string Last { get; private set; } public static bool Taken { get; private set; } public static event Action Changed;
        static Codes() { end.Tick += (s, e) => Forget(); }
        static void Keep(double seconds) { end.Stop(); end.Interval = TimeSpan.FromSeconds(seconds); end.Start(); Changed?.Invoke(); }
        public static void Heard(string title, string body) { if (In(title, body) is not string code) return; Last = code; Taken = false; Keep(180); }
        public static void Forget() { end.Stop(); if (Last == null) return; Last = null; Taken = false; Changed?.Invoke(); }
        // Marked so that neither Windows nor PillDock keeps it in the list of copied things.
        public static void Copy(string code)
        {
            try { var d = new System.Windows.DataObject(System.Windows.DataFormats.UnicodeText, code); d.SetData("ExcludeClipboardContentFromMonitorProcessing", new MemoryStream(new byte[4])); d.SetData("CanIncludeInClipboardHistory", new MemoryStream(new byte[4])); System.Windows.Clipboard.SetDataObject(d, true); if (code == Last) { Taken = true; Keep(2.2); } } catch (COMException ex) { Log.Error("code", ex); }
        }
    }
}
