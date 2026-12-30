using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace PillDock
{
    // One kind of thing that can go. "Rebuilds": the program makes it again when it needs it, so it is deleted at once. Everything else is kept for a while first.
    sealed class Heap
    {
        public string Key, Name, Detail, Glyph, Program; public bool Rebuilds, Bin; public TimeSpan Older; public Func<IEnumerable<string>> Roots;
        public long Size; public int Count; public bool Measured, Busy; // "Busy": its program runs, and then nothing of it is touched
    }
    sealed class Box { public string Folder; public DateTime Day; public long Size; public int Count; public DateTime Until => Day.AddDays(Cleaner.Days); }

    // Frees space without surprises. It knows a fixed list of places and touches nothing else; it doesn't follow links that lead elsewhere; it leaves alone what is
    // in use and the caches of programs that run. What doesn't rebuild itself goes into a box and can be put back for thirty days.
    static class Cleaner
    {
        [StructLayout(LayoutKind.Sequential)] struct BIN { public int Size; public long Bytes, Items; }
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern int SHQueryRecycleBin(string root, ref BIN b);
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern int SHEmptyRecycleBin(IntPtr owner, string root, uint flags);
        sealed class Line { public string From { get; set; } public string Name { get; set; } public long Size { get; set; } }

        public const int Days = 30; const string List = "list.json";
        internal static string Local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), Roaming = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), Temp = Path.GetTempPath(), Kept = Store.File("kept"); internal static bool OnlyMine; // the self-test has folders of its own
        static readonly EnumerationOptions quietly = new EnumerationOptions { IgnoreInaccessible = true, RecurseSubdirectories = true, AttributesToSkip = FileAttributes.ReparsePoint }, flat = new EnumerationOptions { IgnoreInaccessible = true, AttributesToSkip = FileAttributes.ReparsePoint };

        public static List<Heap> All()
        {
            var list = new List<Heap>
            {
                new Heap { Key = "temp", Name = "Temporary files", Detail = "Left behind by programs, older than a week", Glyph = "\uE8B7", Older = TimeSpan.FromDays(7), Roots = () => new[] { Temp } },
                new Heap { Key = "crash", Name = "Crash reports", Detail = "Notes Windows took when a program stopped", Glyph = "\uE783", Roots = () => new[] { L("CrashDumps"), L(@"Microsoft\Windows\WER\ReportArchive"), L(@"Microsoft\Windows\WER\ReportQueue") } },
                new Heap { Key = "graphics", Name = "Graphics caches", Detail = "Games and apps build them again by themselves", Glyph = "\uE7F4", Rebuilds = true, Older = TimeSpan.FromDays(1), Roots = () => new[] { L("D3DSCache"), L(@"NVIDIA\DXCache"), L(@"NVIDIA\GLCache"), L(@"AMD\DxCache"), L(@"AMD\DxcCache"), L(@"AMD\GLCache"), L(@"Intel\ShaderCache") } },
            };
            foreach (var (key, name, exe, at) in new[] { ("edge", "Microsoft Edge", "msedge", L(@"Microsoft\Edge\User Data")), ("chrome", "Google Chrome", "chrome", L(@"Google\Chrome\User Data")), ("brave", "Brave", "brave", L(@"BraveSoftware\Brave-Browser\User Data")), ("vivaldi", "Vivaldi", "vivaldi", L(@"Vivaldi\User Data")) })
                if (Directory.Exists(at)) list.Add(new Heap { Key = key, Name = name, Detail = "Saved pages and pictures. Passwords, history and sign-ins stay", Glyph = "\uE774", Program = exe, Rebuilds = true, Roots = () => Profiles(at) });
            string fox = L(@"Mozilla\Firefox\Profiles"); if (Directory.Exists(fox)) list.Add(new Heap { Key = "firefox", Name = "Firefox", Detail = "Saved pages and pictures. Passwords, history and sign-ins stay", Glyph = "\uE774", Program = "firefox", Rebuilds = true, Roots = () => Directory.EnumerateDirectories(fox, "*", flat).Select(p => Path.Combine(p, "cache2")) });
            foreach (var (key, name, exe, at) in new[] { ("discord", "Discord", "Discord", R("discord")), ("code", "Visual Studio Code", "Code", R("Code")), ("slack", "Slack", "slack", R("Slack")) })
                if (Directory.Exists(at)) list.Add(new Heap { Key = key, Name = name, Detail = "Its cache. Chats, files and settings stay", Glyph = "\uE71D", Program = exe, Rebuilds = true, Roots = () => new[] { "Cache", "Code Cache", "GPUCache", "CachedData" }.Select(c => Path.Combine(at, c)) });
            if (Directory.Exists(L("npm-cache")) || Directory.Exists(L(@"pip\cache"))) list.Add(new Heap { Key = "packages", Name = "Package caches", Detail = "npm and pip fetch them again when needed", Glyph = "\uE943", Rebuilds = true, Roots = () => new[] { L(@"npm-cache\_cacache"), L(@"pip\cache") } });
            if (!OnlyMine) list.Add(new Heap { Key = "bin", Name = "Recycle Bin", Detail = "What is in it can't be brought back afterwards", Glyph = "\uE74D", Bin = true, Rebuilds = true, Roots = Array.Empty<string> }); return list;
            static string L(string s) => Path.Combine(Local, s); static string R(string s) => Path.Combine(Roaming, s);
        }
        // A browser keeps a cache for each person who uses it.
        static IEnumerable<string> Profiles(string at) => Directory.EnumerateDirectories(at, "*", flat).Where(p => File.Exists(Path.Combine(p, "Preferences"))).SelectMany(p => new[] { "Cache", "Code Cache", "GPUCache" }.Select(c => Path.Combine(p, c)));

        // Nothing outside the places programs keep such things in, whatever a setting of this PC says. A temporary folder that is a whole drive isn't one.
        internal static bool Allowed(string root)
        {
            string full; try { full = Path.GetFullPath(root).TrimEnd('\\'); } catch (Exception ex) when (ex is ArgumentException || ex is NotSupportedException || ex is PathTooLongException) { return false; }
            var d = new DirectoryInfo(full); if (!d.Exists || (d.Attributes & FileAttributes.ReparsePoint) != 0) return false; bool Under(string b) => full.StartsWith(Path.GetFullPath(b).TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase);
            if (string.Equals(full, Path.GetFullPath(Temp).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)) return Path.GetFileName(full).ToLowerInvariant() is "temp" or "tmp" && full.Count(c => c == '\\') >= 2; return Under(Local) || Under(Roaming);
        }

        static IEnumerable<FileInfo> Files(Heap h)
        {
            var before = DateTime.UtcNow - h.Older; string own = Path.GetFullPath(Kept) + "\\";
            foreach (var root in h.Roots().Where(Allowed).ToList()) foreach (var f in h.Key == "temp" ? Left(root, before) : new DirectoryInfo(root).EnumerateFiles("*", quietly)) if ((h.Older == TimeSpan.Zero || f.LastWriteTimeUtc < before && f.CreationTimeUtc < before) && !f.FullName.StartsWith(own, StringComparison.OrdinalIgnoreCase)) yield return f;
        }
        // In the temporary folder a program often has a folder of its own with old and new things side by side. As long as anything in it is new, somebody may
        // still need all of it, so such a folder is left alone as a whole. The parts .NET programs unpack there are never touched.
        static IEnumerable<FileInfo> Left(string root, DateTime before)
        {
            var d = new DirectoryInfo(root); foreach (var f in d.EnumerateFiles("*", flat)) yield return f;
            foreach (var sub in d.EnumerateDirectories("*", flat)) { if (sub.Name.Equals(".net", StringComparison.OrdinalIgnoreCase)) continue; var all = new List<FileInfo>(); bool live = false; foreach (var f in sub.EnumerateFiles("*", quietly)) { if (f.LastWriteTimeUtc >= before || f.CreationTimeUtc >= before) { live = true; break; } all.Add(f); } if (!live) foreach (var f in all) yield return f; }
        }
        static bool Runs(string exe) { if (exe == null) return false; var all = Process.GetProcessesByName(exe); foreach (var p in all) p.Dispose(); return all.Length > 0; }

        public static void Measure(Heap h, CancellationToken stop)
        {
            long size = 0; int n = 0; h.Busy = Runs(h.Program);
            if (h.Bin) { var b = new BIN { Size = Marshal.SizeOf<BIN>() }; if (SHQueryRecycleBin(null, ref b) == 0) { size = b.Bytes; n = (int)b.Items; } }
            else try { foreach (var f in Files(h)) { stop.ThrowIfCancellationRequested(); try { size += f.Length; n++; } catch (IOException) { } } } catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { Log.Error("measure " + h.Key, ex); }
            h.Size = size; h.Count = n; h.Measured = true;
        }

        // Returns what was freed at once, what went into a box, and how many files somebody was still using. "moved" hears the bytes dealt with so far.
        public static (long freed, long kept, int busy) Clean(IEnumerable<Heap> heaps, Action<long> moved, CancellationToken stop)
        {
            long freed = 0, kept = 0; int busy = 0; string box = Path.Combine(Kept, DateTime.Now.ToString("yyyy-MM-dd HH-mm-ss")); var lines = new List<Line>();
            try
            {
                foreach (var h in heaps)
                {
                    if (h.Busy = Runs(h.Program)) continue; if (h.Bin) { if (SHEmptyRecycleBin(IntPtr.Zero, null, 7) == 0) freed += h.Size; moved(freed + kept); continue; } // without questions of its own, sound or window: it was asked before
                    foreach (var f in Files(h))
                    {
                        if (stop.IsCancellationRequested) break;
                        try
                        {
                            long size = f.Length; if (h.Rebuilds) { if (f.IsReadOnly) f.IsReadOnly = false; f.Delete(); freed += size; }
                            else { Directory.CreateDirectory(box); string name = lines.Count.ToString("x5"); lines.Add(new Line { From = f.FullName, Name = name, Size = size }); try { f.MoveTo(Path.Combine(box, name)); } catch { lines.RemoveAt(lines.Count - 1); throw; } kept += size; if (lines.Count % 200 == 0) Write(box, lines); }
                        }
                        catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { busy++; }
                        moved(freed + kept);
                    }
                    foreach (var root in h.Roots().Where(Allowed).ToList()) if (h.Key != "temp") Empty(root, h.Older); else foreach (var sub in Directory.GetDirectories(root, "*", flat)) if (!Path.GetFileName(sub).Equals(".net", StringComparison.OrdinalIgnoreCase)) Hollow(sub, DateTime.UtcNow - h.Older);
                }
            }
            finally { if (lines.Count > 0) Write(box, lines); }
            return (freed, kept, busy);
        }
        static void Write(string box, List<Line> lines) { string at = Path.Combine(box, List); File.WriteAllText(at + ".new", JsonSerializer.Serialize(lines)); File.Move(at + ".new", at, true); }

        // A folder that holds nothing but empty old folders goes as a whole.
        static void Hollow(string dir, DateTime before) { try { if (Directory.EnumerateFiles(dir, "*", quietly).Any() || Directory.GetCreationTimeUtc(dir) >= before) return; foreach (var d in Directory.EnumerateDirectories(dir, "*", quietly).OrderByDescending(d => d.Length).Append(dir).ToList()) Directory.Delete(d); } catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { } }
        // Folders with nothing in them any more, the innermost first. The place itself stays.
        static void Empty(string root, TimeSpan older)
        {
            var before = DateTime.UtcNow - older; foreach (var d in Directory.EnumerateDirectories(root, "*", quietly).OrderByDescending(d => d.Length).ToList()) try { if (!Directory.EnumerateFileSystemEntries(d).Any() && (older == TimeSpan.Zero || Directory.GetCreationTimeUtc(d) < before)) Directory.Delete(d); } catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { }
        }

        // ---- the boxes

        static List<Line> Read(string box) { try { return JsonSerializer.Deserialize<List<Line>>(File.ReadAllText(Path.Combine(box, List))) ?? new List<Line>(); } catch (Exception ex) when (ex is IOException || ex is JsonException || ex is UnauthorizedAccessException) { return new List<Line>(); } }
        public static List<Box> Boxes()
        {
            var list = new List<Box>(); if (!Directory.Exists(Kept)) return list; foreach (var d in Directory.GetDirectories(Kept)) if (DateTime.TryParseExact(Path.GetFileName(d), "yyyy-MM-dd HH-mm-ss", null, System.Globalization.DateTimeStyles.None, out var day)) { var all = Read(d); list.Add(new Box { Folder = d, Day = day, Size = all.Sum(l => l.Size), Count = all.Count }); } return list.OrderByDescending(b => b.Day).ToList();
        }
        // Everything goes back to where it was. A file that is there again by now is newer and stays; the old one then stays in the box.
        public static (int back, int left) Restore(Box b)
        {
            int back = 0; var left = new List<Line>(); foreach (var l in Read(b.Folder)) try { string from = Path.Combine(b.Folder, l.Name); if (!File.Exists(from)) continue; if (File.Exists(l.From)) { left.Add(l); continue; } Directory.CreateDirectory(Path.GetDirectoryName(l.From)); File.Move(from, l.From); back++; } catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { left.Add(l); }
            if (left.Count > 0) Write(b.Folder, left); else Drop(b); return (back, left.Count);
        }
        public static void Drop(Box b) { if (Path.GetDirectoryName(Path.GetFullPath(b.Folder)) != Path.GetFullPath(Kept)) return; try { Directory.Delete(b.Folder, true); } catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { Log.Error("box", ex); } }
        // Once a day: what has been kept long enough goes for good.
        public static void Expire() { foreach (var b in Boxes()) if (b.Until < DateTime.Now) Drop(b); }
    }
}
