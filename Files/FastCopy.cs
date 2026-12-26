using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32.SafeHandles;

namespace PillDock.Files
{
    enum Clash { Replace, Skip, Both }

    // A message meant for the user, not a fault in the program.
    sealed class Refused : Exception { public Refused(string why) : base(why) { } }

    // Everything about names and paths that more than one place needs.
    static class Names
    {
        public static bool Same(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
        public static bool Inside(string path, string folder) => Same(path, folder) || path.StartsWith(folder.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase);
        public static bool Exists(string p) => File.Exists(p) || Directory.Exists(p);
        // Calls into Windows need this form for paths longer than 260 characters; .NET does it by itself.
        public static string Long(string p) => p.Length < 240 || p.StartsWith(@"\\?\") ? p : p.StartsWith(@"\\") ? @"\\?\UNC\" + p[2..] : @"\\?\" + p;

        // "Plan (2).txt" when "Plan.txt" is taken. Also stays clear of names that are only just planned.
        public static string Free(string path, ISet<string> taken = null, bool copy = false)
        {
            if (!Exists(path) && taken?.Contains(path) != true) return path;
            string dir = Path.GetDirectoryName(path), name = Path.GetFileName(path), end = Directory.Exists(path) ? "" : Path.GetExtension(name), stem = name[..^end.Length];
            if (copy) { var first = Path.Combine(dir, stem + " - Copy" + end); if (!Exists(first) && taken?.Contains(first) != true) return first; stem += " - Copy"; }
            for (int i = 2; ; i++) { var p = Path.Combine(dir, $"{stem} ({i}){end}"); if (!Exists(p) && taken?.Contains(p) != true) return p; }
        }

        static readonly HashSet<string> reserved = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "CON", "PRN", "AUX", "NUL", "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9", "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9" };
        // What is wrong with a new name, or null.
        public static string Wrong(string name) =>
            string.IsNullOrWhiteSpace(name) ? "Please type a name." : name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 ? "A name can't contain any of these: \\ / : * ? \" < > |" :
            name.EndsWith('.') || name.EndsWith(' ') ? "A name can't end with a dot or a space." : reserved.Contains(name.Split('.')[0]) ? "Windows keeps this name for itself." : name.Length > 255 ? "This name is too long." : null;
    }

    // Copies many small files at the same time, where Windows takes one after the other. Rules it never breaks: a file that is already there is only
    // replaced once its successor has arrived completely; what is stopped halfway leaves nothing behind; and when moving to another drive, the
    // original goes only after the copy has been checked.
    sealed class FastCopy
    {
        delegate int Progress(long total, long done, long streamTotal, long streamDone, uint stream, uint reason, IntPtr from, IntPtr to, IntPtr data);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool CopyFileEx(string from, string to, Progress progress, IntPtr data, IntPtr cancel, uint flags);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool MoveFileEx(string from, string to, uint flags);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern SafeFileHandle CreateFile(string name, uint access, uint share, IntPtr sec, uint mode, uint flags, IntPtr template);
        [DllImport("kernel32.dll", SetLastError = true)] static extern bool DeviceIoControl(SafeFileHandle h, uint code, int[] input, int inSize, byte[] output, int outSize, out int got, IntPtr o);

        const uint REPLACE = 1, FAIL_IF_EXISTS = 1, NO_BUFFERING = 0x1000; const int ABORTED = 1235; const long Small = 256 << 10, Big = 4 << 20, Huge = 128 << 20;
        internal static int Brake; // makes copying slow enough for the tests to stop it halfway
        public const string Unfinished = ".~pilldock"; // the ending of a file that is still arriving

        sealed class Item { public string From, To; public long Size; public bool Replaces; public DateTime Born, Written; public FileAttributes Marks; }
        readonly List<Item> files = new List<Item>(), renames = new List<Item>(), folders = new List<Item>(); readonly HashSet<string> taken = new HashSet<string>(StringComparer.OrdinalIgnoreCase); readonly List<string> emptied = new List<string>();
        readonly bool move; readonly string to; readonly Job job;

        public List<string> Clashes { get; } = new List<string>();                               // names that are already there
        public List<(string from, string to)> Moved { get; } = new List<(string, string)>();     // for undoing
        public List<string> Made { get; } = new List<string>();                                  // new files and new top folders
        public int Files => files.Count + renames.Count;
        public long Bytes => files.Sum(f => f.Size);

        // Looks at everything first and changes nothing yet.
        public FastCopy(IEnumerable<string> from, string to, bool move, Job job)
        {
            this.move = move; this.to = to; this.job = job;
            if (!Directory.Exists(to)) throw new Refused("The folder to put this in isn't there any more.");
            foreach (var path in from)
            {
                job?.Stop.Token.ThrowIfCancellationRequested(); string s = path.Length > 3 ? path.TrimEnd('\\') : path, name = Path.GetFileName(s); bool dir = Directory.Exists(s);
                if (name.Length == 0) throw new Refused("A whole drive can't be copied like this. Open it and choose what is in it.");
                if (!dir && !File.Exists(s)) { job?.Failed(s, "isn't there any more"); continue; }
                if (dir && Names.Inside(to, s)) throw new Refused($"“{name}” can't be put into itself.");
                string target = Path.Combine(to, name);
                if (Names.Same(Path.GetDirectoryName(s), to)) { if (move) continue; target = Names.Free(target, taken, true); }
                Plan(s, target, dir);
            }
        }

        void Plan(string s, string target, bool dir)
        {
            job?.Stop.Token.ThrowIfCancellationRequested();
            bool there = Names.Exists(target); if (!there) taken.Add(target);
            // On the same drive moving is only a new name, however large it is.
            if (move && !there && Names.Same(Path.GetPathRoot(s), Path.GetPathRoot(target))) { renames.Add(new Item { From = s, To = target }); return; }
            if (!dir)
            {
                if (there) Clashes.Add(target); long size; try { size = new FileInfo(s).Length; } catch (IOException ex) { job?.Failed(s, ex.Message); return; }
                files.Add(new Item { From = s, To = target, Size = size, Replaces = there }); return;
            }
            if (there && !Directory.Exists(target)) { job?.Failed(s, "a file with the name of this folder is already there"); return; }
            // A link to another folder is not followed: it could lead in circles or to a whole other drive.
            var info = new DirectoryInfo(s); if (info.LinkTarget != null) { job?.Failed(s, "is a link to another folder and was left out"); return; }
            folders.Add(new Item { From = s, To = target, Replaces = there, Born = info.CreationTimeUtc, Written = info.LastWriteTimeUtc, Marks = info.Attributes }); if (move) emptied.Add(s); // times are noted now, because moving files out changes them
            IEnumerable<FileSystemInfo> inside; try { inside = info.EnumerateFileSystemInfos("*", new EnumerationOptions { AttributesToSkip = 0, IgnoreInaccessible = false }).ToList(); } catch (Exception ex) when (ex is UnauthorizedAccessException || ex is IOException) { job?.Failed(s, Reason(ex)); return; }
            foreach (var i in inside) Plan(i.FullName, Path.Combine(target, i.Name), i is DirectoryInfo);
        }

        public static string Reason(Exception ex) => ex switch { UnauthorizedAccessException => "Windows doesn't allow it", FileNotFoundException or DirectoryNotFoundException => "isn't there any more", PathTooLongException => "the path is too long", _ => Reason(ex.HResult & 0xFFFF, ex.Message) };
        static string Reason(int code, string other = null) => code switch
        {
            2 or 3 => "isn't there any more", 5 => "Windows doesn't allow it", 19 => "the drive is write-protected", 21 or 1167 or 55 or 64 => "the drive isn't connected any more", 32 or 33 => "another program is using it", 112 or 39 => "there isn't enough room",
            223 => "it is too large for this kind of drive", 206 => "the path is too long", 225 => "Windows Security found something harmful in it", 80 or 183 => "something with this name is already there", _ => other ?? new System.ComponentModel.Win32Exception(code).Message,
        };

        public void Run(Clash clash)
        {
            // Settle the names that are taken.
            foreach (var f in files.Where(f => f.Replaces).ToList())
                if (clash == Clash.Skip) { files.Remove(f); job.Left++; } else if (clash == Clash.Both || Directory.Exists(f.To)) { f.To = Names.Free(f.To, taken); f.Replaces = false; taken.Add(f.To); }
            job.AllFiles = Files; job.Total = Math.Max(1, Bytes + files.Count * 2048L + renames.Count);
            // Better to say so now than after half of it. A drive that is replaced on needs room for old and new of one file at a time.
            try { var d = new DriveInfo(Path.GetPathRoot(to)); if (files.Count > 0 && Bytes > d.AvailableFreeSpace) throw new Refused($"There isn't enough room: this needs {Say.Size(Bytes)}, and {Say.Size(d.AvailableFreeSpace)} are free."); } catch (Exception ex) when (ex is ArgumentException || ex is IOException || ex is UnauthorizedAccessException) { }

            foreach (var r in renames)
            {
                job.Wait(); job.Now = Path.GetFileName(r.From);
                if (MoveFileEx(Names.Long(r.From), Names.Long(r.To), 0)) { Moved.Add((r.From, r.To)); job.Files++; } else job.Failed(r.From, Reason(Marshal.GetLastWin32Error())); job.Add(1);
            }
            foreach (var d in folders)
                try { if (!Directory.Exists(d.To)) { Directory.CreateDirectory(d.To); if (Names.Same(Path.GetDirectoryName(d.To), to)) lock (Made) Made.Add(d.To); } } catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { job.Failed(d.From, Reason(ex)); }

            int together = Together(to, files.Count > 0 ? files[0].From : to); using var large = new SemaphoreSlim(Math.Min(2, together));
            // The large ones first, as they take longest; the small ones spread over the folders, where they get in each other's way least.
            var order = files.Where(f => f.Size >= Big).OrderByDescending(f => f.Size).Concat(files.Where(f => f.Size < Big).Select((f, i) => (f, i)).OrderBy(x => x.i % 61).Select(x => x.f)).ToList();
            try
            {
                Parallel.ForEach(System.Collections.Concurrent.Partitioner.Create(order, System.Collections.Concurrent.EnumerablePartitionerOptions.NoBuffering), new ParallelOptions { MaxDegreeOfParallelism = together, CancellationToken = job.Stop.Token }, f =>
                {
                    job.Wait(); bool big = f.Size >= Big; if (big) large.Wait(job.Stop.Token);
                    try { One(f); } finally { if (big) large.Release(); }
                });
            }
            catch (AggregateException ex) when (ex.InnerExceptions.All(x => x is OperationCanceledException)) { throw new OperationCanceledException(); }

            // Times and marks of the folders come last, because every new file inside changes them.
            foreach (var d in Enumerable.Reverse(folders).Where(d => !d.Replaces))
                try { var b = new DirectoryInfo(d.To); if (!b.Exists) continue; b.CreationTimeUtc = d.Born; b.LastWriteTimeUtc = d.Written; b.Attributes |= d.Marks & (FileAttributes.Hidden | FileAttributes.System | FileAttributes.ReadOnly); } catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { }
            if (move) foreach (var d in Enumerable.Reverse(emptied)) try { if (!Directory.EnumerateFileSystemEntries(d).Any()) { var i = new DirectoryInfo(d); i.Attributes &= ~FileAttributes.ReadOnly; i.Delete(); } } catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { } // whatever couldn't be moved stays, and so does its folder
        }

        void One(Item f)
        {
            job.Now = Path.GetFileName(f.From); long seen = 0; bool direct = !f.Replaces && f.Size < Small; string at = direct ? f.To : f.To + "." + Guid.NewGuid().ToString("N")[..6] + Unfinished;
            if (!direct) Note(at);
            Progress watch = (total, done, a, b, c, d, e, g, h) => { job.Add(done - seen); seen = done; if (Brake > 0) Thread.Sleep(Brake); try { job.Wait(); } catch (OperationCanceledException) { return 1; } return 0; }; // 1 stops the copy, and Windows removes what it had written
            bool ok = CopyFileEx(Names.Long(f.From), Names.Long(at), watch, IntPtr.Zero, IntPtr.Zero, FAIL_IF_EXISTS | (f.Size >= Huge ? NO_BUFFERING : 0)); int why = ok ? 0 : Marshal.GetLastWin32Error(); GC.KeepAlive(watch);
            if (!ok) { if (why == ABORTED) { Clean(at); throw new OperationCanceledException(); } if (!(direct && why is 80 or 183)) Clean(at); job.Add(f.Size - seen + 2048); job.Failed(f.From, Reason(why)); return; }
            try
            {
                var a = new FileInfo(f.From); var b = new FileInfo(at);
                if (a.Length != b.Length || (move && Math.Abs((a.LastWriteTimeUtc - b.LastWriteTimeUtc).TotalSeconds) > 3)) { Clean(at); job.Failed(f.From, "the copy didn't match, so it was thrown away"); return; }
                if (!direct)
                {
                    if (f.Replaces) { var old = new FileInfo(f.To); if (old.Exists && old.IsReadOnly) old.IsReadOnly = false; }
                    if (!MoveFileEx(Names.Long(at), Names.Long(f.To), f.Replaces ? REPLACE : 0)) { why = Marshal.GetLastWin32Error(); Clean(at); job.Failed(f.From, Reason(why)); return; }
                }
                lock (Made) if (!f.Replaces) { if (Names.Same(Path.GetDirectoryName(f.To), to) || !Made.Any(m => Names.Inside(f.To, m))) Made.Add(f.To); }
                if (move) { if (a.IsReadOnly) a.IsReadOnly = false; a.Delete(); lock (Moved) Moved.Add((f.From, f.To)); }
                job.Add(f.Size - seen + 2048); Interlocked.Increment(ref job.Files);
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { if (!direct) Clean(at); job.Failed(f.From, Reason(ex)); }
        }
        // Which files are only half there is written down while copying. If the PC goes off in the middle, the next start clears them away.
        static readonly object pen = new object(); static StreamWriter notes; static string NotesAt => Store.File("files.unfinished");
        static void Note(string path) { try { lock (pen) { notes ??= new StreamWriter(new FileStream(NotesAt, FileMode.Append, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete)) { AutoFlush = true }; notes.WriteLine(path); } } catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { } }
        public static void AllDone() { lock (pen) { if (notes == null) return; notes.Dispose(); notes = null; Clean(NotesAt); } }
        public static void ClearUp() { try { if (!File.Exists(NotesAt)) return; foreach (var p in File.ReadAllLines(NotesAt)) if (p.EndsWith(Unfinished, StringComparison.Ordinal) && File.Exists(p)) Clean(p); Clean(NotesAt); } catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { } }
        static void Clean(string p) { try { File.Delete(p); } catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { } }

        // How many files at once. A hard disk has one head and gets slower the more is asked of it at the same time.
        static int Together(string a, string b)
        {
            int Of(string path)
            {
                string root = Path.GetPathRoot(path); if (root.StartsWith(@"\\")) return 4; var kind = new DriveInfo(root).DriveType; if (kind == DriveType.Network) return 4; if (kind != DriveType.Fixed) return 1;
                using var h = CreateFile(@"\\.\" + root.TrimEnd('\\'), 0, 3, IntPtr.Zero, 3, 0, IntPtr.Zero); if (h.IsInvalid) return 4;
                var o = new byte[12]; return DeviceIoControl(h, 0x2D1400, new[] { 7, 0, 0 }, 12, o, 12, out int got, IntPtr.Zero) && got >= 9 && o[8] != 0 ? 1 : 8; // "does seeking cost time?"
            }
            try { return Math.Min(Of(a), Of(b)); } catch (Exception ex) when (ex is IOException || ex is ArgumentException) { return 4; }
        }
    }
}
