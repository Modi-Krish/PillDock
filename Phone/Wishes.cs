using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using PillDock.Overlays;

namespace PillDock.Phone
{
    // The settings of Windows and of PillDock as the phone shows them. The PC tells what there is, so a newer PillDock brings new ones along without a new app.
    sealed class Wishes
    {
        sealed class Wish { public string Id, Title, Hint, Kind, Ask; public double Min, Max; public string Unit = ""; public string[] Names; public Func<JsonNode> Get; public Action<JsonNode> Set; public Func<bool> There; }
        readonly List<(string page, string card, List<Wish> all)> cards = new List<(string, string, List<Wish>)>(); readonly Settings s; readonly SystemInfo info; readonly Latest bright = new Latest(v => Brightness.Write(v));

        // ---- kinds

        void Card(string page, string card) => cards.Add((page, card, new List<Wish>()));
        Wish Add(Wish w) { cards[^1].all.Add(w); return w; }
        Wish Switch(string id, string title, string hint, Func<bool> get, Action<bool> set) => Add(new Wish { Id = id, Title = title, Hint = hint, Kind = "switch", Get = () => get(), Set = v => set(v.GetValue<bool>()) });
        Wish Slide(string id, string title, string unit, double min, double max, Func<double> get, Action<double> set) => Add(new Wish { Id = id, Title = title, Kind = "slide", Unit = unit, Min = min, Max = max, Get = () => get(), Set = v => set(Math.Clamp(Value(v), min, max)) });
        Wish Choice(string id, string title, string hint, string[] names, Func<int> get, Action<int> set) => Add(new Wish { Id = id, Title = title, Hint = hint, Kind = "choice", Names = names, Get = () => get(), Set = v => { int i = (int)Value(v); if (i >= 0 && i < names.Length) set(i); } });
        // Something to press. With a question first, if it can't be taken back.
        Wish Press(string id, string title, string hint, Action run, string ask = null) => Add(new Wish { Id = id, Title = title, Hint = hint, Kind = "press", Ask = ask, Set = v => run() });
        static double Value(JsonNode v) { var x = v.AsValue(); return x.TryGetValue(out double d) ? d : x.TryGetValue(out long l) ? l : throw new FormatException("a number was expected"); }

        // Straight from the settings of PillDock, by name.
        void On(string title, string name, string hint = null) { var p = typeof(Settings).GetProperty(name); Switch("pill." + name, title, hint, () => (bool)p.GetValue(s), v => p.SetValue(s, v)); }
        void Size(string title, string name, double min, double max, string unit) { var p = typeof(Settings).GetProperty(name); Slide("pill." + name, title, unit, min, max, () => (double)p.GetValue(s), v => p.SetValue(s, v)); }
        void One<T>(string title, string name, string[] names, string hint = null) where T : struct, Enum { var p = typeof(Settings).GetProperty(name); var all = Enum.GetValues<T>(); Choice("pill." + name, title, hint, names, () => Array.IndexOf(all, (T)p.GetValue(s)), i => p.SetValue(s, all[i])); }

        public Wishes(Settings settings, SystemInfo info)
        {
            s = settings; this.info = info; const string PC = "PC", Pill = "PillDock"; string[] theme = { "Adaptive", "Light", "Dark" };
            Card(PC, "Display and sound"); Slide("brightness", "Brightness", "%", 0, 100, () => Brightness.Read() ?? 0, v => bright.Set((int)v)).There = () => Brightness.Read() != null; Slide("volume", "Volume", "%", 0, 100, () => info.Volume ?? 0, v => info.SetVolume((int)v)).There = () => info.Volume != null; Switch("muted", "Mute", null, () => info.Muted, info.SetMuted).There = () => info.Volume != null;
            Switch("dark", "Dark mode", "Windows and its apps", () => Shine.Dark, v => Shine.Dark = v); Switch("clear", "Transparency", null, () => Shine.Transparent, v => Shine.Transparent = v); Switch("moves", "Animations", null, () => Knobs.Animations, v => Knobs.Animations = v);
            Card(PC, "Connections and quiet"); Switch("wifi", "Wi-Fi", "Switching it off may cut this phone off", () => info.WifiOn, v => _ = info.SetWifi(v)).There = () => info.HasWifi; Switch("bluetooth", "Bluetooth", "Also for the mouse, the keyboard and headphones", () => info.BluetoothOn, v => _ = info.SetBluetooth(v)).There = () => info.HasBluetooth; Switch("quiet", "Do not disturb", null, () => Quiet.On, v => _ = v ? Quiet.Begin(null) : Quiet.Stop());
            Card(PC, "Power"); Choice("power", "Power mode", null, new[] { "Save energy", "Balanced", "Fast" }, () => Rest.Mode ?? 1, v => Rest.SetMode(v)).There = () => Rest.Mode != null; int[] after = { 60, 180, 300, 600, 900, 1800, 3600, 0 }; string[] afters = { "1 min", "3 min", "5 min", "10 min", "15 min", "30 min", "1 hour", "Never" };
            foreach (var (id, title, screen, plugged) in new[] { ("dim.ac", "Screen off, plugged in", true, true), ("dim.dc", "Screen off, on battery", true, false), ("sleep.ac", "Sleep, plugged in", false, true), ("sleep.dc", "Sleep, on battery", false, false) }) Choice(id, title, null, afters, () => Near(after, Rest.After(screen, plugged) ?? 0), v => Rest.SetAfter(screen, plugged, after[v])).There = () => Rest.After(screen, plugged) != null && (plugged || info.HasBattery);
            Card(PC, "Mouse, keyboard and clock"); Slide("pointer", "Pointer speed", "", 1, 20, () => Knobs.PointerSpeed, v => Knobs.PointerSpeed = (int)Math.Round(v)); Switch("precise", "Pointer precision", "Faster movements go further", () => Knobs.Precise, v => Knobs.Precise = v); Slide("lines", "Lines per scroll", "", 1, 20, () => Knobs.ScrollLines, v => Knobs.ScrollLines = (int)Math.Round(v)); Choice("main", "Main mouse button", null, new[] { "Left", "Right" }, () => Knobs.RightHandButton ? 1 : 0, v => Knobs.RightHandButton = v == 1);
            Slide("repeat", "Key repeat speed", "", 0, 31, () => Knobs.RepeatSpeed, v => Knobs.RepeatSpeed = (int)Math.Round(v)); Switch("hours", "24-hour clock", null, () => Hours.All24, v => Hours.Set(v));
            Card(PC, "Open on the PC"); foreach (var (id, title, uri) in new[] { ("display", "Display", "ms-settings:display"), ("sound", "Sound", "ms-settings:sound"), ("network", "Network", "ms-settings:network-status"), ("apps", "Installed apps", "ms-settings:appsfeatures"), ("looks", "Personalisation", "ms-settings:personalization"), ("privacy", "Privacy", "ms-settings:privacy"), ("update", "Windows Update", "ms-settings:windowsupdate"), ("all", "All settings", "ms-settings:") }) Press("open." + id, title, null, () => { Native.MayComeForward(); if (PcSettings.Takes(uri) is string page) App.WindowsSettings(page); else Parts.Open(uri); });
            Press("open.care", "PC care", null, () => { Native.MayComeForward(); App.Care(); }); Press("open.tasks", "Task Manager", "The phone can show it, but not control it", AppTracker.TaskManager);

            Card(Pill, "Dock"); On("PillDock's own dock", nameof(Settings.DockEnabled), "Off brings the Windows taskbar back"); On("Hide automatically", nameof(Settings.DockAutoHide)); One<DockShape>("Shape", nameof(Settings.Shape), new[] { "Pill", "Soft", "Medium", "Steep", "Row" }); On("Magnify", nameof(Settings.Magnify), "Icons swell under the pointer"); On("Live pictures of windows", nameof(Settings.Previews)); On("Search button", nameof(Settings.ShowSearch));
            Size("Height", nameof(Settings.DockHeight), 44, 104, "px"); Size("Icon size", nameof(Settings.IconSize), 20, 72, "px"); Size("Space below", nameof(Settings.DockMargin), 0, 60, "px");
            Card(Pill, "Status pill"); On("Show it", nameof(Settings.StatusEnabled)); On("Hide automatically", nameof(Settings.StatusAutoHide)); One<PillPlace>("Position", nameof(Settings.StatusPlace), new[] { "Centre", "Right" }); Size("Height", nameof(Settings.StatusHeight), 28, 60, "px"); On("What is playing", nameof(Settings.ShowMedia)); On("Camera and microphone", nameof(Settings.ShowSenses), "A sign while a program uses them"); On("What just changed", nameof(Settings.ShowMoments), "Volume, charger, downloads");
            Card(Pill, "Notifications"); On("In glass", nameof(Settings.NoticePopups)); One<NoticeSound>("Sound", nameof(Settings.NoticeSound), new[] { "Off", "Chime", "Glass", "Drop" });
            Card(Pill, "Glass"); One<GlassTheme>("Theme", nameof(Settings.Theme), theme); One<GlassTheme>("Settings windows", nameof(Settings.OwnTheme), theme); Size("Transparency", nameof(Settings.Transparency), 0, 100, "%"); Size("Extra blur", nameof(Settings.Blur), 0, 100, "%"); Size("Shadow", nameof(Settings.Shadow), 0, 100, "%"); On("Border", nameof(Settings.Border));
            Card(Pill, "Keys"); On("Start with the Windows key", nameof(Settings.WindowsKey)); On("Alt+Tab in glass", nameof(Settings.SwitchWindows)); On("Emoji with Win and .", nameof(Settings.EmojiKey)); On("Copied things with Win+V", nameof(Settings.ClipKey)); On("Remember what I copy", nameof(Settings.ClipHistory), "In memory only"); On("Windows settings in glass", nameof(Settings.GlassSettings));
            Card(Pill, "Behaviour"); Size("Animation speed", nameof(Settings.AnimationSpeed), 40, 250, "%"); Size("Wait before showing", nameof(Settings.RevealDelay), 0, 1000, "ms"); Size("Wait before hiding", nameof(Settings.HideDelay), 100, 5000, "ms"); On("On every display", nameof(Settings.AllDisplays)); Switch("start", "Start with Windows", null, () => Startup.Enabled, v => Startup.Enabled = v); On("Update automatically", nameof(Settings.AutoUpdate)); On("Folders in PillDock Files", nameof(Settings.FilesFromDock), "From the dock");
            Press("pill.open", "Open PillDock settings on the PC", null, () => { Native.MayComeForward(); App.Current0?.ShowSettings(); }); Press("pill.reset", "Reset to defaults", null, s.Reset, "Put all of PillDock's settings back to how they were at first? That also switches this phone off on the PC.");
        }
        static int Near(int[] all, int seconds) => seconds == 0 ? all.Length - 1 : Enumerable.Range(0, all.Length - 1).OrderBy(i => Math.Abs(all[i] - seconds)).First();

        // ---- for the phone

        public JsonArray Tell()
        {
            var pages = new JsonArray();
            foreach (var g in cards.GroupBy(c => c.page))
            {
                var list = new JsonArray(); pages.Add(new JsonObject { ["name"] = g.Key, ["cards"] = list });
                foreach (var (_, card, all) in g)
                {
                    var rows = new JsonArray();
                    foreach (var w in all)
                        try
                        {
                            if (w.There?.Invoke() == false) continue; var o = new JsonObject { ["id"] = w.Id, ["title"] = w.Title, ["kind"] = w.Kind }; if (w.Hint != null) o["hint"] = w.Hint; if (w.Ask != null) o["ask"] = w.Ask; if (w.Get != null) o["value"] = w.Get();
                            if (w.Kind == "slide") { o["min"] = w.Min; o["max"] = w.Max; o["unit"] = w.Unit; } if (w.Names != null) o["names"] = new JsonArray(w.Names.Select(n => (JsonNode)n).ToArray()); rows.Add(o);
                        }
                        catch (Exception ex) { Log.Error("wish " + w.Id, ex); } // one that can't be read doesn't take the others along
                    if (rows.Count > 0) list.Add(new JsonObject { ["name"] = card, ["rows"] = rows });
                }
            }
            return pages;
        }
        internal IEnumerable<string> Ids => cards.SelectMany(c => c.all).Select(w => w.Id);
        public bool Do(string id, JsonNode value)
        {
            var w = cards.SelectMany(c => c.all).FirstOrDefault(x => x.Id == id); if (w == null || w.There?.Invoke() == false || value == null && w.Kind != "press") return false;
            try { w.Set(value); return true; } catch (Exception ex) when (ex is FormatException || ex is InvalidOperationException && value != null) { return false; } // not what this one takes
            catch (Exception ex) { Log.Error("wish " + id, ex); return false; }
        }
    }
}
