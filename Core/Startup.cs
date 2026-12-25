using System;
using Microsoft.Win32;

namespace PillDock
{
    // "Start with Windows", through the per-user Run key. Windows is the single source of truth for it.
    static class Startup
    {
        const string Key = @"Software\Microsoft\Windows\CurrentVersion\Run", Name = "PillDock";
        static string Quoted(string path) => $"\"{path}\"";
        static string Now { get { using var k = Registry.CurrentUser.OpenSubKey(Key); return k?.GetValue(Name) as string; } }
        public static bool Enabled
        {
            get => string.Equals(Now, Quoted(Environment.ProcessPath), StringComparison.OrdinalIgnoreCase);
            set => Set(value, Environment.ProcessPath);
        }
        public static bool Used => Now != null; // by any copy
        public static bool Is(string path) => string.Equals(Now, Quoted(path), StringComparison.OrdinalIgnoreCase);
        public static void Set(bool on, string path) { using var k = Registry.CurrentUser.CreateSubKey(Key); if (on) k.SetValue(Name, Quoted(path)); else k.DeleteValue(Name, false); }
        // Takes the entry away only if it belongs to this copy.
        public static void Forget(string path) { if (string.Equals(Now, Quoted(path), StringComparison.OrdinalIgnoreCase)) Set(false, path); }
    }
}
