using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using PillDock.Files;
using PillDock.Glass;
using Bitmap = System.Drawing.Bitmap;

namespace PillDock.Dev
{
    // Checks PillDock Files on the real screen; PILLDOCK_FILES says what to do, and without it the window simply opens. Whatever is changed or deleted
    // lies in a folder the test has made itself.
    static partial class FilesTest
    {
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int hgt, uint flags);
        [DllImport("dwmapi.dll")] static extern int DwmFlush();
        static readonly List<string> lines = new List<string>(); static bool bad; static string mode;
        static string Out(string name) => Path.Combine(AppContext.BaseDirectory, name);
        static void Check(bool ok, string what) { lines.Add((ok ? "ok    " : "FAIL  ") + what); bad |= !ok; File.WriteAllLines(Out($"files-{mode}.part"), lines); }

        public static async void RunIfAsked(FilesWindow w)
        {
            mode = Environment.GetEnvironmentVariable("PILLDOCK_FILES"); if (string.IsNullOrEmpty(mode)) { w.Show(); return; }
            Application.Current.DispatcherUnhandledException += (s, e) => { Check(false, "crash: " + e.Exception); e.Handled = true; }; Peek.Quiet = true;
            var start = Process.GetCurrentProcess().StartTime; var first = Wait(w); w.Show(false); OnTop(w.Window);
            try
            {
                await first; double cold = (DateTime.Now - start).TotalMilliseconds; await Task.Delay(700);
                switch (mode)
                {
                    case "start": await Task.Delay(900); Save(w, "shot-start"); lines.Add("ms after the start: " + string.Join(", ", FilesApp.Marks)); break;
                    case "shot": await Shot(w); break; case "sync": await Sync(w); break; case "speed": await Speed(w, cold); break; case "keys": await Ways(w); break; case "paste": await Paste(w); PlainV(Check); break; case "list": await Never(w); break; case "tabs": await TabsByHand(w); break; case "film1": case "film2": case "film3": await FilmLeft(w); break; case "dice1": case "dice2": case "dice3": await Dice(w, mode[4] - '0'); break; case "crash": FastCopy.Brake = 8; _ = w.TakeNow(new[] { Path.Combine(w.Folder, "new", "x.bin") }, Path.Combine(w.Folder, "old"), false); await Until(() => w.Window != null, 400); w.Answer(1); await Until(() => Jobs.All.Count > 0 && Jobs.All[0].Part > .3); Process.GetCurrentProcess().Kill(); break; case "work": await Work(w); break; case "peek": await Looks(w); break; case "snap": await Snap(w); break; case "big": await Speed(w, cold); await Views(w); break; case "slow": FastCopy.Brake = 25; await w.TakeNow(new[] { Path.Combine(w.Folder, "new", "film.bin") }, Path.Combine(w.Folder, "old"), false); await Task.Delay(2500); break; case "defon": Default.Set(true); Check(Default.On, "on"); break; case "defoff": Default.Set(false); Check(!Default.On, "off"); break; case "mouse": await Hand(w); break; case "picture": await ForReadme(w); break; case "around": await Around(w); break; case "views": await Views(w); break; case "show": await Look(w); break;
                }
            }
            catch (Exception ex) { Check(false, ex.ToString()); }
            lines.Add(bad ? "SOMETHING FAILED" : "ALL PASSED"); File.WriteAllLines(Out($"files-{mode}.txt"), lines); foreach (var x in FilesWindow.All.ToList()) x.Window.Close();
        }

        static void OnTop(GlassWindow w) => SetWindowPos(w.Handle, (IntPtr)(-1), 0, 0, 0, 0, 0x13); // over everything else, without taking the keyboard
        static Task Wait(FilesWindow w) { var t = new TaskCompletionSource(); void Done() { w.Arrived -= Done; t.TrySetResult(); } w.Arrived += Done; return Task.WhenAny(t.Task, Task.Delay(8000)); }
        static async Task Until(Func<bool> so, int ms = 6000) { var c = Stopwatch.StartNew(); while (!so() && c.ElapsedMilliseconds < ms) await Task.Delay(30); await Dispatcher.Yield(DispatcherPriority.ContextIdle); }
        static Bitmap Grab(RECT r) { var b = new Bitmap(r.Width, r.Height); using var g = System.Drawing.Graphics.FromImage(b); g.CopyFromScreen(r.Left, r.Top, 0, 0, b.Size); return b; }
        static void Save(FilesWindow w, string name, int room = 30) => Save(w.Window, name, room);
        static void Save(GlassWindow w, string name, int room = 30) { using var b = Grab(w.Area.Grow(room, room, room, room)); b.Save(Out(name + ".png")); }
        static void Press(UIElement on, Key k) { var s = PresentationSource.FromVisual(on); on.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, s, 0, k) { RoutedEvent = Keyboard.PreviewKeyDownEvent }); }
        static void Press(FilesWindow w, Key k) => Press(((Grid)w.Window.Source.RootVisual).Children[0], k);
        static FileItem Item(FilesWindow w, string name) => w.List.Items.Cast<FileItem>().FirstOrDefault(x => x.Name == name);

        static async Task Shot(FilesWindow w)
        {
            Save(w, "shot-normal"); w.List.SelectedItem = Item(w, "Cover art.png"); await Task.Delay(400); w.View.Shapes(Files.Shape.Pictures); await Task.Delay(900); Save(w, "shot-tiles"); w.View.Shapes(Files.Shape.List); var at = w.Folder;
            w.NewTab(Path.GetDirectoryName(at), true); await Task.Delay(500); w.NewTab(at, true); await Task.Delay(600); w.Split(); await Task.Delay(700); w.View.Go(Path.Combine(at, "Website")); await Task.Delay(500); Save(w, "shot-tabs"); w.Split(); w.Window.ToggleFull(); await Task.Delay(900); Save(w, "shot-full", 0); w.Window.ToggleFull(); await Task.Delay(600);
            _ = w.Ask("3 files are already there", "What should happen with them in “Projects”?", null, "Keep both", "Replace", "Skip"); await Task.Delay(500); Save(w, "shot-card"); w.Answer(-1); w.View.Shapes(Files.Shape.Space); await Task.Delay(900); Save(w, "shot-space");
        }
    }
}
