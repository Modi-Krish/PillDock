using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace PillDock
{
    sealed class PhoneItem { public string Title, Detail, Tip, Link; public byte[] Picture; }
    sealed class PhoneCard
    {
        public string Name, Battery, BatteryTip, Link, RecentTitle; public byte[] Screen, Frame; public DateTime Updated; public readonly List<(byte[] picture, string tip)> Marks = new List<(byte[], string)>(); public List<PhoneItem> Features = new List<PhoneItem>(), Recent = new List<PhoneItem>();
    }

    // The phone linked through Windows' own Phone Link app. That app keeps a small description of the phone ready for the Windows Start menu: name,
    // connection, battery, shortcuts and the latest items. The same file is read here, on this PC only, while Start is open.
    static class LinkedPhone
    {
        public static string Source = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Packages\Microsoft.YourPhone_8wekyb3d8bbwe\LocalState\StartMenu\StartMenuCompanion.json");

        // Null when no phone is linked.
        public static PhoneCard Read()
        {
            try
            {
                if (Source == null || !File.Exists(Source)) return null;
                string text; using (var f = new FileStream(Source, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)) { if (f.Length > 4 << 20) return null; using var r = new StreamReader(f); text = r.ReadToEnd(); }
                using var j = JsonDocument.Parse(text); var card = new PhoneCard { Updated = File.GetLastWriteTime(Source) }; Walk(j.RootElement, card, null); return card.Name != null && card.Features.Count + card.Recent.Count > 0 ? card : null;
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is JsonException || ex is InvalidOperationException) { return null; } // being rewritten just now, or a form this doesn't know
        }

        static string Get(JsonElement e, string name) => e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
        static string Kind(JsonElement e) => Get(e, "type") ?? "";
        static IEnumerable<JsonElement> Inside(JsonElement e)
        {
            foreach (var name in new[] { "body", "columns", "items", "images" }) if (e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var a) && a.ValueKind == JsonValueKind.Array) foreach (var x in a.EnumerateArray()) yield return x;
        }
        static IEnumerable<JsonElement> All(JsonElement e) { foreach (var x in Inside(e)) { yield return x; foreach (var y in All(x)) yield return y; } }
        // Only links into Phone Link itself are followed.
        static string LinkOf(JsonElement e) => e.ValueKind == JsonValueKind.Object && e.TryGetProperty("selectAction", out var a) && Get(a, "url") is string u && u.StartsWith("ms-phone:", StringComparison.OrdinalIgnoreCase) ? u : null;
        static byte[] Picture(JsonElement image)
        {
            string u = Get(image, "url"); int at = u?.IndexOf("base64,", StringComparison.Ordinal) ?? -1; if (at < 0 || !u.StartsWith("data:image/", StringComparison.Ordinal)) return null;
            try { return Convert.FromBase64String(u.Substring(at + 7)); } catch (FormatException) { return null; }
        }

        static void Walk(JsonElement e, PhoneCard card, string link)
        {
            foreach (var x in Inside(e))
            {
                string kind = Kind(x); link = LinkOf(x) ?? link;
                if (kind == "ImageSet" && card.Screen == null) { var p = Inside(x).Select(Picture).ToList(); card.Screen = p.ElementAtOrDefault(0); card.Frame = p.ElementAtOrDefault(1); card.Link = link; }
                else if (kind == "TextBlock" && string.Equals(Get(x, "weight"), "bolder", StringComparison.OrdinalIgnoreCase)) { if (card.Name == null) card.Name = Get(x, "text"); else if (Get(x, "style") == "heading") card.RecentTitle = Get(x, "text"); }
                else if (Get(x, "customStyle") == "list")
                {
                    var rows = Inside(x).Select(r => { var texts = All(r).Where(t => Kind(t) == "TextBlock").Select(t => Get(t, "text")).Where(t => !string.IsNullOrWhiteSpace(t)).ToList(); var image = All(r).FirstOrDefault(i => Kind(i) == "Image"); return new PhoneItem { Title = texts.FirstOrDefault(), Detail = texts.ElementAtOrDefault(1), Tip = Get(r, "tooltip"), Link = LinkOf(r), Picture = image.ValueKind == JsonValueKind.Object ? Picture(image) : null }; }).Where(i => i.Title != null && i.Link != null).ToList();
                    if (rows.All(i => i.Detail == null) && card.Features.Count == 0) card.Features = rows; else card.Recent.AddRange(rows);
                }
                else if (kind == "ColumnSet" && card.Name != null && card.Marks.Count == 0 && card.Features.Count == 0 && LinkOf(x) == null && All(x).Any(i => Kind(i) == "Image"))
                {
                    foreach (var i in All(x).Where(i => Kind(i) == "Image")) card.Marks.Add((Picture(i), Get(i, "tooltip") ?? Get(i, "altText"))); card.Battery = All(x).Where(t => Kind(t) == "TextBlock").Select(t => Get(t, "text")).FirstOrDefault(t => t?.Contains('%') == true); card.BatteryTip = card.Battery == null ? null : card.Marks.LastOrDefault().tip;
                }
                else Walk(x, card, link);
            }
        }

        // Turns the bytes into a picture. Plain one-colour symbols take on the panel's ink, while coloured parts such as a green tick stay as they are.
        public static BitmapSource Draw(byte[] bytes, Color? ink = null)
        {
            if (bytes == null) return null;
            try
            {
                var b = new BitmapImage(); b.BeginInit(); b.CacheOption = BitmapCacheOption.OnLoad; b.StreamSource = new MemoryStream(bytes); b.EndInit(); b.Freeze(); if (ink is not Color c) return b;
                var f = new FormatConvertedBitmap(b, PixelFormats.Bgra32, null, 0); int w = f.PixelWidth, h = f.PixelHeight; var px = new byte[w * h * 4]; f.CopyPixels(px, w * 4, 0);
                // Mostly coloured, like a white tick on a green disc: it carries its own contrast.
                int solid = 0, coloured = 0; for (int i = 0; i < px.Length; i += 4) if (px[i + 3] > 128) { solid++; if (Math.Max(px[i], Math.Max(px[i + 1], px[i + 2])) - Math.Min(px[i], Math.Min(px[i + 1], px[i + 2])) >= 40) coloured++; } if (coloured * 2 > solid) return b;
                for (int i = 0; i < px.Length; i += 4) if (Math.Max(px[i], Math.Max(px[i + 1], px[i + 2])) - Math.Min(px[i], Math.Min(px[i + 1], px[i + 2])) < 40) { px[i] = c.B; px[i + 1] = c.G; px[i + 2] = c.R; }
                var r = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgra32, null, px, w * 4); r.Freeze(); return r;
            }
            catch (Exception ex) when (ex is NotSupportedException || ex is FileFormatException || ex is IOException || ex is ArgumentException) { return null; }
        }
    }
}
