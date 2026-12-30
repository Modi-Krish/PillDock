using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using Microsoft.Win32;
using PillDock.Overlays;

namespace PillDock.Dev
{
    // PC care, the timer, camera and microphone, and codes. Everything that is cleaned or switched here was made for this test, in folders and registry keys of
    // its own; nothing of the PC is touched.
    static partial class SelfTest
    {
        static async Task Care(App app, Display d, Action<int, int> to, int cx, int cy)
        {
            string ground = Path.Combine(folder, "ground"); if (Directory.Exists(ground)) Directory.Delete(ground, true); string local = Path.Combine(ground, "Local"), roaming = Path.Combine(ground, "Roaming"), temp = Path.Combine(ground, "Temp"), other = Path.Combine(ground, "Elsewhere"); const string Key = @"Software\PillDockTest";
            string Put(string at, int kb, int daysOld) { Directory.CreateDirectory(Path.GetDirectoryName(at)); File.WriteAllBytes(at, new byte[kb * 1024]); var t = DateTime.UtcNow.AddDays(-daysOld); File.SetCreationTimeUtc(at, t); File.SetLastWriteTimeUtc(at, t); return at; }
            (Cleaner.Local, Cleaner.Roaming, Cleaner.Temp, Cleaner.Kept, Cleaner.OnlyMine) = (local, roaming, temp, Path.Combine(ground, "kept"), true); Registry.CurrentUser.DeleteSubKeyTree(Key, false);
            try
            {
                string old = Put(Path.Combine(temp, "old.tmp"), 300, 20), fresh = Put(Path.Combine(temp, "new.tmp"), 40, 1), deep = Put(Path.Combine(temp, "gone app", "a", "b.dat"), 500, 30), mixed = Put(Path.Combine(temp, "live app", "old.dat"), 70, 30); Put(Path.Combine(temp, "live app", "now.dat"), 5, 0); string net = Put(Path.Combine(temp, ".net", "app", "x.dll"), 90, 40), secret = Put(Path.Combine(other, "photo.jpg"), 800, 90);
                Directory.CreateDirectory(Path.Combine(local, @"Vivaldi\User Data\Default")); File.WriteAllText(Path.Combine(local, @"Vivaldi\User Data\Default\Preferences"), "{}"); string page = Put(Path.Combine(local, @"Vivaldi\User Data\Default\Cache\data_1"), 900, 3), history = Put(Path.Combine(local, @"Vivaldi\User Data\Default\History"), 60, 3), shader = Put(Path.Combine(local, @"D3DSCache\x\y.val"), 200, 4), dump = Put(Path.Combine(local, @"CrashDumps\app.dmp"), 400, 2);
                foreach (var old2 in new[] { Path.Combine(temp, "gone app"), Path.Combine(temp, "gone app", "a") }) Directory.SetCreationTimeUtc(old2, DateTime.UtcNow.AddDays(-30)); bool link = false; try { Directory.CreateSymbolicLink(Path.Combine(temp, "shortcut"), other); link = true; } catch (IOException) { } catch (UnauthorizedAccessException) { } if (!link) report.AppendLine("skip: a link that leads elsewhere, Windows doesn't let this user make one");
                Check("only known places count", Cleaner.Allowed(temp) && Cleaner.Allowed(Path.Combine(local, "CrashDumps")) && !Cleaner.Allowed(other) && !Cleaner.Allowed(@"C:\") && !Cleaner.Allowed(@"C:\Windows") && !Cleaner.Allowed(Path.Combine(local, "..", "Elsewhere"))); Cleaner.Temp = other; Check("a temporary folder that isn't one is refused", !Cleaner.Allowed(other)); Cleaner.Temp = temp;
                using (var run = Registry.CurrentUser.CreateSubKey(Key + @"\Run")) { run.SetValue("Note taker", "\"" + Path.Combine(Environment.SystemDirectory, "notepad.exe") + "\" /tray"); run.SetValue("Sums", Path.Combine(Environment.SystemDirectory, "calc.exe") + " -quiet"); } (Launches.Base, Launches.OnlyMine, Launches.Folder) = (Key, true, Path.Combine(ground, "Startup"));

                App.Care(); var w = CareWindow.Open; Check("the window opens", w != null); w.Window.Place(d.Bounds.Left + 60, d.Bounds.Top + 60, (int)(1010 * d.Scale), (int)(680 * d.Scale)); await Until(() => w.Heaps.Count > 0, 9000); await Task.Delay(1500); var area = w.Window.Area; Shot("care", area);
                Check($"live numbers arrive (processor {w.Last?.Cpu:P0}, memory {w.Last?.Memory:P0}, {w.Last?.Cards.Count} graphics)", w.Last != null && w.Last.Memory is > .02 and < 1); Check($"a score between 0 and 100 ({CareWindow.Score})", CareWindow.Score is >= 5 and <= 100); Heap H(string k) => w.Heaps.FirstOrDefault(h => h.Key == k);
                Check($"old temporary files are found, new ones aren't ({H("temp")?.Count} files, {H("temp")?.Size / 1024} KB)", H("temp") is { Count: 2 } && H("temp").Size == 800 * 1024); Check("browser, graphics and crash notes too", H("vivaldi")?.Size == 900 * 1024 && H("graphics")?.Size == 200 * 1024 && H("crash")?.Size == 400 * 1024);
                w.Go("clean"); await Task.Delay(500); Shot("clean", area); Check($"it says how much ({w.Total})", w.Total == Meter.Size(2300 * 1024) + " can go"); void Press(ButtonBase b) => b.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent, b)); w.Picks["graphics"].IsChecked = false; Press(w.Picks["graphics"]); Check($"what isn't chosen doesn't count ({w.Total})", w.Total == Meter.Size(2100 * 1024) + " can go");
                Press(w.CleanNow); await Until(() => w.Said.Contains("free again"), 9000); await Until(() => w.Boxes.Count == 1, 5000); await Task.Delay(400); Shot("cleaned", area); Check($"cleaned ({w.Said})", !File.Exists(old) && !File.Exists(deep) && !File.Exists(page) && !File.Exists(dump) && !Directory.Exists(Path.Combine(temp, "gone app")));
                Check("everything else is untouched", File.Exists(fresh) && File.Exists(mixed) && File.Exists(net) && File.Exists(history) && File.Exists(shader) && File.Exists(secret)); Check("three files are kept", w.Boxes.Count == 1 && w.Boxes[0].box.Count == 3 && w.Boxes[0].box.Size == 1200 * 1024);
                File.WriteAllText(old, "a newer one"); Press(w.Boxes[0].back); await Until(() => File.Exists(deep), 5000); await Until(() => w.Boxes.Count == 1 && w.Boxes[0].box.Count == 1, 5000); Check($"put back where they were, and the newer file stays ({w.Said})", new FileInfo(deep).Length == 500 * 1024 && File.Exists(dump) && File.ReadAllText(old) == "a newer one" && w.Boxes.Count == 1);
                Press(w.Boxes[0].drop); await Task.Delay(200); Check("deleting for good asks first", Directory.Exists(w.Boxes[0].box.Folder)); var box = w.Boxes[0]; Press(box.drop); await Until(() => !Directory.Exists(box.box.Folder), 4000); Check("and then does it", !Directory.Exists(box.box.Folder));
                string past = Path.Combine(Cleaner.Kept, DateTime.Now.AddDays(-31).ToString("yyyy-MM-dd HH-mm-ss")), young = Path.Combine(Cleaner.Kept, DateTime.Now.AddDays(-29).ToString("yyyy-MM-dd HH-mm-ss")); foreach (var p in new[] { past, young }) { Directory.CreateDirectory(p); File.WriteAllText(Path.Combine(p, "list.json"), "[]"); } Cleaner.Expire(); Check("after thirty days a box goes by itself, not before", !Directory.Exists(past) && Directory.Exists(young));

                w.Go("start"); await Task.Delay(700); Shot("starts", area); Check($"it lists what starts with Windows ({string.Join(", ", w.Starts.Keys)})", w.Starts.Count == 2 && w.Starts.Values.All(s => s.IsChecked == true)); var sw = w.Starts["Sums"]; sw.IsChecked = false; Press(sw); byte First() { using var k = Registry.CurrentUser.OpenSubKey(Key + @"\Explorer\StartupApproved\Run"); return ((byte[])k?.GetValue("Sums"))?[0] ?? 0; }
                Check("switched off the way Windows does it", First() == 3 && Launches.All().Single(l => l.Entry == "Sums").On == false && Launches.All().Single(l => l.Entry == "Note taker").On); sw.IsChecked = true; Press(sw); Check("and on again", First() == 2 && Launches.All().All(l => l.On)); Check("command lines are read rightly", Launches.Program("C:\\Program Files\\A b\\c.exe --x") == "C:\\Program Files\\A b\\c.exe" && Launches.Program("\"C:\\x y\\z.exe\" -a") == "C:\\x y\\z.exe");
                w.Window.Close(); await Task.Delay(400); Check("closing it ends the measuring", CareWindow.Open == null);
            }
            finally { Registry.CurrentUser.DeleteSubKeyTree(Key, false); if (Directory.Exists(Path.Combine(temp, "shortcut"))) Directory.Delete(Path.Combine(temp, "shortcut")); }

            var bad = new Facts { Drives = new List<Drive> { new Drive { Root = "C:\\", Name = "a", Free = 3L << 30, All = 500L << 30 } }, Disks = new List<(string, string)> { ("SSD", "Warning") }, Junk = 9L << 30, Launches = 20, Memory = .95, Wear = .5, Restart = true }; var (low, _, why) = Doctor.Judge(bad); var (top, _, none) = Doctor.Judge(new Facts()); Check($"the score adds up ({low}, {top}), the worst comes first", top == 100 && none.Count == 0 && low == Math.Max(5, 100 - why.Sum(x => x.Cost)) && why[0].Cost == 25 && why.Count == 7);

            // ---- the timer in the pill
            Quiet.Reads = () => quiet; Quiet.Writes = v => { quiet = v; return true; }; quiet = "Microsoft.QuietHoursProfile.Unrestricted"; Quiet.Look(); await Task.Delay(200);
            var pill = app.Statuses[0]; to(SpotX(app), d.Bounds.Top); await Task.Delay(900); int wide = pill.PillArea.Width; var top2 = new RECT(cx - (int)(330 * d.Scale), d.Bounds.Top, cx + (int)(330 * d.Scale), d.Bounds.Top + (int)(680 * d.Scale)); Countdown.Start(TimeSpan.FromMinutes(25), true); await Task.Delay(700); Shot("timer", new RECT(top2.Left, top2.Top, top2.Right, top2.Top + (int)(110 * d.Scale)));
            Check($"a running timer stands in the pill ({Countdown.Words})", pill.PillArea.Width > wide + 20 && Countdown.Words is "25:00" or "24:59" or "24:58"); Check("concentrating switches do not disturb on", Quiet.On && Quiet.Until > DateTime.Now.AddMinutes(25)); string now = Countdown.Words; Countdown.Pause(); await Task.Delay(1300); string held = Countdown.Words; Countdown.Pause(); await Task.Delay(1200); Check($"a pause holds it ({held}, then {Countdown.Words})", Countdown.Words != held);
            Countdown.Stop(); await Task.Delay(400); Check("stopping it lets Windows speak again", !Quiet.On && pill.PillArea.Width == wide); await Quiet.Begin(null); Countdown.Start(TimeSpan.FromMinutes(1), true); Countdown.Stop(); await Task.Delay(300); Check("who wanted peace anyway keeps it", Quiet.On); await Quiet.Stop();
            bool rang = false; void Rang(bool f) => rang = !f; Countdown.Ended += Rang; Countdown.Start(TimeSpan.FromSeconds(1.5), false); await Until(() => rang, 4000); await Task.Delay(500); Countdown.Ended -= Rang; Check($"at the end it says so ({app.Moment.Text})", rang && app.Moment.IsOpen && app.Moment.Text.StartsWith("Time is up")); Shot("time-up", new RECT(top2.Left, top2.Top, top2.Right, top2.Top + (int)(160 * d.Scale))); app.Moment.Close();

            // ---- camera, microphone and codes
            Senses.Tell(new List<string> { @"C:\Program Files\Meet\meet.exe" }, new List<string> { @"C:\Program Files\Meet\meet.exe" }); await Task.Delay(600); Shot("senses", new RECT(top2.Left, top2.Top, top2.Right, top2.Top + (int)(160 * d.Scale))); Check($"camera and microphone show while they are used ({app.Moment.Text})", pill.PillArea.Width > wide + 20 && app.Moment.Text == "Camera in use | meet"); Senses.Tell(new List<string>(), new List<string>()); await Task.Delay(500); Check("and go afterwards", pill.PillArea.Width == wide); app.Moment.Close();
            foreach (var (t, b, want) in new[] { ("Messages", "482913 is your verification code", "482913"), ("Bank", "Your OTP is 7731. Don't share it.", "7731"), ("Mail", "Use code 482-913 to sign in", "482913"), ("Shop", "Your parcel 48291374 ships today", null), ("Shopping", "50% off until 2026", null), ("Bank", "OTP 4411 for Rs 2500 at 5512", null), ("Plan", "The code freeze begins in 2027", null), ("Ann", "Call me on +49 170 482913", null) }) Check($"\"{b}\" holds {want ?? "no code"}", Codes.In(t, b) == want);
            SystemInfo.Samples = new List<Notice> { new Notice { Id = 1, App = "Messages", Title = "Verification", Body = "482913 is your verification code", Time = DateTimeOffset.Now } }; var spots = pill.TestCenters(); to(spots[2].X, spots[2].Y); ClickAt(pill, spots[2], 0x201, 0x202); await Task.Delay(900); var p2 = pill.Panel.Content as NoticePanel; Check("the date panel has the timer and the code", p2?.Timer != null && p2.FirstCode != null); Shot("panel", top2);
            if (Environment.GetEnvironmentVariable("PILLDOCK_TEST_BARE") == null) report.AppendLine("skip: copying the code, somebody uses this clipboard"); else if (p2?.FirstCode is Button copy) { copy.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent, copy)); await Task.Delay(200); bool got = false; try { got = System.Windows.Clipboard.GetText() == "482913"; } catch (System.Runtime.InteropServices.COMException) { } Check("one click copies it, and it isn't remembered", got && Clips.Private(System.Windows.Clipboard.GetDataObject())); System.Windows.Clipboard.Clear(); }
            if (p2?.Timer is TimerCard card) { card.Choices[0].RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent, card.Choices[0])); await Task.Delay(400); Check($"a click starts it ({card.Time})", Countdown.On && card.Running && !Countdown.Focus); Shot("panel-timer", top2); card.End.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent, card.End)); await Task.Delay(200); Check("and another stops it", !Countdown.On && !card.Running); }
            pill.Panel?.Close(true); SystemInfo.Samples = null; to(cx, cy);
        }
        static string quiet;
    }
}
