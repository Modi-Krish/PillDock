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

        static string Pick()
        {
            if (System.IO.File.Exists(Path.Combine(AppContext.BaseDirectory, "settings.json"))) return AppContext.BaseDirectory;
            var own = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PillDock"); Directory.CreateDirectory(own); return own;
        }
    }
}
