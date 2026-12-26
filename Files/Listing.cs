using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.IO.Enumeration;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Media;

namespace PillDock.Files
{
    enum Column { Name, Changed, Kind, Size }

    // One file or folder in the list. Its picture and its kind are only looked up once its row is on the screen.
    sealed class FileItem : INotifyPropertyChanged
    {
        public string Name { get; init; }
        public string Folder { get; init; }
        public bool IsFolder { get; init; }
        public long Length { get; init; }
        public DateTime ChangedUtc { get; init; }
        public FileAttributes Marks { get; init; }

        public bool Packed { get; init; }            // lies inside an archive
        public string Where { get; init; }           // for things found below this folder, or in the Recycle Bin: where they are or were
        public Bin.Thing Thrown { get; init; }       // in the Recycle Bin

        public string Path => Thrown?.Data ?? System.IO.Path.Combine(Folder, Name);
        public string Ending { get { int dot = IsFolder ? -1 : Name.LastIndexOf('.'); return dot > 0 ? Name[dot..].ToLowerInvariant() : ""; } }
        public string Changed => ChangedUtc.Year < 1602 ? "" : Say.When(ChangedUtc.ToLocalTime(), DateTime.Now);
        public string Size => weighed >= 0 ? Say.Size(weighed) : IsFolder ? Thrown != null ? Say.Size(Length) : "" : Say.Size(Length);

        // Folders only have a size once somebody has asked for it.
        long weighed = -1; double share; public long Weighed { get => weighed; set { weighed = value; Tell(nameof(Size)); } }
        public double Share { get => share; set { share = value; Tell(nameof(Share)); } } // of the largest one here, 0 to 1
        bool renaming, target; public bool Renaming { get => renaming; set { renaming = value; Tell(nameof(Renaming)); } } public bool IsTarget { get => target; set { if (target == value) return; target = value; Tell(nameof(IsTarget)); } }
        bool cut; public bool Cut { get => cut; set { if (cut == value) return; cut = value; Tell(nameof(Strength)); } }
        void Tell(string what) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(what));
        // Nothing about it has changed, so its row can stay as it is.
        public bool Like(FileItem o) => o.Name == Name && o.Length == Length && o.ChangedUtc == ChangedUtc && o.Marks == Marks && o.IsFolder == IsFolder && o.Folder == Folder;
        public double Strength => cut ? .45 : (Marks & FileAttributes.Hidden) != 0 ? .55 : 1;

        ImageSource icon; string kind; bool asked;
        public ImageSource Icon { get { Ask(); return icon; } }
        public string Kind { get { Ask(); return kind; } }
        public string Detail => Where ?? Kind; // the third column
        ImageSource picture; bool wanted;
        // A look into the file for the picture view, or its icon until that has arrived.
        public ImageSource Picture { get { if (!wanted) { wanted = true; Thumbs.Get(this, i => { if (i != null) { picture = i; Tell(nameof(Picture)); Tell(nameof(IsPhoto)); } }); } return picture ?? Icon; } }
        public bool IsPhoto => picture != null;
        public void Forget() { picture = null; wanted = false; } // the row has left the screen for good
        void Ask() { if (asked) return; asked = true; FileIcons.Get(this, (i, k) => { icon = i; kind = k; PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(null)); }); }
        public event PropertyChangedEventHandler PropertyChanged;
        public override string ToString() => Name; // what a screen reader says
    }

    static class Say
    {
        public static string Size(long bytes)
        {
            if (bytes < 1024) return bytes == 1 ? "1 byte" : bytes + " bytes";
            string[] units = { "KB", "MB", "GB", "TB", "PB" }; double n = bytes / 1024.0; int u = 0; while (n >= 999.5 && u < units.Length - 1) { n /= 1024; u++; }
            return (n < 9.95 ? n.ToString("0.0") : n.ToString("0")) + " " + units[u];
        }
        public static string When(DateTime t, DateTime now) => t.Date == now.Date ? "Today, " + t.ToShortTimeString() : t.Date == now.Date.AddDays(-1) ? "Yesterday, " + t.ToShortTimeString() : t.ToShortDateString() + "  " + t.ToShortTimeString();
        public static string Count(int n, string one, string many) => n == 1 ? "1 " + one : n.ToString("N0") + " " + many;
    }

    // Reads folders. Never called on a window's own thread, because any disk can be slow or asleep.
    static class Listing
    {
        [DllImport("shlwapi.dll", CharSet = CharSet.Unicode)] static extern int StrCmpLogicalW(string a, string b);
        static readonly Comparer<string> natural = Comparer<string>.Create(StrCmpLogicalW); // file 2 before file 10, like Explorer

        // Any place that can be shown: a folder, the inside of an archive, or the Recycle Bin.
        internal static int Brake; // for the tests: every folder takes this many milliseconds longer
        public static FileItem[] Show(string place, bool hidden, CancellationToken stop)
        {
            if (Brake > 0) { stop.WaitHandle.WaitOne(Brake); stop.ThrowIfCancellationRequested(); }
            if (place == Bin.Place) return Bin.Read().Select(t => new FileItem { Name = Path.GetFileName(t.From), Folder = Path.GetDirectoryName(t.From) ?? "", IsFolder = t.Folder, Length = t.Size, ChangedUtc = t.Deleted, Where = Path.GetDirectoryName(t.From), Thrown = t }).ToArray();
            if (!Directory.Exists(place) && Archives.Split(place, out var file, out var inside)) return Archives.Read(file, inside, stop);
            return Read(place, hidden, stop);
        }

        public static FileItem[] Read(string folder, bool hidden, CancellationToken stop)
        {
            var found = new List<FileItem>();
            foreach (var e in new FileSystemEnumerable<FileItem>(folder, (ref FileSystemEntry e) => new FileItem { Name = e.FileName.ToString(), Folder = folder, IsFolder = e.IsDirectory, Length = e.IsDirectory ? 0 : e.Length, ChangedUtc = e.LastWriteTimeUtc.UtcDateTime, Marks = e.Attributes },
                new EnumerationOptions { AttributesToSkip = hidden ? 0 : FileAttributes.Hidden | FileAttributes.System, IgnoreInaccessible = false, BufferSize = 1 << 16, ReturnSpecialDirectories = false }))
            { if ((found.Count & 1023) == 0) stop.ThrowIfCancellationRequested(); found.Add(e); }
            return found.ToArray();
        }

        // Folders always come first. Equal ones keep the order of their names.
        public static FileItem[] Sort(FileItem[] list, Column by, bool down, CancellationToken stop)
        {
            var q = list.AsParallel().WithCancellation(stop).OrderBy(e => !e.IsFolder);
            q = by switch
            {
                Column.Changed => down ? q.ThenByDescending(e => e.ChangedUtc) : q.ThenBy(e => e.ChangedUtc),
                Column.Size => down ? q.ThenByDescending(e => Math.Max(e.Length, e.Weighed)) : q.ThenBy(e => Math.Max(e.Length, e.Weighed)),
                Column.Kind => down ? q.ThenByDescending(e => e.Ending, StringComparer.Ordinal) : q.ThenBy(e => e.Ending, StringComparer.Ordinal),
                _ => down ? q.ThenByDescending(e => e.Name, natural) : q.ThenBy(e => e.Name, natural),
            };
            return (by == Column.Name ? q : q.ThenBy(e => e.Name, natural)).ToArray();
        }
    }

    // Icons and kinds of files. Files of one type share one icon; programs, shortcuts and folders with a look of their own get theirs.
    static class FileIcons
    {
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct INFO { public IntPtr Icon; public int Index; public uint Marks; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string Name; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)] public string Kind; }
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern IntPtr SHGetFileInfo(string path, uint marks, ref INFO info, int size, uint flags);

        static readonly HashSet<string> own = new HashSet<string> { ".exe", ".lnk", ".url", ".ico", ".cur", ".ani", ".scr", ".appref-ms", ".msc", ".cpl" };
        static readonly Dictionary<string, (ImageSource icon, string kind)> known = new Dictionary<string, (ImageSource, string)>();
        static readonly Dictionary<string, List<Action<ImageSource, string>>> waiting = new Dictionary<string, List<Action<ImageSource, string>>>();
        const int Most = 1500, Side = 48;

        public static void Get(FileItem e, Action<ImageSource, string> done)
        {
            bool special = e.Packed || e.Thrown != null ? false : e.IsFolder ? (e.Marks & (FileAttributes.ReadOnly | FileAttributes.System)) != 0 : own.Contains(e.Ending); // Windows marks folders with an icon of their own like this
            string key = special ? e.Path : e.IsFolder ? "folder" : "." + e.Ending; string sample = e.Packed ? Sample(e) : e.Path; if (sample == null) { done(null, Kind(e.Ending, e.IsFolder)); return; }
            if (known.TryGetValue(key, out var hit)) { done(hit.icon, hit.kind); return; }
            if (waiting.TryGetValue(key, out var others)) { others.Add(done); return; }
            waiting[key] = new List<Action<ImageSource, string>> { done };
            string ending = e.Ending; bool folder = e.IsFolder;
            Icons.Load(sample, Side, () => Kind(ending, folder), (icon, kind) =>
            {
                if (known.Count > Most) known.Clear();
                known[key] = (icon, kind); if (waiting.Remove(key, out var all)) foreach (var a in all) a(icon, kind);
            });
        }
        // What lies in an archive has no file Windows could ask for an icon. An empty one of the same kind in our own temporary folder does just as well.
        static string Sample(FileItem e)
        {
            try { var d = Path.Combine(Path.GetTempPath(), "PillDock"); if (e.IsFolder) { Directory.CreateDirectory(d); return d; } var f = Path.Combine(d, "kind" + (e.Ending.Length > 12 ? "" : e.Ending)); if (!File.Exists(f)) { Directory.CreateDirectory(d); File.WriteAllBytes(f, Array.Empty<byte>()); } return f; } catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException) { return null; }
        }
        static string Kind(string ending, bool folder)
        {
            const uint TYPENAME = 0x400, BYNAME = 0x10; var i = new INFO(); // asks by name only, the file itself is not touched
            return SHGetFileInfo(folder ? "folder" : "file" + ending, folder ? 0x10u : 0x80u, ref i, Marshal.SizeOf<INFO>(), TYPENAME | BYNAME) != IntPtr.Zero ? i.Kind : "";
        }
    }

    // The folders in the sidebar.
    static class Places
    {
        [DllImport("shell32.dll")] static extern int SHGetKnownFolderPath(in Guid id, uint flags, IntPtr token, out IntPtr path);
        public static string Home => Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        public static List<(string name, string glyph, string path)> Own()
        {
            string Of(Environment.SpecialFolder f) => Environment.GetFolderPath(f); string down = null;
            if (SHGetKnownFolderPath(new Guid("374DE290-123F-4565-9164-39C4925E467B"), 0, IntPtr.Zero, out var p) == 0) down = Marshal.PtrToStringUni(p); Marshal.FreeCoTaskMem(p);
            return new List<(string, string, string)>
            {
                ("Home", "\uE80F", Home), ("Desktop", "\uE8FC", Of(Environment.SpecialFolder.DesktopDirectory)), ("Downloads", "\uE896", down), ("Documents", "\uE8A5", Of(Environment.SpecialFolder.MyDocuments)),
                ("Pictures", "\uE91B", Of(Environment.SpecialFolder.MyPictures)), ("Music", "\uE8D6", Of(Environment.SpecialFolder.MyMusic)), ("Videos", "\uE8B2", Of(Environment.SpecialFolder.MyVideos)),
            }.Where(x => !string.IsNullOrEmpty(x.Item3)).ToList();
        }
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern Microsoft.Win32.SafeHandles.SafeFileHandle CreateFile(string name, uint access, uint share, IntPtr sec, uint mode, uint flags, IntPtr template);
        [DllImport("kernel32.dll", SetLastError = true)] static extern bool DeviceIoControl(Microsoft.Win32.SafeHandles.SafeFileHandle h, uint code, int[] input, int inSize, byte[] output, int outSize, out int got, IntPtr o);
        // Something that may be pulled out: USB sticks and memory cards, but also large USB disks, which Windows counts as fixed.
        public static bool Loose(string root)
        {
            try
            {
                var kind = new DriveInfo(root).DriveType; if (kind == DriveType.Removable) return true; if (kind != DriveType.Fixed) return false; using var h = CreateFile(@"\\.\" + root.TrimEnd('\\'), 0, 3, IntPtr.Zero, 3, 0, IntPtr.Zero); var o = new byte[1024];
                return !h.IsInvalid && DeviceIoControl(h, 0x2D1400, new[] { 0, 0, 0 }, 12, o, o.Length, out int got, IntPtr.Zero) && got >= 32 && BitConverter.ToInt32(o, 28) == 7;
            }
            catch (Exception ex) when (ex is IOException || ex is ArgumentException) { return false; }
        }
        public static List<(string name, string path, long size, long free, bool loose)> Drives()
        {
            var list = new List<(string, string, long, long, bool)>();
            foreach (var d in DriveInfo.GetDrives())
                try { if (d.IsReady) list.Add((string.IsNullOrEmpty(d.VolumeLabel) ? d.DriveType == DriveType.Removable ? "USB drive" : "Local disk" : d.VolumeLabel, d.Name, d.TotalSize, d.AvailableFreeSpace, Loose(d.Name))); }
                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { } // pulled out just now
            return list;
        }
    }
}
