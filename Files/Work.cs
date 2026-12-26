using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace PillDock.Files
{
    // One longer piece of work. It runs in the background; whoever shows it asks now and then how far it is.
    sealed class Job
    {
        static int last; public readonly int Id = Interlocked.Increment(ref last); public string Title, Where, Now = ""; public long Total = 1; long done; public int Files, AllFiles, Left;
        public readonly CancellationTokenSource Stop = new CancellationTokenSource(); readonly ManualResetEventSlim go = new ManualResetEventSlim(true); public readonly DateTime Started = DateTime.UtcNow;
        public readonly ConcurrentQueue<(string path, string why)> Trouble = new ConcurrentQueue<(string, string)>(); public bool Over;
        readonly Queue<(DateTime at, long done)> marks = new Queue<(DateTime, long)>();

        public long Done => Interlocked.Read(ref done);
        public double Part => Math.Clamp((double)Done / Math.Max(1, Total), 0, 1);
        public void Add(long n) => Interlocked.Add(ref done, n);
        public void Failed(string path, string why) => Trouble.Enqueue((path, why));
        public bool Paused { get => !go.IsSet; set { if (value) go.Reset(); else go.Set(); } }
        public void Wait() { go.Wait(Stop.Token); Stop.Token.ThrowIfCancellationRequested(); }
        public void Cancel() { Stop.Cancel(); go.Set(); }

        // Over the last few seconds, so that it neither jumps about nor remembers a pause.
        public double Speed { get { var now = DateTime.UtcNow; marks.Enqueue((now, Done)); while (marks.Count > 2 && (now - marks.Peek().at).TotalSeconds > 4) marks.Dequeue(); var (at, was) = marks.Peek(); double s = (now - at).TotalSeconds; return s < .3 ? 0 : (Done - was) / s; } }
        public string Say() { double v = Paused ? 0 : Speed; var left = v > 1 ? TimeSpan.FromSeconds((Total - Done) / v) : TimeSpan.Zero; return Paused ? "Paused" : v < 1 ? "Working…" : $"{Files_()}{PillDock.Files.Say.Size((long)v)}/s" + (left.TotalSeconds < 2 ? "" : left.TotalMinutes < 1 ? $", {left.TotalSeconds:0} s left" : left.TotalHours < 1 ? $", {left.TotalMinutes:0} min left" : $", {left.TotalHours:0.0} h left"); }
        string Files_() => AllFiles > 1 ? $"{Files:N0} of {AllFiles:N0}, " : "";
    }

    static class Jobs
    {
        public static readonly List<Job> All = new List<Job>(); public static event Action Changed; public static bool Busy => All.Count > 0;
        // Runs in the background and calls back on this thread.
        public static async Task Run(Job job, Action work) { All.Add(job); Changed?.Invoke(); try { await Task.Run(work); } finally { job.Over = true; All.Remove(job); if (All.Count == 0) FastCopy.AllDone(); Changed?.Invoke(); } }
    }

    // What can be taken back, newest last.
    static class Undo
    {
        sealed class Step { public string What; public Func<Task> Back; }
        static readonly List<Step> steps = new List<Step>(); public static event Action Changed;
        public static string Next => steps.LastOrDefault()?.What;
        public static void Add(string what, Func<Task> back) { steps.Add(new Step { What = what, Back = back }); if (steps.Count > 40) steps.RemoveAt(0); Changed?.Invoke(); }
        public static async Task Take() { if (steps.Count == 0) return; var s = steps[^1]; steps.RemoveAt(steps.Count - 1); Changed?.Invoke(); await s.Back(); }
    }

    // Windows' own engine, for everything that involves the Recycle Bin. It also asks for administrator rights where they are needed.
    static class Engine
    {
        [ComImport, Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] interface IShellItem { }
        [ComImport, Guid("947AAB5F-0A5C-4C13-B4D6-4BF7836FC9F8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IFileOperation
        {
            void Advise(IntPtr sink, out uint cookie); void Unadvise(uint cookie); void SetOperationFlags(uint flags); void SetProgressMessage([MarshalAs(UnmanagedType.LPWStr)] string s); void SetProgressDialog(IntPtr d); void SetProperties(IntPtr p); void SetOwnerWindow(IntPtr h);
            void ApplyPropertiesToItem(IShellItem i); void ApplyPropertiesToItems(IntPtr i); void RenameItem(IShellItem i, [MarshalAs(UnmanagedType.LPWStr)] string name, IntPtr sink); void RenameItems(IntPtr i, [MarshalAs(UnmanagedType.LPWStr)] string name);
            void MoveItem(IShellItem i, IShellItem to, [MarshalAs(UnmanagedType.LPWStr)] string name, IntPtr sink); void MoveItems(IntPtr i, IShellItem to); void CopyItem(IShellItem i, IShellItem to, [MarshalAs(UnmanagedType.LPWStr)] string name, IntPtr sink); void CopyItems(IntPtr i, IShellItem to);
            void DeleteItem(IShellItem i, IntPtr sink); void DeleteItems(IntPtr i); void NewItem(IShellItem to, uint marks, [MarshalAs(UnmanagedType.LPWStr)] string name, [MarshalAs(UnmanagedType.LPWStr)] string template, IntPtr sink);
            [PreserveSig] int PerformOperations(); [PreserveSig] int GetAnyOperationsAborted(out bool aborted);
        }
        [ComImport, Guid("3AD05575-8857-4850-9277-11B85BDB8E09")] class FileOperation { }
        [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = false)] static extern void SHCreateItemFromParsingName(string path, IntPtr ctx, in Guid iid, [MarshalAs(UnmanagedType.Interface)] out IShellItem item);

        const uint ALLOWUNDO = 0x40, NOCONFIRMATION = 0x10, WANTNUKEWARNING = 0x4000, RECYCLEONDELETE = 0x80000, NOCONFIRMMKDIR = 0x200, SHOWELEVATION = 0x40000;

        // Deletes to the Recycle Bin. Where there is none (a USB stick, the network), Windows itself asks before anything is lost.
        public static Task<bool> Recycle(IntPtr owner, IReadOnlyList<string> paths) => Do(owner, ALLOWUNDO | RECYCLEONDELETE | WANTNUKEWARNING | SHOWELEVATION, (op, item) => { foreach (var p in paths) op.DeleteItem(item(p), IntPtr.Zero); });
        // Only after the user has been asked.
        public static Task<bool> Destroy(IntPtr owner, IReadOnlyList<string> paths) => Do(owner, NOCONFIRMATION | SHOWELEVATION, (op, item) => { foreach (var p in paths) op.DeleteItem(item(p), IntPtr.Zero); });
        public static Task<bool> Rename(IntPtr owner, string path, string name) => Do(owner, ALLOWUNDO | SHOWELEVATION, (op, item) => op.RenameItem(item(path), name, IntPtr.Zero));
        // For what our own engine wasn't allowed to do.
        public static Task<bool> Copy(IntPtr owner, IReadOnlyList<string> paths, string to, bool move) => Do(owner, ALLOWUNDO | NOCONFIRMMKDIR | SHOWELEVATION, (op, item) => { var folder = item(to); foreach (var p in paths) if (move) op.MoveItem(item(p), folder, null, IntPtr.Zero); else op.CopyItem(item(p), folder, null, IntPtr.Zero); });

        static Task<bool> Do(IntPtr owner, uint flags, Action<IFileOperation, Func<string, IShellItem>> fill)
        {
            var done = new TaskCompletionSource<bool>();
            var t = new Thread(() =>
            {
                try
                {
                    var op = (IFileOperation)new FileOperation(); op.SetOperationFlags(flags); if (Native.IsWindow(owner)) op.SetOwnerWindow(owner);
                    fill(op, p => { SHCreateItemFromParsingName(p, IntPtr.Zero, new Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE"), out var i); return i; });
                    int hr = op.PerformOperations(); op.GetAnyOperationsAborted(out bool stopped); Marshal.FinalReleaseComObject(op); done.SetResult(hr >= 0 && !stopped);
                }
                catch (Exception ex) { Log.Error("file operation", ex); done.SetResult(false); }
            }) { IsBackground = false, Name = "Windows file work" };
            t.SetApartmentState(ApartmentState.STA); t.Start(); return done.Task;
        }
    }

    // The Recycle Bin, read the way Windows keeps it: beside every deleted thing ($R…) lies a small note ($I…) saying where it came from.
    static class Bin
    {
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern int SHEmptyRecycleBin(IntPtr owner, string root, uint flags);
        [DllImport("shell32.dll")] static extern void SHChangeNotify(int what, uint flags, IntPtr a, IntPtr b);
        public const string Place = "bin:"; // stands in place of a path

        public sealed class Thing { public string Note, Data, From; public long Size; public DateTime Deleted; public bool Folder; }

        static IEnumerable<string> Bins() { string me = WindowsIdentity.GetCurrent().User.Value; foreach (var d in DriveInfo.GetDrives()) if (d.DriveType is DriveType.Fixed or DriveType.Removable && d.IsReady) { var p = Path.Combine(d.Name, "$Recycle.Bin", me); if (Directory.Exists(p)) yield return p; } }

        public static List<Thing> Read()
        {
            var list = new List<Thing>();
            foreach (var bin in Bins())
            {
                IEnumerable<string> notes; try { notes = Directory.GetFiles(bin, "$I*"); } catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { continue; }
                foreach (var note in notes)
                    try
                    {
                        var b = File.ReadAllBytes(note); if (b.Length < 28) continue; string from = BitConverter.ToInt64(b, 0) == 2 ? Encoding.Unicode.GetString(b, 28, Math.Min(b.Length - 28, BitConverter.ToInt32(b, 24) * 2)) : Encoding.Unicode.GetString(b, 24, Math.Min(520, b.Length - 24));
                        string data = Path.Combine(bin, "$R" + Path.GetFileName(note)[2..]); bool folder = Directory.Exists(data); if (!folder && !File.Exists(data)) continue; // its note was left over
                        list.Add(new Thing { Note = note, Data = data, From = from.TrimEnd('\0').Split('\0')[0], Size = BitConverter.ToInt64(b, 8), Deleted = DateTime.FromFileTimeUtc(BitConverter.ToInt64(b, 16)), Folder = folder });
                    }
                    catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException) { }
            }
            return list;
        }

        // Puts things back where they were. If something with that name is there by now, both stay.
        public static List<string> Restore(IEnumerable<Thing> things, Job job)
        {
            var back = new List<string>();
            foreach (var t in things)
                try { string to = Names.Free(t.From); Directory.CreateDirectory(Path.GetDirectoryName(to)); if (t.Folder) Directory.Move(t.Data, to); else File.Move(t.Data, to); back.Add(to); File.Delete(t.Note); }
                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { job.Failed(t.From, FastCopy.Reason(ex)); }
            Tell(); return back;
        }
        public static void Destroy(IEnumerable<Thing> things, Job job)
        {
            foreach (var t in things) try { if (t.Folder) { Free(t.Data); Directory.Delete(t.Data, true); } else { File.SetAttributes(t.Data, FileAttributes.Normal); File.Delete(t.Data); } File.Delete(t.Note); } catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { job.Failed(t.From, FastCopy.Reason(ex)); }
            Tell();
            static void Free(string d) { foreach (var f in Directory.EnumerateFiles(d, "*", new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = FileAttributes.ReparsePoint, IgnoreInaccessible = true })) if ((File.GetAttributes(f) & FileAttributes.ReadOnly) != 0) File.SetAttributes(f, FileAttributes.Normal); }
        }
        public static void Empty() { SHEmptyRecycleBin(IntPtr.Zero, null, 7); Tell(); }
        static void Tell() => SHChangeNotify(0x8000000, 0x1000, IntPtr.Zero, IntPtr.Zero); // the bin's picture on the desktop follows
    }
}
