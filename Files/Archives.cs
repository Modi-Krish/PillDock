using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;

namespace PillDock.Files
{
    // ZIP, 7z, RAR, tar and ISO as folders to look into. Windows brings the reader for all of them (libarchive; the one in Windows 10 can't unpack 7z); writing ZIP files is part of .NET.
    static unsafe class Archives
    {
        const string Dll = "archiveint.dll"; const CallingConvention C = CallingConvention.Cdecl;
        [DllImport(Dll, CallingConvention = C)] static extern IntPtr archive_read_new();
        [DllImport(Dll, CallingConvention = C)] static extern int archive_read_support_filter_all(IntPtr a);
        [DllImport(Dll, CallingConvention = C)] static extern int archive_read_support_format_all(IntPtr a);
        [DllImport(Dll, CallingConvention = C)] static extern int archive_read_open_filename_w(IntPtr a, [MarshalAs(UnmanagedType.LPWStr)] string name, nint block);
        [DllImport(Dll, CallingConvention = C)] static extern int archive_read_next_header(IntPtr a, out IntPtr entry);
        [DllImport(Dll, CallingConvention = C)] static extern nint archive_read_data(IntPtr a, byte* buffer, nint size);
        [DllImport(Dll, CallingConvention = C)] static extern int archive_read_free(IntPtr a);
        [DllImport(Dll, CallingConvention = C)] static extern IntPtr archive_error_string(IntPtr a);
        [DllImport(Dll, CallingConvention = C)] static extern IntPtr archive_entry_pathname_w(IntPtr e);
        [DllImport(Dll, CallingConvention = C)] static extern IntPtr archive_entry_pathname_utf8(IntPtr e);
        [DllImport(Dll, CallingConvention = C)] static extern long archive_entry_size(IntPtr e);
        [DllImport(Dll, CallingConvention = C)] static extern ushort archive_entry_filetype(IntPtr e);
        [DllImport(Dll, CallingConvention = C)] static extern long archive_entry_mtime(IntPtr e);
        [DllImport(Dll, CallingConvention = C)] static extern int archive_entry_is_encrypted(IntPtr e);
        const int EOF = 1, FAILED = -25; const ushort DIR = 0x4000, FILE = 0x8000;

        static readonly HashSet<string> endings = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { ".zip", ".7z", ".rar", ".tar", ".tgz", ".tbz2", ".txz", ".tzst", ".iso", ".cab", ".cbz", ".cbr" };
        public static bool Is(string path) { var e = Path.GetExtension(path); return endings.Contains(e) || (e is ".gz" or ".xz" or ".bz2" or ".zst" && Path.GetFileNameWithoutExtension(path).EndsWith(".tar", StringComparison.OrdinalIgnoreCase)); }

        // "C:\a.zip\letters" is the folder "letters" inside a.zip. Touches the disk.
        public static bool Split(string path, out string archive, out string inside)
        {
            inside = "";
            for (archive = path; archive != null; inside = Path.GetFileName(archive) + (inside.Length > 0 ? "/" + inside : ""), archive = Path.GetDirectoryName(archive)) if (Is(archive) && File.Exists(archive)) return true;
            return false;
        }

        sealed class Entry { public string Name; public long Size; public DateTime Time; public bool Folder, Locked; }
        static readonly List<(string key, List<Entry> all)> kept = new List<(string, List<Entry>)>();

        static T Open<T>(string file, Func<IntPtr, T> use)
        {
            var a = archive_read_new();
            try { archive_read_support_filter_all(a); archive_read_support_format_all(a); if (archive_read_open_filename_w(a, Names.Long(file), 1 << 18) != 0) throw new IOException("This archive can't be read. " + Trouble(a)); return use(a); }
            finally { archive_read_free(a); }
        }
        static string Trouble(IntPtr a) => Marshal.PtrToStringUTF8(archive_error_string(a)) ?? "";

        // Names in an archive can be anything, also something that tries to climb out of the folder. Null means: leave this one out.
        internal static string Clean(string name)
        {
            var parts = new List<string>(); var no = Path.GetInvalidFileNameChars();
            foreach (var p in (name ?? "").Split('/', '\\'))
            {
                if (p.Length == 0 || p == ".") continue; if (p == "..") return null; if (parts.Count == 0 && p.Length == 2 && p[1] == ':') continue;
                var c = new string(p.Select(x => no.Contains(x) ? '_' : x).ToArray()).TrimEnd('.', ' '); if (c.Length == 0) c = "_"; if (Names.Wrong(c) != null) c = "_" + c; parts.Add(c);
            }
            return parts.Count == 0 ? null : string.Join("/", parts);
        }

        static bool Next(IntPtr a, out Entry e)
        {
            e = null; int r = archive_read_next_header(a, out var p); if (r == EOF) return false; if (r <= FAILED) throw new IOException(!Pc.Eleven && Trouble(a).Contains("unsupported") ? "Windows 10 can't look into this kind of archive. Windows 11 can." : "This archive is damaged or of a kind Windows can't read. " + Trouble(a));
            var name = Marshal.PtrToStringUTF8(archive_entry_pathname_utf8(p)) ?? Marshal.PtrToStringUni(archive_entry_pathname_w(p)); var kind = archive_entry_filetype(p); long t = archive_entry_mtime(p);
            e = new Entry { Name = kind is DIR or FILE or 0 ? Clean(name) : null, Size = archive_entry_size(p), Folder = kind == DIR || name?.EndsWith('/') == true, Locked = archive_entry_is_encrypted(p) != 0, Time = t is > 0 and < 253402300799 ? DateTimeOffset.FromUnixTimeSeconds(t).UtcDateTime : DateTime.MinValue }; return true; // links inside archives are left out
        }

        static List<Entry> All(string file, CancellationToken stop)
        {
            var i = new FileInfo(file); string key = $"{file}|{i.Length}|{i.LastWriteTimeUtc.Ticks}"; lock (kept) if (kept.Find(k => k.key == key).all is List<Entry> had) return had;
            var all = Open(file, a => { var l = new List<Entry>(); while (Next(a, out var e)) { stop.ThrowIfCancellationRequested(); if (e.Name != null) l.Add(e); } return l; });
            lock (kept) { kept.Add((key, all)); if (kept.Count > 3) kept.RemoveAt(0); } return all;
        }

        public static FileItem[] Read(string file, string inside, CancellationToken stop)
        {
            string at = inside.Length > 0 ? inside + "/" : "", folder = inside.Length > 0 ? Path.Combine(file, inside.Replace('/', '\\')) : file; var found = new Dictionary<string, FileItem>(StringComparer.OrdinalIgnoreCase);
            foreach (var e in All(file, stop))
            {
                if (!e.Name.StartsWith(at, StringComparison.OrdinalIgnoreCase) || e.Name.Length == at.Length) continue; string rest = e.Name[at.Length..]; int cut = rest.IndexOf('/'); string name = cut < 0 ? rest : rest[..cut]; bool dir = cut >= 0 || e.Folder;
                if (found.TryGetValue(name, out var had) && (had.IsFolder || !dir)) continue; found[name] = new FileItem { Name = name, Folder = folder, IsFolder = dir, Length = dir ? 0 : e.Size, ChangedUtc = cut < 0 ? e.Time : DateTime.MinValue, Packed = true };
            }
            return found.Values.ToArray();
        }

        // Takes files out. "names" are names inside "inside"; null means everything there. Gives back what now lies in the folder.
        public static List<string> Extract(string file, string inside, ICollection<string> names, string to, Job job)
        {
            string at = inside.Length > 0 ? inside + "/" : ""; var chosen = names?.ToHashSet(StringComparer.OrdinalIgnoreCase);
            bool Wanted(Entry e, out string rest) { rest = null; if (e.Name == null || !e.Name.StartsWith(at, StringComparison.OrdinalIgnoreCase) || e.Name.Length == at.Length) return false; rest = e.Name[at.Length..]; return chosen == null || chosen.Contains(rest.Split('/')[0]); }
            var all = All(file, job.Stop.Token).Where(e => Wanted(e, out _)).ToList(); job.AllFiles = all.Count(e => !e.Folder); job.Total = Math.Max(1, all.Sum(e => Math.Max(0, e.Size)));
            if (all.Any(e => e.Locked)) throw new Refused("This archive is locked with a password. PillDock can't open those yet.");
            if (new DriveInfo(Path.GetPathRoot(to)) is { DriveType: DriveType.Fixed or DriveType.Removable } d && job.Total > d.AvailableFreeSpace) throw new Refused($"There isn't enough room: this needs {Say.Size(job.Total)}, and {Say.Size(d.AvailableFreeSpace)} are free.");
            // If the archive came from the internet, so did everything in it. Windows then asks before a program from it starts.
            byte[] zone = null; try { zone = File.ReadAllBytes(file + ":Zone.Identifier"); } catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { }
            var top = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase); long room = job.Total + (64L << 20); Directory.CreateDirectory(to);
            string Place(string rest) { int cut = rest.IndexOf('/'); string head = cut < 0 ? rest : rest[..cut]; if (!top.TryGetValue(head, out var t)) top[head] = t = Names.Free(Path.Combine(to, head)); return cut < 0 ? t : Path.Combine(t, rest[(cut + 1)..].Replace('/', '\\')); }
            Open(file, a =>
            {
                var buffer = new byte[1 << 18];
                while (Next(a, out var e))
                {
                    job.Wait(); if (!Wanted(e, out var rest)) continue; string goal = Place(rest); if (!Names.Inside(goal, to)) continue; job.Now = Path.GetFileName(goal);
                    try
                    {
                        if (e.Folder) { Directory.CreateDirectory(goal); continue; }
                        Directory.CreateDirectory(Path.GetDirectoryName(goal)); if (File.Exists(goal)) goal = Names.Free(goal); string part = goal + FastCopy.Unfinished;
                        try
                        {
                            using (var w = new FileStream(part, FileMode.Create, FileAccess.Write, FileShare.None, 1 << 18))
                                while (true)
                                {
                                    job.Wait(); nint n; fixed (byte* b = buffer) n = archive_read_data(a, b, buffer.Length); if (n == 0) break; if (n < 0) throw new IOException("is damaged. " + Trouble(a));
                                    if ((room -= n) < 0) throw new Refused("This archive holds more than it says, so it was stopped."); w.Write(buffer, 0, (int)n); job.Add(n);
                                }
                            if (e.Time > DateTime.MinValue) File.SetLastWriteTimeUtc(part, e.Time); if (zone != null) try { File.WriteAllBytes(part + ":Zone.Identifier", zone); } catch (IOException) { } // a drive that can't keep it
                            File.Move(part, goal); job.Files++;
                        }
                        catch { try { File.Delete(part); } catch (IOException) { } throw; }
                    }
                    catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { job.Failed(rest, ex.Message); }
                }
                return 0;
            });
            return top.Values.ToList();
        }

        // One file out of an archive, to look at or open. It goes to a folder for passing things.
        public static string One(string path, CancellationToken stop)
        {
            if (!Split(path, out var file, out var inside) || inside.Length == 0) return path; int cut = inside.LastIndexOf('/'); var to = Path.Combine(Path.GetTempPath(), "PillDock", Guid.NewGuid().ToString("N")[..10]);
            var job = new Job { Title = "", Where = "" }; using var link = stop.Register(job.Cancel); return Extract(file, cut < 0 ? "" : inside[..cut], new[] { inside[(cut + 1)..] }, to, job).FirstOrDefault(Names.Exists);
        }
        public static void TidyTemp() { try { var d = new DirectoryInfo(Path.Combine(Path.GetTempPath(), "PillDock")); if (d.Exists) foreach (var x in d.GetDirectories()) if (x.CreationTimeUtc < DateTime.UtcNow.AddDays(-1)) x.Delete(true); } catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { } }

        // Packs files and folders into a new ZIP file.
        public static void Pack(IEnumerable<string> paths, string zip, Job job)
        {
            var all = new List<(string path, string name, long size, bool folder)>();
            void Take(string p, string name)
            {
                job.Wait(); if (!Directory.Exists(p)) { all.Add((p, name, new FileInfo(p).Length, false)); return; } var d = new DirectoryInfo(p); if (d.LinkTarget != null) { job.Failed(p, "is a link to another folder and was left out"); return; }
                var inner = d.GetFileSystemInfos(); if (inner.Length == 0) all.Add((p, name + "/", 0, true)); foreach (var i in inner) Take(i.FullName, name + "/" + i.Name);
            }
            foreach (var p in paths) Take(p, Path.GetFileName(p)); job.AllFiles = all.Count; job.Total = Math.Max(1, all.Sum(x => x.size)); string part = zip + FastCopy.Unfinished; var buffer = new byte[1 << 18];
            try
            {
                using (var z = new ZipArchive(new FileStream(part, FileMode.CreateNew, FileAccess.ReadWrite), ZipArchiveMode.Create))
                    foreach (var (path, name, size, folder) in all)
                    {
                        job.Wait(); job.Now = Path.GetFileName(path); if (folder) { z.CreateEntry(name); continue; }
                        try { using var r = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete); var e = z.CreateEntry(name, CompressionLevel.Optimal); var t = File.GetLastWriteTime(path); if (t.Year is >= 1980 and <= 2107) e.LastWriteTime = t; using var w = e.Open(); int n; while ((n = r.Read(buffer, 0, buffer.Length)) > 0) { w.Write(buffer, 0, n); job.Add(n); job.Wait(); } job.Files++; }
                        catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { job.Failed(path, FastCopy.Reason(ex)); }
                    }
                File.Move(part, zip);
            }
            catch { try { File.Delete(part); } catch (IOException) { } throw; }
        }
    }
}
