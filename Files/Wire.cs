using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Pipes;
using System.Security.Principal;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace PillDock.Files
{
    // The line between PillDock's processes: a pipe only this user's own programs can open. One message per line.
    static class Wire
    {
        static string Name(string what) => $"PillDock.{what}.{WindowsIdentity.GetCurrent().User.Value}.{System.Diagnostics.Process.GetCurrentProcess().SessionId}" + (Environment.GetEnvironmentVariable("PILLDOCK_LINE") ?? ""); // tests have lines of their own

        // Takes calls until the process ends. Every caller may stay on the line; what "heard" returns is sent back.
        public static void Listen(string what, Func<string, string> heard, Action hungUp = null)
        {
            var t = new Thread(() =>
            {
                while (true)
                    try
                    {
                        var p = new NamedPipeServerStream(Name(what), PipeDirection.InOut, NamedPipeServerStream.MaxAllowedServerInstances, PipeTransmissionMode.Byte, PipeOptions.CurrentUserOnly | PipeOptions.Asynchronous); p.WaitForConnection();
                        Task.Run(() => { try { using (p) { using var r = new StreamReader(p, Encoding.UTF8, false, 1024, true); using var w = new StreamWriter(p, new UTF8Encoding(false), 1024, true) { AutoFlush = true }; while (r.ReadLine() is string line) w.WriteLine(heard(line) ?? ""); } } catch (IOException) { } catch (ObjectDisposedException) { } finally { hungUp?.Invoke(); } });
                    }
                    catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { Log.Error("line " + what, ex); Thread.Sleep(2000); }
            }) { IsBackground = true, Name = "Line " + what }; t.Start();
        }

        public sealed class Caller : IDisposable
        {
            readonly NamedPipeClientStream p; readonly StreamReader r; readonly StreamWriter w;
            public Caller(string what, int ms) { p = new NamedPipeClientStream(".", Name(what), PipeDirection.InOut, PipeOptions.CurrentUserOnly | PipeOptions.Asynchronous); p.Connect(ms); r = new StreamReader(p, Encoding.UTF8, false, 1024, true); w = new StreamWriter(p, new UTF8Encoding(false), 1024, true) { AutoFlush = true }; }
            public string Say(string line) { w.WriteLine(line.Replace("\r", " ").Replace("\n", " ")); return r.ReadLine(); }
            public void Dispose() { p.Dispose(); }
        }
        // One question, one answer. Null when nobody is there.
        public static string Ask(string what, string line, int ms = 300) { try { using var c = new Caller(what, ms); return c.Say(line); } catch (Exception ex) when (ex is TimeoutException || ex is IOException || ex is UnauthorizedAccessException) { return null; } }
    }

    // What the pill shows about work in PillDock Files.
    sealed class Report { public int Id { get; set; } public string Title { get; set; } public string Now { get; set; } public string Text { get; set; } public double Part { get; set; } public bool Paused { get; set; } public bool Over { get; set; } public int Trouble { get; set; } }

    // Tells the dock how far the work is, four times a second while there is any, and takes back what was pressed there.
    static class Teller
    {
        static bool on; static readonly Dictionary<int, Job> seen = new Dictionary<int, Job>();
        public static void Start() => Jobs.Changed += () => { lock (seen) foreach (var j in Jobs.All) seen[j.Id] = j; if (on) return; on = true; Task.Run(Tell); };
        static void Tell()
        {
            Wire.Caller line = null; int misses = 0;
            try
            {
                while (true)
                {
                    List<Job> now; lock (seen) now = new List<Job>(seen.Values); if (now.Count == 0) break;
                    foreach (var j in now)
                    {
                        bool over = j.Over; if (over) lock (seen) seen.Remove(j.Id); if (over && (DateTime.UtcNow - j.Started).TotalMilliseconds < 700) continue; if (!over && (DateTime.UtcNow - j.Started).TotalMilliseconds < 500) continue; // too short to be worth a word
                        try { line ??= new Wire.Caller("Dock", 200); var back = line.Say(JsonSerializer.Serialize(new Report { Id = j.Id, Title = j.Title, Now = j.Now, Text = j.Say(), Part = j.Part, Paused = j.Paused, Over = over, Trouble = j.Trouble.Count })); if (back == "stop") j.Cancel(); else if (back == "pause") j.Paused = true; else if (back == "go") j.Paused = false; misses = 0; }
                        catch (Exception ex) when (ex is TimeoutException || ex is IOException || ex is UnauthorizedAccessException) { line?.Dispose(); line = null; if (++misses > 20) return; } // no dock, or a different one by now
                    }
                    Thread.Sleep(250);
                }
            }
            finally { line?.Dispose(); on = false; lock (seen) if (misses > 20) seen.Clear(); else if (seen.Count > 0 && !on) { on = true; Task.Run(Tell); } }
        }
    }
}
