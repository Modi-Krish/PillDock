using System;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace PillDock
{
    // What the last look at GitHub found. Written by the helper, read by the app.
    sealed class UpdateState { public DateTime Checked { get; set; } public string Latest { get; set; } public string Notes { get; set; } public string Error { get; set; } public long Size { get; set; } public bool Ready { get; set; } public bool Arm { get; set; } public string Skip { get; set; } public string From { get; set; } public DateTime Updated { get; set; } }

    // Keeps PillDock up to date from its own GitHub releases. Asking and downloading happen in a second PillDock process that lives for a few seconds,
    // so the app itself never carries the network code around. The new file is checked against the fingerprint GitHub publishes, waits until nobody
    // uses the PC, and takes over from the running copy; if it doesn't come up properly, the old one returns.
    static class Updater
    {
        public const string Argument = "--update", Page = "https://github.com/Modi-Krish/PillDock", Site = "https://modi-krish.github.io/PillDock/"; const string Feed = "https://api.github.com/repos/Modi-Krish/PillDock/releases/latest", Alive = "PillDock.Alive", Successor = "PillDock.Successor"; public const string Takeover = "--takeover";
        static readonly string file = Store.File("update.json");
        static string Exe => Environment.ProcessPath; static string Beside(string name) => Path.Combine(Path.GetDirectoryName(Exe), name);
        static string Fresh => Beside("PillDock.new"); static string Part => Beside("PillDock.part"); static string Old => Beside("PillDock.old");

        public static UpdateState State { get; private set; } = Load(); public static bool Busy { get; private set; } public static event Action Changed;
        // On an ARM PC the version made for it counts as new too, even with the same number.
        public static bool Newer => Setup.Parse(State.Latest) > Setup.Parse(Setup.Version) || State.Arm && Pc.WrongKind && Setup.Parse(State.Latest) == Setup.Parse(Setup.Version);
        public static bool Ready => State.Ready && Newer && State.Skip != State.Latest && File.Exists(Fresh);
        public static double Progress { get { try { return State.Size > 0 && File.Exists(Part) ? Math.Min(1, new FileInfo(Part).Length / (double)State.Size) : 0; } catch (IOException) { return 0; } } }
        // Only the published single file can replace itself, and only where it may write.
        public static bool CanInstall { get { if (!Setup.OneFile) return false; try { var t = Beside("PillDock.try"); File.WriteAllText(t, ""); File.Delete(t); return true; } catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { return false; } } }

        static UpdateState Load() { try { if (File.Exists(file)) return JsonSerializer.Deserialize<UpdateState>(File.ReadAllText(file)) ?? new UpdateState(); } catch (Exception ex) when (ex is IOException || ex is JsonException || ex is UnauthorizedAccessException) { } return new UpdateState(); }
        static void Save(UpdateState s) { try { File.WriteAllText(file + ".tmp", JsonSerializer.Serialize(s, new JsonSerializerOptions { WriteIndented = true })); File.Move(file + ".tmp", file, true); } catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { Log.Error("update state", ex); } }

        // ---- in the app

        public static async Task Check(bool download)
        {
            if (Busy) return; Busy = true; Changed?.Invoke();
            try { using var p = Process.Start(new ProcessStartInfo(Exe, $"{Argument} {(download && CanInstall ? "get" : "look")}") { UseShellExecute = false, CreateNoWindow = true }); await p.WaitForExitAsync(); }
            catch (System.ComponentModel.Win32Exception ex) { Log.Error("update", ex); }
            State = Load(); Busy = false; Changed?.Invoke();
        }

        public static void SayAlive() { if (EventWaitHandle.TryOpenExisting(Alive, out var e)) { e.Set(); e.Dispose(); } }
        // The new version is up and running: tidy up and remember when it came.
        public static void Arrived(bool updated)
        {
            if (updated)
            {
                State.Updated = DateTime.Now; State.Ready = false; Save(State); if (Setup.Installed) Setup.Register();
                SayAlive();
            }
            Task.Delay(updated ? 15000 : 3000).ContinueWith(t => { foreach (var f in Ready ? new[] { Old, Part } : new[] { Old, Part, Fresh, Beside("PillDock.next"), Beside("PillDock.bad") }) try { File.Delete(f); } catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { } });
        }

        // ---- changing over. The running program reads parts of itself from its own file, so that file must stay until it has ended. That is why the new
        // version does the work: it starts from beside the old one, shows that it can run, waits for the old one to end, and then takes its place.

        public static async Task<bool> Offer()
        {
            using var ready = new EventWaitHandle(false, EventResetMode.ManualReset, Successor); Process p = null; bool able = false;
            try { p = Process.Start(new ProcessStartInfo(Fresh, $"{Takeover} {Environment.ProcessId} \"{Exe}\"") { UseShellExecute = false, CreateNoWindow = true }); await Task.Run(() => { for (int i = 0; i < 1200 && !able && !p.HasExited; i++) able = ready.WaitOne(100); able = able || ready.WaitOne(0); }); } catch (System.ComponentModel.Win32Exception ex) { Log.Error("update start", ex); }
            if (able) return true;
            try { if (p?.HasExited == false) p.Kill(true); } catch (Exception ex) when (ex is InvalidOperationException || ex is System.ComponentModel.Win32Exception) { }
            Log.Error("update", new InvalidOperationException($"version {State.Latest} can't run here; staying with {Setup.Version}")); State.Skip = State.Latest; State.Ready = false; Save(State); try { File.Delete(Fresh); } catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { } Changed?.Invoke(); return false;
        }

        // Runs in the new version, started from PillDock.new.
        public static void Succeed(int old, string exe)
        {
            string was = Path.Combine(Path.GetDirectoryName(exe), "PillDock.old"); var s = Load(); string from = null; try { from = Setup.Parse(FileVersionInfo.GetVersionInfo(exe).FileVersion).ToString(3); } catch (IOException) { }
            // Everything that takes time, or could go wrong, happens while the old version still runs: unpacking, the virus scanner's look, and a first try.
            string next = Path.Combine(Path.GetDirectoryName(exe), "PillDock.next"); try { Bundle.Unpack(Exe, next); if (!Setup.Answers(next)) throw new InvalidDataException("the unpacked file doesn't run"); } catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is InvalidDataException || ex is System.ComponentModel.Win32Exception) { Log.Error("update prepare", ex); try { File.Delete(next); } catch (Exception) { } return; }
            Process before = null; try { before = Process.GetProcessById(old); } catch (ArgumentException) { } if (EventWaitHandle.TryOpenExisting(Successor, out var ready)) { ready.Set(); ready.Dispose(); }
            if (before?.WaitForExit(60000) == false) return; // it changed its mind; everything stays as it was
            using var alive = new EventWaitHandle(false, EventResetMode.ManualReset, Alive); Process p = null; bool up = false;
            try
            {
                File.Delete(was); File.Move(exe, was); File.Move(next, exe); s.From = from; s.Ready = false; Save(s);
                // A virus scanner may still be looking at the file that was just written.
                for (int i = 0; p == null; i++) try { p = Process.Start(new ProcessStartInfo(exe, "--updated") { UseShellExecute = false }); } catch (System.ComponentModel.Win32Exception ex) when (i < 8 && ex.NativeErrorCode is 5 or 32) { Thread.Sleep(700); }
                for (int i = 0; i < 450 && !up && !p.HasExited; i++) up = alive.WaitOne(100);
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is System.ComponentModel.Win32Exception) { Log.Error("update changeover", ex); }
            if (up) return;
            Log.Error("update", new InvalidOperationException($"version {s.Latest} did not come up; back to {from}")); try { if (p?.HasExited == false) { p.Kill(true); p.WaitForExit(5000); } } catch (Exception ex) when (ex is InvalidOperationException || ex is System.ComponentModel.Win32Exception) { }
            // Its helper process may still hold the file. A file in use can't be deleted, but it can be moved aside.
            foreach (var x in Process.GetProcessesByName("PillDock")) using (x) try { if (x.Id != Environment.ProcessId && string.Equals(x.MainModule.FileName, exe, StringComparison.OrdinalIgnoreCase)) { x.Kill(); x.WaitForExit(3000); } } catch (Exception ex) when (ex is InvalidOperationException || ex is System.ComponentModel.Win32Exception) { }
            if (File.Exists(was)) for (int i = 0; i < 20; i++) try { if (File.Exists(exe)) File.Move(exe, Path.Combine(Path.GetDirectoryName(exe), "PillDock.bad"), true); File.Move(was, exe); break; } catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { if (i == 19) Log.Error("update undo", ex); Thread.Sleep(300); }
            s = Load(); s.Skip = s.Latest; s.Ready = false; Save(s); try { Process.Start(new ProcessStartInfo(exe, "--quiet") { UseShellExecute = false })?.Dispose(); } catch (System.ComponentModel.Win32Exception) { NativeTaskbar.Restore(true); }
        }

        // ---- in the helper

        public static void Work(bool download)
        {
            var s = Load(); try { Fetch(s, download).GetAwaiter().GetResult(); s.Error = null; }
            catch (Exception ex) when (ex is HttpRequestException || ex is TaskCanceledException || ex is IOException || ex is JsonException || ex is InvalidDataException || ex is UnauthorizedAccessException || ex is System.Collections.Generic.KeyNotFoundException) { s.Error = ex is HttpRequestException || ex is TaskCanceledException ? "GitHub couldn't be reached" : ex is JsonException || ex is System.Collections.Generic.KeyNotFoundException ? "GitHub gave an unexpected answer" : ex.Message; if (!(ex is HttpRequestException || ex is TaskCanceledException)) Log.Error("update", ex); try { File.Delete(Part); } catch (IOException) { } }
            s.Checked = DateTime.Now; Save(s);
        }

        static async Task Fetch(UpdateState s, bool download)
        {
            // The self-test may point this at its own small server on this PC, and nowhere else.
            string feed = Environment.GetEnvironmentVariable("PILLDOCK_TEST_FEED") is string t && t.StartsWith("http://127.0.0.1:") ? t : Feed; bool test = feed != Feed;
            using var web = new HttpClient { Timeout = TimeSpan.FromMinutes(20) }; web.DefaultRequestHeaders.UserAgent.ParseAdd("PillDock"); using var brief = new CancellationTokenSource(TimeSpan.FromSeconds(25));
            using var j = JsonDocument.Parse(await web.GetStringAsync(feed, brief.Token)); var r = j.RootElement; string latest = r.GetProperty("tag_name").GetString().TrimStart('v', 'V'); s.Latest = latest; s.Notes = r.TryGetProperty("body", out var b) ? b.GetString() : null; s.Ready = false;
            JsonElement? Called(string name) { foreach (var a in r.GetProperty("assets").EnumerateArray()) if (a.GetProperty("name").GetString() == name) return a; return null; }
            var arm = Pc.Arm ? Called("PillDock-arm64.exe") : null; s.Arm = arm != null;
            int newer = Setup.Parse(latest).CompareTo(Setup.Parse(Setup.Version)); if (newer < 0 || newer == 0 && !(Pc.WrongKind && s.Arm) || s.Skip == latest) return;
            if ((arm ?? (Pc.Arm && !Pc.WrongKind ? null : Called("PillDock.exe"))) is not JsonElement x) throw new InvalidDataException("The new version isn't ready to download yet");
            string url = x.GetProperty("browser_download_url").GetString(), digest = x.TryGetProperty("digest", out var g) ? g.GetString() : null; s.Size = x.GetProperty("size").GetInt64();
            if (!test && !url.StartsWith(Page + "/releases/download/", StringComparison.Ordinal)) throw new InvalidDataException("The download is not where it should be"); if (digest?.StartsWith("sha256:") != true) throw new InvalidDataException("The download has no fingerprint to check");
            if (!download) return; string want = digest.Substring(7); if (File.Exists(Fresh) && await Print(Fresh) == want) { s.Ready = true; return; } // already here from last time
            Save(s); // lets the app show how far it is
            using (var from = await web.GetStreamAsync(url)) using (var to = new FileStream(Part, FileMode.Create, FileAccess.Write, FileShare.Read)) await from.CopyToAsync(to);
            if (new FileInfo(Part).Length != s.Size || await Print(Part) != want) throw new InvalidDataException("The download arrived damaged and was thrown away");
            if (!test && Setup.Parse(FileVersionInfo.GetVersionInfo(Part).FileVersion) != Setup.Parse(latest)) throw new InvalidDataException("The download is a different version than promised");
            File.Move(Part, Fresh, true); s.Ready = true;
        }
        static async Task<string> Print(string path) { using var f = File.OpenRead(path); using var h = SHA256.Create(); return Convert.ToHexString(await h.ComputeHashAsync(f)).ToLowerInvariant(); }
    }
}
