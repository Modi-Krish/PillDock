using System;
using System.IO;
using System.Text.Json;

namespace PillDock
{
    // Where settings, the taskbar note and the error log live. A copy that already keeps its settings next to the
    // exe goes on doing so; a new install uses the user's own app data folder and leaves nothing beside the exe.
    static class Store
    {
        public static readonly string Folder = Pick();
        public static string File(string name) => Path.Combine(Folder, name);

        public static bool Beside => string.Equals(Path.GetFullPath(Folder), Path.GetFullPath(AppContext.BaseDirectory), StringComparison.OrdinalIgnoreCase); // a copy that keeps everything in its own folder

        // For somebody who declines the terms: not even an empty folder stays.
        public static void LeaveNothing() { try { if (!Beside && Directory.Exists(Folder) && Directory.GetFileSystemEntries(Folder).Length == 0) Directory.Delete(Folder); } catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { } }

        // Small lists of the user's own, such as notes. One that can't be read is kept beside the new one.
        public static T Read<T>(string name) where T : class
        {
            string file = File(name); try { return System.IO.File.Exists(file) ? JsonSerializer.Deserialize<T>(System.IO.File.ReadAllText(file)) : null; }
            catch (Exception ex) when (ex is IOException || ex is JsonException || ex is UnauthorizedAccessException) { Log.Error(name, ex); try { System.IO.File.Copy(file, file + ".bad", true); } catch (Exception no) when (no is IOException || no is UnauthorizedAccessException) { } return null; }
        }
        static readonly JsonSerializerOptions style = new JsonSerializerOptions { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
        public static void Write(string name, object what)
        {
            string file = File(name); try { System.IO.File.WriteAllText(file + ".new", JsonSerializer.Serialize(what, what.GetType(), style)); System.IO.File.Move(file + ".new", file, true); }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { Log.Error(name, ex); }
        }

        static string Pick()
        {
            if (System.IO.File.Exists(Path.Combine(AppContext.BaseDirectory, "settings.json"))) return AppContext.BaseDirectory;
            var own = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PillDock"); Directory.CreateDirectory(own); return own;
        }
    }
}
