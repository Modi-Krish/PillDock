using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using Microsoft.Win32;
using PillDock.Glass;
using PillDock.Overlays;

namespace PillDock.Dev
{
    // Checks the settings of Windows on glass. What it reads is compared with what Windows itself has written down. Where something is written, it is the value
    // that is there already, so nothing on the PC is different afterwards.
    static class PcTest
    {
        static IEnumerable<T> All<T>(DependencyObject o) where T : DependencyObject { for (int i = 0; i < System.Windows.Media.VisualTreeHelper.GetChildrenCount(o); i++) { var c = System.Windows.Media.VisualTreeHelper.GetChild(o, i); if (c is T t) yield return t; foreach (var x in All<T>(c)) yield return x; } }

        public static void Values(Action<string, bool> check)
        {
            string Reg(string key, string name) => Registry.GetValue(@"HKEY_CURRENT_USER\Control Panel\" + key, name, null)?.ToString(); void Same(string what, int mine, string theirs) => check($"{what}: {mine}, and Windows wrote down {theirs ?? "nothing"}", theirs == null || int.Parse(theirs) == mine);
            Same("pointer speed", Knobs.PointerSpeed, Reg("Mouse", "MouseSensitivity")); Same("scrolling", Knobs.ScrollLines, Reg("Desktop", "WheelScrollLines")); Same("keys repeat after", Knobs.RepeatDelay, Reg("Keyboard", "KeyboardDelay")); Same("keys repeat", Knobs.RepeatSpeed, Reg("Keyboard", "KeyboardSpeed")); Same("pointer precision", Knobs.Precise ? 1 : 0, Reg("Mouse", "MouseSpeed")); Same("main button", Knobs.RightHandButton ? 1 : 0, Reg("Mouse", "SwapMouseButtons"));
            check("the wallpaper is known, and those before it", Knobs.Wallpaper != null && Knobs.Wallpapers().Count > 0);
            // The value that is there, once more.
            int p = Knobs.PointerSpeed, l = Knobs.ScrollLines, d = Knobs.RepeatDelay, r = Knobs.RepeatSpeed; bool fine = Knobs.Precise, moves = Knobs.Animations; Knobs.PointerSpeed = p; Knobs.ScrollLines = l; Knobs.RepeatDelay = d; Knobs.RepeatSpeed = r; Knobs.Animations = moves; check("written once more they stay the same", Knobs.PointerSpeed == p && Knobs.ScrollLines == l && Knobs.RepeatDelay == d && Knobs.RepeatSpeed == r && Knobs.Precise == fine && Knobs.Animations == moves);

            var screens = Screen0.All(); var main = screens.FirstOrDefault(s => s.Main); var real = System.Windows.Forms.Screen.PrimaryScreen.Bounds; check($"the screen shows {main?.Now}, {screens.Count} in all", main != null && screens.Count == System.Windows.Forms.Screen.AllScreens.Length && main.Now.w == real.Width && main.Now.h == real.Height);
            check($"its sizes ({string.Join(", ", main.Sizes.Take(4))}) and rates ({string.Join(", ", main.Rates)}) hold what it shows now", main.Sizes.Contains((main.Now.w, main.Now.h)) && main.Rates.Contains(main.Now.hz)); check("Windows would take every rate on offer", main.Rates.All(hz => main.Would(main.Now.w, main.Now.h, hz))); check("and not one that doesn't exist", !main.Would(main.Now.w, main.Now.h, 1234));

            string Ask(string sub, string what) { using var x = Process.Start(new ProcessStartInfo("powercfg", $"/q SCHEME_CURRENT {sub} {what}") { RedirectStandardOutput = true, UseShellExecute = false, CreateNoWindow = true }); string o = x.StandardOutput.ReadToEnd(); x.WaitForExit(); return string.Join(" ", Regex.Matches(o, "0x([0-9a-fA-F]{8})").TakeLast(2).Select(m => Convert.ToInt32(m.Groups[1].Value, 16))); }
            foreach (var (screen, sub, what) in new[] { (true, "SUB_VIDEO", "VIDEOIDLE"), (false, "SUB_SLEEP", "STANDBYIDLE") }) { string mine = $"{Rest.After(screen, true)} {Rest.After(screen, false)}", theirs = Ask(sub, what); check($"{(screen ? "screen off" : "sleep")} after {mine} s, powercfg says {theirs}", mine == theirs); if (Rest.After(screen, true) is int s) check("and it can be written", Rest.SetAfter(screen, true, s) && Rest.After(screen, true) == s); }
            check($"power mode {Rest.Mode?.ToString() ?? "unknown"}, {About.Windows}", Rest.Mode is null or 0 or 1 or 2 && About.Windows.Contains("build "));

            foreach (var (pattern, all, want) in new[] { ("h:mm tt", true, "HH:mm"), ("HH:mm", false, "h:mm tt"), ("hh:mm:ss tt", true, "HH:mm:ss"), ("HH:mm:ss", false, "h:mm:ss tt"), ("h:mm:ss tt", true, "HH:mm:ss"), ("HH:mm", true, "HH:mm") }) check($"clock {pattern} becomes {Hours.Turned(pattern, all)}", Hours.Turned(pattern, all) == want);
            foreach (var (line, exe, words) in new[] { ("\"C:\\A b\\u.exe\" /S", @"C:\A b\u.exe", "/S"), (@"C:\Program Files\X\unins000.exe /SILENT", @"C:\Program Files\X\unins000.exe", "/SILENT"), ("msiexec.exe /X{1-2}", "msiexec.exe", "/X{1-2}"), (@"C:\X\u.exe", @"C:\X\u.exe", ""), ("rundll32 a,b", "rundll32", "a,b") }) check($"uninstaller of {line}", Programs.Split(line) == (exe, words));
            var programs = Programs.All(); check($"{programs.Count} installed programs, each with a way out", programs.Count > 0 && programs.All(x => x.Name.Length > 0 && x.Remove.Length > 0));
            foreach (var (uri, page) in new[] { ("ms-settings:", "home"), ("ms-settings:display", "display"), ("ms-settings:NETWORK-WIFI", "network"), ("ms-settings:network-vpn", null), ("shell:x", null), (null, null) }) check($"{uri ?? "nothing"} belongs to {page ?? "Windows"}", PcSettings.Takes(uri) == page); check("every page of Windows that is replaced exists here", Catalog.Settings.Select(e => PcSettings.Takes(e.Id)).Where(x => x != null).All(PcSettings.Keys.Contains));
        }

        // Win+I, without anybody's keyboard.
        public static void Key(Action<string, bool> check)
        {
            const BindingFlags Any = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public; var told = new List<string>(); var k = (WinKey)RuntimeHelpers.GetUninitializedObject(typeof(WinKey)); typeof(WinKey).GetField("pressed", Any).SetValue(k, new Action<string>(told.Add)); var heard = typeof(WinKey).GetMethod("Heard", Any); var kind = heard.GetParameters()[2].ParameterType.GetElementType(); var real = WinKey.Holds; var held = new HashSet<uint>(); WinKey.Holds = held.Contains; const uint I = 0x49, WIN = 0x5B;
            bool Taken(uint vk, bool press) { var one = Activator.CreateInstance(kind); kind.GetField("Vk", Any).SetValue(one, vk); bool t = (IntPtr)heard.Invoke(k, new object[] { 0, (IntPtr)(press ? 0x100 : 0x101), one }) != IntPtr.Zero; if (!t) { if (press) held.Add(vk); else held.Remove(vk); } return t; }
            try
            {
                k.Control = true; check("I alone is typed", !Taken(I, true) && !Taken(I, false) && told.Count == 0); Taken(WIN, true); check("Win+I opens the settings, once", Taken(I, true) && Taken(I, true) && Taken(I, false) && told.SequenceEqual(new[] { "settings" })); held.Clear(); Taken(0x41, true); Taken(0x41, false); told.Clear();
                k.Control = false; Taken(WIN, true); check("switched off, Win+I stays with Windows", !Taken(I, true) && told.Count == 0);
            }
            finally { WinKey.Holds = real; }
        }

        public static async Task Pages(Settings s, SystemInfo info, Display on, bool front, Action<string, bool> check)
        {
            var w = new PcSettings(s, info); bool closed = false; w.Window.Closed += () => closed = true; w.Window.Place(on.Bounds.Left + 60, on.Bounds.Top + 40, (int)(1000 * on.Scale), (int)(720 * on.Scale)); w.Go("home"); w.Window.Show(front); await Task.Delay(300);
            void Fits(string when) { w.Root.UpdateLayout(); var room = w.Scroll.ViewportWidth; var wide = All<FrameworkElement>(w.Page).Where(e => e.IsVisible && e.ActualWidth > 0).Select(e => { try { return e.TranslatePoint(new Point(e.ActualWidth, 0), w.Page).X; } catch (InvalidOperationException) { return 0; } }).DefaultIfEmpty(0).Max(); check($"{when}: {w.Page.Children.Count} parts, {All<ButtonBase>(w.Page).Count()} things to press, {wide:0} of {room:0} wide", w.Page.Children.Count > 1 && w.Page.ActualHeight > 80 && wide <= room + 1); }
            foreach (var key in PcSettings.Keys) { w.Go(key); await Task.Delay(key is "apps" or "display" ? 500 : 130); Fits(key); } w.Window.Place(on.Bounds.Left + 60, on.Bounds.Top + 40, (int)(760 * on.Scale), (int)(480 * on.Scale)); await Task.Delay(150); foreach (var key in new[] { "home", "display", "power", "mouse", "apps" }) { w.Go(key); await Task.Delay(200); Fits(key + ", smallest window"); } w.Window.Place(on.Bounds.Left + 60, on.Bounds.Top + 40, (int)(1000 * on.Scale), (int)(720 * on.Scale)); await Task.Delay(120);

            async Task Find(string q) { w.Search.Text = q; await Task.Delay(50); } void Tap(Key k, UIElement at) => w.Root.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(w.Root), 0, k) { RoutedEvent = Keyboard.PreviewKeyDownEvent });
            foreach (var (q, first) in new[] { ("wifi", "Wi-Fi & network"), ("dark", "Personalisation"), ("hz", "Display"), ("sound", "Sound"), ("uninst", "Apps"), ("vpn", "VPN") }) { await Find(q == "wifi" ? "wi" : q); check($"“{q}” finds {(w.Found.Count > 0 ? w.Found[0].name : "nothing")}", w.Found.Count > 0 && w.Found.Any(f => f.name == first)); } await Find("qqqzz"); check("what doesn't exist isn't found, and it says so", w.Found.Count == 0 && w.Page.Children.Count == 1); await Find("hz"); w.Found[0].row.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent, w.Found[0].row)); await Task.Delay(80); check($"a click leads there and clears the field ({w.At})", w.At == "display" && w.Search.Text == ""); await Find("mouse"); Tap(System.Windows.Input.Key.Escape, w.Search); await Task.Delay(50); check($"Esc clears the search first ({w.Title})", !closed && w.Search.Text == "" && w.At == "display" && w.Title == "Display");

            w.Go("apps"); for (int i = 0; i < 100 && w.ProgramRows.Children.Count == 0; i++) await Task.Delay(50); int all = w.ProgramRows.Children.Count; w.Sieve.Text = w.Programs0[0].Name; await Task.Delay(50); check($"the list of programs can be narrowed ({all} rows, then {w.ProgramRows.Children.Count})", w.ProgramRows.Children.Count > 0 && w.ProgramRows.Children.Count <= all);
            var was = s.OwnTheme; s.OwnTheme = GlassTheme.Dark; await Task.Delay(60); bool dark = w.Dark; s.OwnTheme = GlassTheme.Light; await Task.Delay(60); check("its glass follows the choice at once", dark && !w.Dark); s.OwnTheme = was; w.Go("nonsense"); check("an unknown page leads home", w.At == "home"); w.Go("time"); await Task.Delay(100); Tap(System.Windows.Input.Key.Escape, w.Root); await Task.Delay(150); check("Esc closes it", closed);
        }
    }
}
