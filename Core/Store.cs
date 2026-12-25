using System;
using System.IO;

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

        static string Pick()
        {
            if (System.IO.File.Exists(Path.Combine(AppContext.BaseDirectory, "settings.json"))) return AppContext.BaseDirectory;
            var own = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PillDock"); Directory.CreateDirectory(own); return own;
        }
    }
}
