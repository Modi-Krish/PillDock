using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.Tasks;

namespace PillDock
{
    [JsonConverter(typeof(JsonStringEnumConverter))]
    public enum GlassTheme { Adaptive, Light, Dark }

    [JsonConverter(typeof(JsonStringEnumConverter))]
    public enum PillPlace { Centre, Right }

    [JsonConverter(typeof(JsonStringEnumConverter))]
    public enum PlayerWait { Never, TwoMinutes, FiveMinutes }

    public enum DockShape { Pill, Soft, Medium, Steep, Row }

    [JsonConverter(typeof(JsonStringEnumConverter))]
    public enum NoticeSound { Off, Chime, Glass, Drop }

    public enum TaskbarKind { Dock, Glass, Windows }

    public class Pin { public string Name { get; set; } public string Path { get; set; } public string Aumid { get; set; } }

    // User options, saved next to the exe. The settings window binds straight to this. Sizes are in DIPs.
    public class Settings : INotifyPropertyChanged
    {
        static readonly string FilePath = Store.File("settings.json");
        readonly Dictionary<string, object> values = new Dictionary<string, object>();

        // Dock
        public bool DockEnabled { get => Get(true); set => Set(value); }
        public bool DockAutoHide { get => Get(true); set => Set(value); }
        public double DockHeight { get => Get(60.0); set => Set(Math.Clamp(value, 44, 104)); }
        public double DockWidth { get => Get(0.0); set => Set(Math.Clamp(value, 0, 1800)); } // 0 fits the icons
        public double IconSize { get => Get(36.0); set => Set(Math.Clamp(value, 20, 72)); }
        public double DockMargin { get => Get(10.0); set => Set(Math.Clamp(value, 0, 60)); }
        public bool DockHill { get => Get(false); set { Set(value); Tell(nameof(Shape)); } }                              // a hill that rises from the bottom edge instead of a pill
        public double DockSlope { get => Get(145.0); set { Set(Math.Clamp(value, 40, 320)); Tell(nameof(Shape)); } }      // how wide its sides are, in percent of its height
        [JsonIgnore] public DockShape Shape { get => DockRow ? DockShape.Row : Named(DockHill, DockSlope); set { if (value == Shape) return; if (value == DockShape.Row) { DockRow = true; return; } if (value != DockShape.Pill) DockSlope = Wide(value); DockHill = value != DockShape.Pill; DockRow = false; } }
        static DockShape Named(bool hill, double slope) => !hill ? DockShape.Pill : slope < 105 ? DockShape.Steep : slope < 190 ? DockShape.Medium : DockShape.Soft;
        static double Wide(DockShape s) => s == DockShape.Soft ? 240 : s == DockShape.Medium ? 145 : 73;
        // A row of pills: the apps in one of them, and beside it others with the time, how full the PC is and what goes on. It has a size of its own.
        public bool DockRow { get => Get(false); set { Set(value); Tell(nameof(Shape)); } }
        public double RowHeight { get => Get(46.0); set => Set(Math.Clamp(value, 36, 72)); }
        public double RowIcon { get => Get(28.0); set => Set(Math.Clamp(value, 18, 52)); }
        public bool RowDrive { get => Get(true); set => Set(value); }
        public bool RowMemory { get => Get(true); set => Set(value); }
        public bool RowProcessor { get => Get(true); set => Set(value); }
        public bool RowStatus { get => Get(true); set => Set(value); }  // Wi-Fi, volume, battery, date and time
        public bool RowSong { get => Get(true); set => Set(value); }
        public bool RowCode { get => Get(true); set => Set(value); }    // the code out of a message that has just come
        public bool RowTimer { get => Get(true); set => Set(value); }
        public bool StatusToo { get => Get(false); set => Set(value); } // the status pill at the top as well, although the row says the same
        [JsonIgnore] public double DockTall => DockRow ? RowHeight : DockHeight;
        [JsonIgnore] public double DockIcon => DockRow ? RowIcon : IconSize;
        [JsonIgnore] public bool RowTells => DockEnabled && DockRow && RowStatus;
        [JsonIgnore] public bool TopPill => StatusEnabled && (StatusToo || !RowTells);
        public bool DockRoom { get => Get(true); set => Set(value); }   // a dock that stays keeps the windows above it
        public bool DockBlend { get => Get(true); set => Set(value); }  // and the strip beside it carries on their colour
        public bool Magnify { get => Get(false); set => Set(value); }
        public bool Previews { get => Get(true); set => Set(value); }
        public bool WindowsKey { get => Get(true); set => Set(value); }
        public bool ShowPhone { get => Get(true); set => Set(value); }
        public bool PhoneRemote { get => Get(false); set => Set(value); }   // the Android app may move the mouse, type, lock and share files; only once somebody has said yes
        public bool PhoneScreen { get => Get(true); set => Set(value); }    // a paired phone may show this screen, and its own here
        public bool PhoneBluetooth { get => Get(true); set => Set(value); } // and that by Bluetooth as well
        public bool ShowSearch { get => Get(true); set => Set(value); }
        public bool FilesFromDock { get => Get(true); set => Set(value); } // the folder icon opens PillDock Files

        // Keys and events
        public bool SwitchWindows { get => Get(true); set => Set(value); }  // Alt+Tab
        public bool EmojiKey { get => Get(true); set => Set(value); }       // Win+.
        public bool ClipKey { get => Get(true); set => Set(value); }        // Win+V
        public bool GlassSettings { get => Get(true); set => Set(value); }  // Win+I and the gears open the settings of Windows on our glass
        public bool ClipHistory { get => Get(false); set => Set(value); }   // only once somebody has said yes
        public bool ShowSenses { get => Get(true); set => Set(value); }     // a sign in the pill while a program uses the camera or the microphone
        public bool ShowMoments { get => Get(true); set => Set(value); }    // volume, charger, USB drives, downloads

        // Status pill
        public bool StatusEnabled { get => Get(true); set => Set(value); }
        public bool StatusAutoHide { get => Get(true); set => Set(value); }
        public bool StatusHill { get => Get(false); set { Set(value); Tell(nameof(StatusShape)); } }                      // hangs from the top edge like a hill upside down
        public double StatusSlope { get => Get(145.0); set { Set(Math.Clamp(value, 40, 320)); Tell(nameof(StatusShape)); } }
        [JsonIgnore] public DockShape StatusShape { get => Named(StatusHill, StatusSlope); set { if (value == StatusShape || value == DockShape.Row) return; if (value != DockShape.Pill) StatusSlope = Wide(value); StatusHill = value != DockShape.Pill; } }
        public bool StatusRoom { get => Get(true); set => Set(value); }   // the same two as for the dock
        public bool StatusBlend { get => Get(true); set => Set(value); }
        public PillPlace StatusPlace { get => Get(PillPlace.Centre); set => Set(value); }
        public bool ShowMedia { get => Get(true); set => Set(value); }
        public NoticeSound NoticeSound { get => Get(NoticeSound.Chime); set => Set(value); }  // for those that Windows shows without a sound
        public bool NoticePopups { get => Get(true); set => Set(value); }  // new notifications in our glass instead of Windows' own popups
        public PlayerWait PlayerAfter { get => Get(PlayerWait.Never); set => Set(value); }
        public double StatusHeight { get => Get(38.0); set => Set(Math.Clamp(value, 28, 60)); }
        public double StatusTop { get => Get(10.0); set => Set(Math.Clamp(value, 0, 80)); }
        public double StatusRight { get => Get(12.0); set => Set(Math.Clamp(value, 0, 400)); }

        // Glass
        public GlassTheme Theme { get => Get(GlassTheme.Adaptive); set => Set(value); }
        public double Transparency { get => Get(85.0); set => Set(Math.Clamp(value, 0, 100)); }
        public double Blur { get => Get(30.0); set => Set(Math.Clamp(value, 0, 100)); }
        public double Shadow { get => Get(60.0); set => Set(Math.Clamp(value, 0, 100)); }
        public bool Border { get => Get(true); set => Set(value); }
        public GlassTheme OwnTheme { get => Get(GlassTheme.Adaptive); set => Set(value); } // both settings windows: adaptive goes with what is behind them

        // Behaviour
        public double HideDelay { get => Get(700.0); set => Set(Math.Clamp(value, 100, 5000)); }
        public double RevealDelay { get => Get(80.0); set => Set(Math.Clamp(value, 0, 1000)); }
        public double AnimationSpeed { get => Get(100.0); set => Set(Math.Clamp(value, 40, 250)); }
        public bool AllDisplays { get => Get(false); set => Set(value); }

        // The real Windows taskbar, used when the glass dock is off
        [JsonIgnore] public TaskbarKind Taskbar { get => DockEnabled ? TaskbarKind.Dock : TrimTaskbar && Pc.GlassTaskbar ? TaskbarKind.Glass : TaskbarKind.Windows; set { TrimTaskbar = value == TaskbarKind.Glass; DockEnabled = value == TaskbarKind.Dock; } }
        public bool TrimTaskbar { get => Get(false); set => Set(value); }
        public bool TaskbarTray { get => Get(false); set => Set(value); }    // our status pill shows the same, so only the apps stay
        public bool TaskbarWidgets { get => Get(false); set => Set(value); }
        public double Roundness { get => Get(100.0); set => Set(Math.Clamp(value, 0, 100)); }

        // Not touched by "Reset to defaults"
        public bool AutoUpdate { get => Get(true); set => Set(value); }
        public bool FilesSeen { get => Get(false); set => Set(value); } // its icon has been put into the dock once
        public int Tuned { get => Get(0); set => Set(value); } // which changes to the values one starts with have reached settings that were saved before
        public int TermsAccepted { get => Get(0); set => Set(value); }
        public DateTime? QuietUntil { get => Get<DateTime?>(null); set => Set(value); } // when do not disturb ends by itself

        public List<Pin> Pins { get => Get<List<Pin>>(null); set => Set(value); }
        public List<string> StartPins { get => Get<List<string>>(null); set => Set(value); } // app ids; null until brought over from Windows

        public event PropertyChangedEventHandler PropertyChanged;

        T Get<T>(T fallback, [CallerMemberName] string name = null) => values.TryGetValue(name, out var v) ? (T)v : fallback;
        void Set<T>(T value, [CallerMemberName] string name = null)
        {
            if (values.TryGetValue(name, out var old) && Equals(old, value)) return;
            values[name] = value; PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
        }
        void Tell(string name) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
        public void PinsEdited() => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Pins)));
        public void StartPinsEdited() => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(StartPins)));

        // Back to factory look and behaviour; pinned apps stay.
        public void Reset()
        {
            foreach (var name in values.Keys.Where(k => k != nameof(Pins) && k != nameof(StartPins) && k != nameof(AutoUpdate) && k != nameof(FilesSeen) && k != nameof(Tuned) && k != nameof(TermsAccepted) && k != nameof(QuietUntil)).ToList())
            {
                values.Remove(name); PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
            }
        }

        // PillDock Files opens from the folder icon. Whoever has none gets it once, at the front; taken off again it stays off.
        public void Introduce() { if (Tuned < 1) { if (RevealDelay == 150) RevealDelay = 80; Tuned = 1; } if (Tuned < 2) { OwnTheme = GlassTheme.Adaptive; Tuned = 2; } if (FilesSeen) return; FilesSeen = true; if (Pins.Any(p => string.Equals(Path.GetFileName(p.Path), "explorer.exe", StringComparison.OrdinalIgnoreCase))) return; Pins.Insert(0, new Pin { Name = "Files", Path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe") }); PinsEdited(); }

        public static bool Exists => File.Exists(FilePath);
        public static Settings Load()
        {
            Settings s = null;
            try { if (Exists) s = JsonSerializer.Deserialize<Settings>(File.ReadAllText(FilePath)); }
            catch (Exception ex) when (ex is IOException || ex is JsonException || ex is UnauthorizedAccessException)
            {
                Log.Error("settings", ex);
                try { File.Copy(FilePath, FilePath + ".bad", true); } catch (IOException) { } // keep the unreadable file
            }
            s ??= new Settings(); s.Pins ??= DefaultPins();
            foreach (var o in (Environment.GetEnvironmentVariable("PILLDOCK_TEST_SET") ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries))
            {
                var p = typeof(Settings).GetProperty(o.Split('=')[0]); p.SetValue(s, TypeDescriptor.GetConverter(p.PropertyType).ConvertFromInvariantString(o.Split('=')[1])); s.temporary = true;
            }
            return s;
        }
        bool temporary; static readonly JsonSerializerOptions style = new JsonSerializerOptions { WriteIndented = true }; static Task writing = Task.CompletedTask;
        // One after the other and off the UI thread, because the disk may be busy. Without "wait" the caller goes on at once.
        public void Save(bool wait = true)
        {
            if (temporary) return; string all = JsonSerializer.Serialize(this, style);
            writing = writing.ContinueWith(t =>
            {
                try
                {
                    // Written to the side first, so a crash can't leave half a file.
                    File.WriteAllText(FilePath + ".new", all); File.Move(FilePath + ".new", FilePath, true);
                }
                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { Log.Error("settings", ex); }
            }, TaskScheduler.Default);
            if (wait) writing.Wait(3000);
        }

        internal static List<Pin> DefaultPins()
        {
            string win = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
            return new List<Pin>
            {
                new Pin { Name = "File Explorer", Path = Path.Combine(win, "explorer.exe") },
                new Pin { Name = "Microsoft Edge", Path = @"C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe" },
                new Pin { Name = "Google Chrome", Path = @"C:\Program Files\Google\Chrome\Application\chrome.exe" },
                new Pin { Name = "Notepad", Path = Path.Combine(win, "notepad.exe"), Aumid = "Microsoft.WindowsNotepad_8wekyb3d8bbwe!App" },
                new Pin { Name = "Calculator", Path = Path.Combine(Environment.SystemDirectory, "calc.exe"), Aumid = "Microsoft.WindowsCalculator_8wekyb3d8bbwe!App" },
            }.Where(p => File.Exists(p.Path)).ToList();
        }
    }
}
