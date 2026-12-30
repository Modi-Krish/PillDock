using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using Microsoft.Win32;

namespace PillDock
{
    // A program that starts by itself when somebody signs in.
    sealed class Launch { public string Name, Maker, Exe, Entry; public bool On, Mine; internal string List; } // "Mine": of this user alone, so it can be switched without administrator rights

    // The same list as in the Task Manager, switched in the same way: nothing is removed, Windows only notes that the entry is off.
    static class Launches
    {
        internal static string Base = @"Software\Microsoft\Windows\CurrentVersion", Folder = Environment.GetFolderPath(Environment.SpecialFolder.Startup); internal static bool OnlyMine; // the self-test has a list of its own
        const string Notes = @"\Explorer\StartupApproved\";

        public static List<Launch> All()
        {
            var list = new List<Launch>(); Keys(Registry.CurrentUser, @"\Run", "Run", true); Files(Folder, true);
            if (!OnlyMine) { Keys(Registry.LocalMachine, @"\Run", "Run", false); using (var old = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry32)) Keys(old, @"\Run", "Run32", false); Files(Environment.GetFolderPath(Environment.SpecialFolder.CommonStartup), false); }
            return list.GroupBy(l => (l.Name, l.Exe?.ToLowerInvariant())).Select(g => g.First()).OrderByDescending(l => l.On).ThenBy(l => l.Name, StringComparer.CurrentCultureIgnoreCase).ToList();

            void Keys(RegistryKey root, string where, string notes, bool mine)
            {
                using var k = root.OpenSubKey(Base + where); if (k == null) return; foreach (var n in k.GetValueNames()) if (k.GetValue(n) is string line && line.Length > 0) Add(n, Program(line), mine, notes, n);
            }
            void Files(string folder, bool mine) { if (!Directory.Exists(folder)) return; foreach (var f in Directory.GetFiles(folder)) if (!f.EndsWith(".ini", StringComparison.OrdinalIgnoreCase)) Add(Path.GetFileNameWithoutExtension(f), f, mine, "StartupFolder", Path.GetFileName(f)); }
            void Add(string name, string exe, bool mine, string notes, string entry)
            {
                var l = new Launch { Name = name, Exe = exe, Mine = mine, List = notes, Entry = entry, On = Is(mine, notes, entry) };
                try { if (exe != null && exe.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && File.Exists(exe)) { var v = FileVersionInfo.GetVersionInfo(exe); if (!string.IsNullOrWhiteSpace(v.FileDescription)) l.Name = v.FileDescription.Trim(); l.Maker = v.CompanyName?.Trim(); } } catch (IOException) { } list.Add(l);
            }
        }

        // The program in a command line, with or without quotes and with words after it.
        internal static string Program(string line)
        {
            line = Environment.ExpandEnvironmentVariables(line.Trim()); if (line.StartsWith('"')) { int end = line.IndexOf('"', 1); return end > 0 ? line[1..end] : line.Trim('"'); }
            int exe = line.IndexOf(".exe", StringComparison.OrdinalIgnoreCase); return exe > 0 ? line[..(exe + 4)] : line.Split(' ')[0];
        }

        // Windows' note is twelve bytes, and the first one is odd while the entry is off. Without a note it is on.
        static bool Is(bool mine, string list, string entry) { using var k = (mine ? Registry.CurrentUser : Registry.LocalMachine).OpenSubKey(Base + Notes + list); return k?.GetValue(entry) is not byte[] { Length: > 0 } b || (b[0] & 1) == 0; }

        public static bool Set(Launch l, bool on)
        {
            if (!l.Mine) return false; using var k = Registry.CurrentUser.CreateSubKey(Base + Notes + l.List); var b = new byte[12]; b[0] = (byte)(on ? 2 : 3); if (!on) BitConverter.GetBytes(DateTime.UtcNow.ToFileTimeUtc()).CopyTo(b, 4); k.SetValue(l.Entry, b, RegistryValueKind.Binary); l.On = on; return true;
        }
    }
}
