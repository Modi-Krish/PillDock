using System;
using System.Collections.Generic;
using System.Threading;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace PillDock.Files
{
    // Small pictures of what is in files. Whatever was asked for last comes first, because that is what is on the screen now.
    static class Thumbs
    {
        public const int Side = 192; const long Room = 72L << 20; // memory for pictures, all windows together
        static readonly Stack<(string key, string path, Action<BitmapSource> done, Dispatcher ui)> todo = new Stack<(string, string, Action<BitmapSource>, Dispatcher)>(); static readonly Dictionary<string, BitmapSource> kept = new Dictionary<string, BitmapSource>(); static readonly Queue<string> order = new Queue<string>(); static long used; static bool started;

        public static void Get(FileItem e, Action<ImageSource> done)
        {
            if (e.IsFolder || e.Packed || e.Thrown != null) return; string key = e.Path + "|" + e.ChangedUtc.Ticks; lock (kept) if (kept.TryGetValue(key, out var had)) { done(had); return; }
            lock (todo) { if (todo.Count > 600) todo.Clear(); todo.Push((key, e.Path, done, Dispatcher.CurrentDispatcher)); Monitor.Pulse(todo); }
            if (started) return; started = true; for (int i = 0; i < 3; i++) { var t = new Thread(Work) { IsBackground = true, Name = "Pictures", Priority = ThreadPriority.BelowNormal }; t.SetApartmentState(ApartmentState.STA); t.Start(); }
        }
        static void Work()
        {
            while (true)
            {
                (string key, string path, Action<BitmapSource> done, Dispatcher ui) job; lock (todo) { while (todo.Count == 0) Monitor.Wait(todo); job = todo.Pop(); }
                BitmapSource p = null; try { p = Icons.Look(job.path, Side); } catch (Exception ex) { Log.Error("picture of " + System.IO.Path.GetExtension(job.path), ex); }
                if (p != null) lock (kept) if (kept.TryAdd(job.key, p)) { order.Enqueue(job.key); used += p.PixelWidth * p.PixelHeight * 4L; while (used > Room && order.Count > 1) { var old = order.Dequeue(); if (kept.Remove(old, out var q)) used -= q.PixelWidth * q.PixelHeight * 4L; } }
                job.ui.BeginInvoke(DispatcherPriority.Background, new Action(() => job.done(p)));
            }
        }
        public static void Clear() { lock (kept) { kept.Clear(); order.Clear(); used = 0; } }
    }
}
