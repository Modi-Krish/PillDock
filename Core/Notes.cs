using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace PillDock
{
    // Notes the user puts on days of the calendar. Kept in one small file next to the settings, on this PC only.
    static class Notes
    {
        static readonly string file = Store.File("notes.json"); static Dictionary<string, List<string>> all;
        static string Key(DateTime d) => d.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);

        static Dictionary<string, List<string>> All
        {
            get
            {
                if (all != null) return all;
                try { if (File.Exists(file)) all = JsonSerializer.Deserialize<Dictionary<string, List<string>>>(File.ReadAllText(file)); }
                catch (Exception ex) when (ex is IOException || ex is JsonException || ex is UnauthorizedAccessException) { Log.Error("notes", ex); try { File.Copy(file, file + ".bad", true); } catch (IOException) { } } // keep what can't be read
                return all ??= new Dictionary<string, List<string>>();
            }
        }
        public static IReadOnlyList<string> On(DateTime d) => All.TryGetValue(Key(d), out var l) ? l : (IReadOnlyList<string>)Array.Empty<string>();
        public static void Add(DateTime d, string text) { if (!All.TryGetValue(Key(d), out var l)) All[Key(d)] = l = new List<string>(); l.Add(text); Save(); }
        public static void Change(DateTime d, int i, string text) { All[Key(d)][i] = text; Save(); }
        public static void Remove(DateTime d, int i) { var l = All[Key(d)]; l.RemoveAt(i); if (l.Count == 0) All.Remove(Key(d)); Save(); }

        static void Save()
        {
            try { File.WriteAllText(file + ".new", JsonSerializer.Serialize(All.OrderBy(p => p.Key).ToDictionary(p => p.Key, p => p.Value), new JsonSerializerOptions { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping })); File.Move(file + ".new", file, true); }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { Log.Error("notes", ex); }
        }
        public static void Forget() => all = null; // the self-test reads the file again
    }
}
