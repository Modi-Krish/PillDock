using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;

namespace PillDock.Files
{
    enum Shape { List, Pictures, Space }

    // What PillDock Files remembers between two starts: how it looked, what was open and what is pinned. Kept in one small file on this PC.
    sealed class Memory
    {
        public List<string> Tabs { get; set; } = new List<string>(); public int Tab { get; set; }
        public List<string> Pins { get; set; } = new List<string>();
        public Shape View { get; set; } public Column By { get; set; } public bool Down { get; set; } public bool Hidden { get; set; }
        public int[] Window { get; set; } public bool Full { get; set; }
        public DateTime Reopen { get; set; } // set when windows close for an update, so that they come back

        static string Place => Store.File("files.json");
        public static Memory Load() { try { if (File.Exists(Place)) return JsonSerializer.Deserialize<Memory>(File.ReadAllText(Place)) ?? new Memory(); } catch (Exception ex) when (ex is IOException || ex is JsonException || ex is UnauthorizedAccessException) { Log.Error("files memory", ex); } return new Memory(); }
        public void Save() { try { File.WriteAllText(Place + ".new", JsonSerializer.Serialize(this)); File.Move(Place + ".new", Place, true); } catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { Log.Error("files memory", ex); } }
    }
}
