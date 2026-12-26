using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Controls;
using System.Windows.Input;
using PillDock.Files;

namespace PillDock.Dev
{
    // Everything that changes files, checked byte for byte in a folder of its own.
    static partial class FilesTest
    {
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool DefineDosDevice(uint flags, string name, string to);
        [DllImport("kernel32.dll", SetLastError = true)] static extern bool DeviceIoControl(Microsoft.Win32.SafeHandles.SafeFileHandle h, uint code, IntPtr i, int a, IntPtr o, int b, out int got, IntPtr v);

        static Dictionary<string, string> Tree(string top, bool times = true)
        {
            var all = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase); var o = new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = FileAttributes.ReparsePoint };
            foreach (var f in new DirectoryInfo(top).EnumerateFileSystemInfos("*", o)) { string rel = Path.GetRelativePath(top, f.FullName); if (f is FileInfo i) { using var r = i.OpenRead(); all[rel] = Convert.ToHexString(SHA256.HashData(r)) + (times ? "|" + i.LastWriteTimeUtc.Ticks : "") + "|" + (i.Attributes & (FileAttributes.Hidden | FileAttributes.ReadOnly)); } else all[rel] = "folder" + (times ? "|" + f.LastWriteTimeUtc.Ticks : ""); }
            return all;
        }
        static string Diff(Dictionary<string, string> a, Dictionary<string, string> b) { var d = a.Keys.Union(b.Keys).Where(k => a.GetValueOrDefault(k) != b.GetValueOrDefault(k)).ToList(); return d.Count == 0 ? "" : $"{d.Count} differ, such as {string.Join(", ", d.Take(3).Select(k => $"{k} [{a.GetValueOrDefault(k)?[..Math.Min(30, a[k].Length)] ?? "missing"} / {b.GetValueOrDefault(k)?[..Math.Min(30, b[k].Length)] ?? "missing"}]"))}"; }
        static void Same(Dictionary<string, string> a, Dictionary<string, string> b, string what) { var d = Diff(a, b); Check(d.Length == 0, what + (d.Length > 0 ? ": " + d : $" ({a.Count} things)")); }

        static Dictionary<string, string> Files_(Dictionary<string, string> t) => new Dictionary<string, string>(t.Where(x => !x.Value.StartsWith("folder")));

        static async Task Work(FilesWindow w)
        {
            string top = Path.Combine(w.Folder, "work"), src = Path.Combine(top, "source"), dst = Path.Combine(top, "goal"); void Tidy() { Bin.Destroy(Bin.Read().Where(t => Names.Inside(t.From, top)).ToList(), new Job()); if (!Directory.Exists(top)) return; foreach (var f in Directory.EnumerateFiles(top, "*", new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = FileAttributes.ReparsePoint })) File.SetAttributes(f, FileAttributes.Normal); Directory.Delete(top, true); }
            await Task.Run(Tidy); Directory.CreateDirectory(src); Directory.CreateDirectory(dst); var rnd = new Random(5);
            string asked = null; int answer = 0; w.Asked += t => { asked = t; w.Window.Source.Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Background, new Action(() => w.Answer(answer))); }; int binBefore = Bin.Read().Count;
            await Task.Run(() =>
            {
                for (int i = 0; i < 700; i++) { var d = Path.Combine(src, $"part {i % 9}", i % 3 == 0 ? "deeper ünï 日本" : ""); Directory.CreateDirectory(d); var b = new byte[rnd.Next(0, 9000)]; rnd.NextBytes(b); var f = Path.Combine(d, $"small {i}.dat"); File.WriteAllBytes(f, b); File.SetLastWriteTimeUtc(f, new DateTime(2020, 1, 1).AddMinutes(i)); }
                foreach (var (n, size) in new[] { ("middle.bin", 700_000), ("large.bin", 9_000_000), ("huge.bin", 150_000_000) }) { var b = new byte[size]; rnd.NextBytes(b); File.WriteAllBytes(Path.Combine(src, n), b); }
                Directory.CreateDirectory(Path.Combine(src, "empty")); File.WriteAllText(Path.Combine(src, "read only.txt"), "r"); File.SetAttributes(Path.Combine(src, "read only.txt"), FileAttributes.ReadOnly); File.WriteAllText(Path.Combine(src, "hidden.txt"), "h"); File.SetAttributes(Path.Combine(src, "hidden.txt"), FileAttributes.Hidden);
                var far = src; while (far.Length < 330) far = Path.Combine(far, "a rather long folder name to go deep"); Directory.CreateDirectory(far); File.WriteAllText(Path.Combine(far, "deep.txt"), "deep"); File.WriteAllText(Path.Combine(src, "from the web.txt"), "w"); File.WriteAllText(Path.Combine(src, "from the web.txt:Zone.Identifier"), "[ZoneTransfer]\r\nZoneId=3"); File.WriteAllBytes(Path.Combine(src, "nothing.txt"), Array.Empty<byte>());
                foreach (var d in Directory.GetDirectories(src, "*", SearchOption.AllDirectories)) Directory.SetLastWriteTimeUtc(d, new DateTime(2021, 5, 5));
            });
            var truth = await Task.Run(() => Tree(src)); lines.Add($"      made {truth.Count} things"); w.View.Go(top); await Task.Delay(500);

            var c = Stopwatch.StartNew(); await w.TakeNow(new[] { src }, dst, false); lines.Add($"      copied in {c.ElapsedMilliseconds} ms"); string copy = Path.Combine(dst, "source"); Same(truth, await Task.Run(() => Tree(copy)), "a copied folder is the same, byte for byte, with times and marks"); Check(File.ReadAllText(Path.Combine(copy, "from the web.txt:Zone.Identifier")).Contains("ZoneId=3"), "the mark “from the internet” comes along"); Same(truth, await Task.Run(() => Tree(src)), "the original is untouched");
            answer = 2; File.WriteAllText(Path.Combine(copy, "middle.bin"), "mine"); await w.TakeNow(new[] { src }, dst, false); Check(asked?.Contains("already there") == true && File.ReadAllText(Path.Combine(copy, "middle.bin")) == "mine", "Skip leaves what is there"); asked = null;
            answer = 1; await w.TakeNow(new[] { src }, dst, false); Same(Files_(truth), Files_(await Task.Run(() => Tree(copy))), "Replace brings every file up to date, also a read-only one"); File.SetAttributes(Path.Combine(copy, "read only.txt"), FileAttributes.Normal); Directory.Delete(copy, true); await w.TakeNow(new[] { src }, dst, false); Check(!Directory.EnumerateFiles(dst, "*" + FastCopy.Unfinished, SearchOption.AllDirectories).Any(), "no half files are left");
            answer = 0; var one = Path.Combine(src, "middle.bin"); await w.TakeNow(new[] { one }, copy, false); Check(File.Exists(Path.Combine(copy, "middle (2).bin")) && new FileInfo(Path.Combine(copy, "middle (2).bin")).Length == 700_000, "Keep both gives the new one another name"); await Undo.Take(); await Until(() => !File.Exists(Path.Combine(copy, "middle (2).bin"))); Check(!File.Exists(Path.Combine(copy, "middle (2).bin")) && File.Exists(Path.Combine(copy, "middle.bin")), "Undo takes only the copy away");
            await w.TakeNow(new[] { one }, src, false); Check(File.Exists(Path.Combine(src, "middle - Copy.bin")), "copying to the same place makes “- Copy”"); File.Delete(Path.Combine(src, "middle - Copy.bin")); Directory.SetLastWriteTimeUtc(src, new DateTime(2021, 5, 5));
            asked = null; await w.TakeNow(new[] { src }, Path.Combine(src, "empty"), false); Check(asked == "Copying didn't work" && !Directory.EnumerateFileSystemEntries(Path.Combine(src, "empty")).Any(), "a folder can't go into itself");

            // Moving on one drive, and back.
            var moved = Path.Combine(top, "moved"); Directory.CreateDirectory(moved); c.Restart(); await w.TakeNow(new[] { copy }, moved, true); Check(!Directory.Exists(copy) && c.ElapsedMilliseconds < 1500, $"moving on one drive is quick ({c.ElapsedMilliseconds} ms)"); Same(truth, await Task.Run(() => Tree(Path.Combine(moved, "source"))), "a moved folder is the same"); await Undo.Take(); await Until(() => Directory.Exists(copy)); Same(truth, await Task.Run(() => Tree(copy)), "Undo moves it back");
            // The same folder under a drive letter of its own counts as another drive, so everything has to be copied, checked and only then removed.
            string letter = "ZYXWVUTS".Select(x => x + ":").First(x => !Directory.Exists(x + "\\")); var other = Path.Combine(top, "other drive"); Directory.CreateDirectory(other);
            if (DefineDosDevice(0, letter, other)) try
            {
                await w.TakeNow(new[] { copy }, letter + "\\", true); Same(truth, await Task.Run(() => Tree(Path.Combine(other, "source"))), "moved to another drive, everything arrived"); Check(!Directory.Exists(copy), "and the original is gone"); await Undo.Take(); await Until(() => File.Exists(Path.Combine(copy, "huge.bin")), 15000); await Task.Delay(500); Same(Files_(truth), Files_(await Task.Run(() => Tree(copy))), "Undo brings all files back from there");
                using (var busy = new FileStream(Path.Combine(copy, "part 1", Path.GetFileName(Directory.GetFiles(Path.Combine(copy, "part 1"))[0])), FileMode.Open, FileAccess.Read, FileShare.None)) { asked = null; answer = 0; int before = Directory.GetFiles(copy, "*", SearchOption.AllDirectories).Length; await w.TakeNow(new[] { copy }, letter + "\\", true); int stay = Directory.Exists(copy) ? Directory.GetFiles(copy, "*", new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = 0 }).Length : 0; Check(asked == "One thing wasn't moved" && stay == 1, $"a file in use stays where it is and is named ({asked}, {stay} stayed)"); }
                await Undo.Take(); await Until(() => File.Exists(Path.Combine(copy, "huge.bin")), 15000); await Task.Delay(400);
            }
            finally { DefineDosDevice(2, letter, other); }

            // Stopping and pausing in the middle of a large file.
            var big = Path.Combine(src, "huge.bin"); var stopAt = Path.Combine(top, "stopped"); Directory.CreateDirectory(stopAt); File.WriteAllText(Path.Combine(stopAt, "huge.bin"), "the old one"); answer = 1; FastCopy.Brake = 8;
            var run = w.TakeNow(new[] { big }, stopAt, false); await Until(() => Jobs.All.Count > 0 && Jobs.All[0].Done > 0, 3000); if (Jobs.All.Count > 0) { var j = Jobs.All[0]; j.Paused = true; await Task.Delay(250); long at = j.Done; await Task.Delay(400); Check(j.Done == at && !j.Over, "Pause holds it"); j.Cancel(); } else Check(false, "the copy was over before it could be stopped"); await run; FastCopy.Brake = 0;
            Check(File.ReadAllText(Path.Combine(stopAt, "huge.bin")) == "the old one" && Directory.GetFiles(stopAt).Length == 1, "stopped halfway: the old file is intact and nothing is left over"); Check(new FileInfo(big).Length == 150_000_000, "and the original too");

            // More than fits.
            var vast = Path.Combine(top, "vast.bin"); using (var f = File.Create(vast)) { DeviceIoControl(f.SafeFileHandle, 0x900C4, IntPtr.Zero, 0, IntPtr.Zero, 0, out _, IntPtr.Zero); f.SetLength(new DriveInfo(Path.GetPathRoot(vast)).AvailableFreeSpace + (5L << 30)); } asked = null; await w.TakeNow(new[] { vast }, stopAt, false); Check(asked == "Copying didn't work" && !File.Exists(Path.Combine(stopAt, "vast.bin")), "too little room is said beforehand"); File.Delete(vast);

            // A link to another folder is neither followed nor harmed.
            var outside = Path.Combine(top, "outside"); Directory.CreateDirectory(outside); File.WriteAllText(Path.Combine(outside, "precious.txt"), "p"); var linked = Path.Combine(top, "linked"); Directory.CreateDirectory(linked); File.WriteAllText(Path.Combine(linked, "a.txt"), "a"); using (var p = Process.Start(new ProcessStartInfo("cmd.exe", $"/c mklink /J \"{Path.Combine(linked, "way out")}\" \"{outside}\"") { CreateNoWindow = true, UseShellExecute = false })) p.WaitForExit();
            asked = null; answer = 0; await w.TakeNow(new[] { linked }, dst, false); Check(File.Exists(Path.Combine(dst, "linked", "a.txt")) && !Directory.Exists(Path.Combine(dst, "linked", "way out")) && asked == "One thing wasn't copied", "a link to another folder is left out, and that is said");

            // The Recycle Bin.
            w.View.Go(top); await Task.Delay(400); await w.DeleteNow(new List<string> { linked, copy }, false, w.View, null); Check(!Directory.Exists(linked) && !Directory.Exists(copy) && File.Exists(Path.Combine(outside, "precious.txt")), "deleted to the Recycle Bin; what a link pointed to is still there"); Check(Bin.Read().Count(t => Names.Inside(t.From, top)) >= 2, "both are in the bin"); await Undo.Take(); Same(Files_(truth), Files_(await Task.Run(() => Tree(copy))), "Undo brings the folder back unharmed");
            await w.DeleteNow(new List<string> { copy }, false, w.View, null); File.WriteAllText(copy, "in the way"); await w.RestoreNow(Bin.Read().Where(t => Names.Same(t.From, copy)).ToList()); Check(File.ReadAllText(copy) == "in the way" && Directory.Exists(copy + " (2)"), "putting back never overwrites"); File.Delete(copy); Directory.Move(copy + " (2)", copy);
            answer = 1; asked = null; await w.DeleteNow(new List<string> { linked }, true, w.View, null); Check(asked?.Contains("for good") == true && Directory.Exists(linked), "deleting for good asks, and Keep keeps"); answer = 0; await w.DeleteNow(new List<string> { linked }, true, w.View, null); Check(!Directory.Exists(linked) && File.Exists(Path.Combine(outside, "precious.txt")), "after a yes it is gone, but nothing behind a link");

            // Names.
            var names = Path.Combine(top, "names"); Directory.CreateDirectory(names); foreach (var n in new[] { "a.txt", "b.txt", "Photo 1.jpg", "Photo 2.jpg", "Photo 10.jpg" }) File.WriteAllText(Path.Combine(names, n), n); w.View.Go(names); await Task.Delay(400); string P(string n) => Path.Combine(names, n); string Has(string n) => File.Exists(P(n)) ? File.ReadAllText(P(n)) : null;
            await w.Rename(P("a.txt"), "A.txt"); Check(Directory.GetFiles(names).Select(Path.GetFileName).Contains("A.txt"), "only large and small letters can be changed too"); asked = null; Check(await w.Rename(P("A.txt"), "b.txt") == null && Has("b.txt") == "b.txt" && asked == "That name is taken", "a taken name is refused");
            await w.RenameAll(new List<(string, string)> { (P("A.txt"), P("b.txt")), (P("b.txt"), P("A.txt")) }, w.View); Check(Has("b.txt") == "a.txt" && Has("A.txt") == "b.txt", "two files can change names"); await Undo.Take(); await Task.Delay(200); Check(Has("b.txt") == "b.txt" && Has("A.txt") == "a.txt", "and back with Undo");
            w.View.Refresh(); await Task.Delay(400); w.List.SelectedItem = Item(w, "b.txt"); w.View.Rename(); await Task.Delay(100); var box = FilesWindow.Find<TextBox>((System.Windows.DependencyObject)w.List.ItemContainerGenerator.ContainerFromItem(w.List.SelectedItem)); Check(box?.SelectedText == "b", "F2 marks the name without its ending"); if (box != null) { box.Text = "c.txt"; Press(box, Key.Tab); await Until(() => w.View.Renaming && File.Exists(P("c.txt"))); await Task.Delay(300); Check(Has("c.txt") == "b.txt" && w.View.Renaming && (w.List.SelectedItem as FileItem)?.Name != "c.txt", "Tab renames and goes on to the next one: " + (w.List.SelectedItem as FileItem)?.Name); var b2 = FilesWindow.Find<TextBox>((System.Windows.DependencyObject)w.List.ItemContainerGenerator.ContainerFromItem(w.List.SelectedItem)); if (b2 != null) Press(b2, Key.Escape); }
            foreach (var (bad, why) in new[] { ("a:b", "contain"), ("CON", "Windows"), ("x.", "dot"), ("", "type") }) Check(Names.Wrong(bad)?.Contains(why) == true, $"“{bad}” is refused: {Names.Wrong(bad)}");
            w.View.NewFolder(); await Until(() => Directory.Exists(P("New folder")) && w.View.Renaming); Check(w.View.Renaming, "a new folder waits for its name"); await Task.Delay(200); Press(w, Key.Escape); var nb = FilesWindow.Find<TextBox>(w.List); if (nb != null) Press(nb, Key.Escape); await Undo.Take(); Check(!Directory.Exists(P("New folder")), "and Undo takes it away");

            // Archives.
            w.View.Go(dst); await Task.Delay(300); await w.PackNow(new[] { copy, Path.Combine(names, "A.txt") }, dst); var zip = Directory.GetFiles(dst, "*.zip").Single(); Check(!File.Exists(zip + FastCopy.Unfinished), "packed: " + Path.GetFileName(zip) + ", " + Files.Say.Size(new FileInfo(zip).Length)); File.WriteAllText(zip + ":Zone.Identifier", "[ZoneTransfer]\r\nZoneId=3"); var inside = await Task.Run(() => Archives.Read(zip, "source", default)); Check(inside.Length == Directory.GetFileSystemEntries(copy).Length, $"the ZIP shows as a folder ({inside.Length} things)");
            var un = Names.Free(Path.Combine(top, Path.GetFileNameWithoutExtension(zip))); await w.UnpackNow(zip, "", null, top); var flat = truth.Where(t => !t.Value.StartsWith("folder")).ToDictionary(t => t.Key, t => t.Value.Split('|')[0]); var back = (await Task.Run(() => Tree(Path.Combine(un, "source")))).Where(t => !t.Value.StartsWith("folder")).ToDictionary(t => t.Key, t => t.Value.Split('|')[0]); Same(flat, back, "taken out again, every file is the same"); Check(File.ReadAllText(Path.Combine(un, "A.txt:Zone.Identifier")).Contains("3"), "files from a downloaded archive count as downloaded");
            var evil = Path.Combine(top, "evil.zip"); using (var z = ZipFile.Open(evil, ZipArchiveMode.Create)) foreach (var n in new[] { "../../escaped.txt", "C:/escaped2.txt", "good/ok.txt", "con.txt", "a:b.txt" }) { using var s = new StreamWriter(z.CreateEntry(n).Open()); s.Write("x"); }
            await w.UnpackNow(evil, "", null, top); Check(!File.Exists(Path.Combine(top, "..", "escaped.txt")) && !File.Exists(Path.Combine(top, "escaped.txt")) && !File.Exists(@"C:\escaped2.txt") && File.Exists(Path.Combine(top, "evil", "good", "ok.txt")), "a malicious archive can't write outside its folder: " + string.Join(", ", Directory.GetFiles(Path.Combine(top, "evil"), "*", SearchOption.AllDirectories).Select(f => Path.GetRelativePath(top, f))));
            foreach (var kind in new[] { "7z", "tar.gz", "tar" }) { var file = Path.Combine(top, "made." + kind); using (var p = Process.Start(new ProcessStartInfo("tar.exe", $"-a -cf \"{file}\" -C \"{names}\" .") { CreateNoWindow = true, UseShellExecute = false })) p.WaitForExit(); await w.UnpackNow(file, "", null, top); Same(Tree(names, false).ToDictionary(t => t.Key, t => t.Value.Split('|')[0]), Tree(Path.Combine(top, "made"), false).ToDictionary(t => t.Key, t => t.Value.Split('|')[0]), $".{kind} opens and comes out right"); Directory.Delete(Path.Combine(top, "made"), true); }
            File.WriteAllText(Path.Combine(top, "broken.zip"), "this is no archive"); w.View.Go(Path.Combine(top, "broken.zip")); await Until(() => w.Note.Length > 10); Check(w.Note.Contains("archive"), "a broken archive is explained: " + w.Note);

            // Sizes and search.
            w.View.Go(top); await Task.Delay(400); long real = Directory.EnumerateFiles(src, "*", new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = 0 }).Sum(f => new FileInfo(f).Length); Check(await Task.Run(() => Finder.Weigh(src, default)) == real, "a folder's size is right: " + Files.Say.Size(real)); w.View.Search("small 69 dat"); await Until(() => w.View.Query != null && w.Count > 0 && !w.View.Status.StartsWith("Looking")); Check(w.List.Items.Cast<FileItem>().Any(x => x.Name == "small 69.dat") && w.List.Items.Cast<FileItem>().All(x => x.Name.Contains("69")), $"search finds it in all folders below ({w.List.Items.Count})"); w.View.EndSearch(); await Task.Delay(300);

            // Tidying up: only what this test has thrown away leaves the bin again.
            w.View.Go(Path.GetDirectoryName(top)); await Task.Delay(300); await Task.Run(Tidy); int now = Bin.Read().Count; Check(now == binBefore, $"the Recycle Bin holds what it held before ({binBefore} things)");
        }
    }
}
