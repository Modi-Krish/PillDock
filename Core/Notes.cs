using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace PillDock
{
    // Notes the user puts on days of the calendar. Kept in one small file next to the settings, on this PC only.
    static class Notes
    {
        const string File = "notes.json"; static Dictionary<string, List<string>> all;
        static string Key(DateTime d) => d.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        static Dictionary<string, List<string>> All => all ??= Store.Read<Dictionary<string, List<string>>>(File) ?? new Dictionary<string, List<string>>();

        public static IReadOnlyList<string> On(DateTime d) => All.TryGetValue(Key(d), out var l) ? l : (IReadOnlyList<string>)Array.Empty<string>();
        public static void Add(DateTime d, string text) { if (!All.TryGetValue(Key(d), out var l)) All[Key(d)] = l = new List<string>(); l.Add(text); Save(); }
        public static void Change(DateTime d, int i, string text) { All[Key(d)][i] = text; Save(); }
        public static void Remove(DateTime d, int i) { var l = All[Key(d)]; l.RemoveAt(i); if (l.Count == 0) All.Remove(Key(d)); Save(); }
        static void Save() => Store.Write(File, All.OrderBy(p => p.Key).ToDictionary(p => p.Key, p => p.Value));
        public static void Forget() => all = null; // the self-test reads the file again

        // A note that names a time, such as "Lunch 13:00", stands at that time of the day. Tells the time and the words without it.
        static readonly Regex clock = new Regex(@"(?<![\d:.,])(?:(?<h>[01]?\d|2[0-3]):(?<m>[0-5]\d)(?:\s?(?<p>[ap])\.?m\.?)?|(?<h>1[0-2]|0?[1-9])\s?(?<p>[ap])\.?m\.?)(?![\d:%]|[.,]\d)", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        public static (TimeSpan? time, string words) Timed(string note)
        {
            var m = clock.Match(note); if (!m.Success) return (null, note); int h = int.Parse(m.Groups["h"].Value), min = m.Groups["m"].Success ? int.Parse(m.Groups["m"].Value) : 0;
            if (m.Groups["p"].Success) { if (h is 0 or > 12) return (null, note); h = h % 12 + (char.ToLowerInvariant(m.Groups["p"].Value[0]) == 'p' ? 12 : 0); }
            string before = Regex.Replace(note[..m.Index].TrimEnd(), @"(^|\s)(at|um|@)$", "", RegexOptions.IgnoreCase), words = Regex.Replace(before + " " + note[(m.Index + m.Length)..], @"\s+", " ").Trim(' ', ',', '-', '–', ':'); return (new TimeSpan(h, min, 0), words.Length == 0 ? note : words);
        }
    }

    // Things to do, on no day in particular. Kept the same way.
    static class Todo
    {
        public sealed class Item { public string Text { get; set; } public bool Done { get; set; } }
        const string File = "todo.json"; static List<Item> all; public static event Action Changed;
        public static IReadOnlyList<Item> All => List; static List<Item> List => all ??= Store.Read<List<Item>>(File)?.Where(i => !string.IsNullOrWhiteSpace(i?.Text)).ToList() ?? new List<Item>();
        public static int Open => List.Count(i => !i.Done);
        public static void Add(string text) { List.Insert(0, new Item { Text = text }); Save(); }
        public static void Tick(Item i) { i.Done = !i.Done; Save(); }
        public static void Remove(Item i) { List.Remove(i); Save(); }
        static void Save() { Store.Write(File, List); Changed?.Invoke(); } public static void Forget() => all = null;
    }
}
