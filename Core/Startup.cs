using System;
using Microsoft.Win32;

namespace PillDock
{
    // "Start with Windows", through the per-user Run key. Windows is the single source of truth for it.
    static class Startup
    {
        const string Key = @"Software\Microsoft\Windows\CurrentVersion\Run", Name = "PillDock";
        static string Command => $"\"{Environment.ProcessPath}\"";
        public static bool Enabled
        {
            get { using var k = Registry.CurrentUser.OpenSubKey(Key); return string.Equals(k?.GetValue(Name) as string, Command, StringComparison.OrdinalIgnoreCase); }
            set { using var k = Registry.CurrentUser.CreateSubKey(Key); if (value) k.SetValue(Name, Command); else k.DeleteValue(Name, false); }
        }
    }
}
