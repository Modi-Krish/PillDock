using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.IO.Enumeration;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace PillDock.Files
{
    // Looks through a folder and everything in it, several folders at a time. Links to other folders are not followed.
    static class Finder
    {
        public const int Most = 20000;
        static readonly EnumerationOptions calm = new EnumerationOptions { AttributesToSkip = 0, IgnoreInaccessible = true, BufferSize = 1 << 16 };

        // Every word has to be in the name, in any order. With * or ? the whole name has to fit.
        public static Func<string, bool> Match(string text)
        {
            var words = text.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            return name => words.All(w => w.IndexOfAny(new[] { '*', '?' }) >= 0 ? FileSystemName.MatchesSimpleExpression(w, name) : name.Contains(w, StringComparison.CurrentCultureIgnoreCase));
        }

        static void Walk(string top, CancellationToken stop, Func<string, IEnumerable<string>> each)
        {
            using var todo = new BlockingCollection<string>(new ConcurrentStack<string>()); int open = 1; todo.Add(top);
            void Work() { foreach (var d in todo.GetConsumingEnumerable()) { try { if (!stop.IsCancellationRequested) foreach (var sub in each(d)) { Interlocked.Increment(ref open); todo.Add(sub); } } catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { } if (Interlocked.Decrement(ref open) == 0) todo.CompleteAdding(); } }
            Task.WaitAll(Enumerable.Range(0, Math.Clamp(Environment.ProcessorCount / 2, 2, 6)).Select(_ => Task.Factory.StartNew(Work, TaskCreationOptions.LongRunning)).ToArray()); stop.ThrowIfCancellationRequested();
        }

        // Hands over what it has found a few times a second.
        public static void Search(string top, string text, bool hidden, CancellationToken stop, Action<List<FileItem>> some)
        {
            var match = Match(text); var found = new List<FileItem>(); var gate = new object(); int all = 0; long next = Environment.TickCount64 + 120; string root = top.TrimEnd('\\');
            Walk(top, stop, folder =>
            {
                var subs = new List<string>(); string where = folder.Length > root.Length ? folder[(root.Length + 1)..] : "";
                foreach (var e in new FileSystemEnumerable<FileItem>(folder, (ref FileSystemEntry e) => new FileItem { Name = e.FileName.ToString(), Folder = folder, IsFolder = e.IsDirectory, Length = e.IsDirectory ? 0 : e.Length, ChangedUtc = e.LastWriteTimeUtc.UtcDateTime, Marks = e.Attributes, Where = where }, calm))
                {
                    if (!hidden && (e.Marks & (FileAttributes.Hidden | FileAttributes.System)) != 0) continue; if (e.IsFolder && (e.Marks & FileAttributes.ReparsePoint) == 0) subs.Add(e.Path);
                    if (match(e.Name)) lock (gate) { if (all++ >= Most) return Array.Empty<string>(); found.Add(e); }
                }
                lock (gate) if (found.Count > 0 && Environment.TickCount64 > next) { next = Environment.TickCount64 + 250; some(found); found = new List<FileItem>(); }
                return Volatile.Read(ref all) >= Most ? Array.Empty<string>() : subs;
            });
            if (found.Count > 0) some(found);
        }

        // How much is in a folder. The number grows while it counts.
        public static long Weigh(string top, CancellationToken stop, Action<long> soFar = null)
        {
            long sum = 0, next = Environment.TickCount64 + 200;
            Walk(top, stop, folder =>
            {
                long here = 0; var subs = new List<string>();
                foreach (var (name, size, dir, link) in new FileSystemEnumerable<(string, long, bool, bool)>(folder, (ref FileSystemEntry e) => (e.IsDirectory ? e.FileName.ToString() : null, e.IsDirectory ? 0 : e.Length, e.IsDirectory, (e.Attributes & FileAttributes.ReparsePoint) != 0), calm)) { here += size; if (dir && !link) subs.Add(Path.Combine(folder, name)); }
                long now = Interlocked.Add(ref sum, here); if (soFar != null && Environment.TickCount64 > Interlocked.Read(ref next)) { Interlocked.Exchange(ref next, Environment.TickCount64 + 200); soFar(now); } return subs;
            });
            return sum;
        }
    }
}
