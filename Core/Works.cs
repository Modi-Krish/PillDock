using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Windows.Threading;
using PillDock.Files;

namespace PillDock
{
    // What PillDock Files is busy with, as the pill shows it. Files calls a few times a second while it works and is told what was pressed here.
    static class Works
    {
        static readonly ConcurrentDictionary<int, string> wishes = new ConcurrentDictionary<int, string>(); static Dispatcher ui; public static readonly List<Report> Now = new List<Report>();
        public static event Action Changed; public static event Action<Report> Begun, Ended;
        public static void Start() { ui = Dispatcher.CurrentDispatcher; Wire.Listen("Dock", Heard, () => ui.BeginInvoke(new Action(() => { if (Now.Count == 0) return; Now.Clear(); Changed?.Invoke(); }))); }

        static string Heard(string line)
        {
            Report r; try { r = JsonSerializer.Deserialize<Report>(line); } catch (JsonException) { return ""; } if (r == null) return ""; ui.BeginInvoke(new Action(() => Take(r))); return wishes.TryRemove(r.Id, out var w) ? w : "";
        }
        internal static void Take(Report r)
        {
            int at = Now.FindIndex(x => x.Id == r.Id); if (r.Over) { if (at >= 0) Now.RemoveAt(at); Ended?.Invoke(r); } else if (at >= 0) Now[at] = r; else { Now.Add(r); Begun?.Invoke(r); } Changed?.Invoke();
        }
        public static void Wish(int id, string what) => wishes[id] = what;
        public static double Part => Now.Count == 0 ? 0 : Now.Average(r => r.Part);
    }
}
