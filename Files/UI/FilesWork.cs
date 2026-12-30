using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using PillDock.Overlays;

namespace PillDock.Files
{
    // The part of the window that changes files, asks before it matters, and shows how far it is.
    sealed partial class FilesWindow
    {
        static string Things(IReadOnlyCollection<string> paths) => paths.Count == 1 ? $"“{Path.GetFileName(paths.First().TrimEnd('\\'))}”" : $"{paths.Count:N0} things";
        // Every view that shows one of these folders looks again. The one in front chooses what is new.
        static void Again(IEnumerable<string> folders, ICollection<string> chosen = null, FolderView front = null)
        {
            var set = folders.Where(f => f != null).ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach (var w in All) foreach (var t in w.tabs) foreach (var v in new[] { t.A, t.B }) if (v?.Place != null && set.Contains(v.Place)) { if (v == front && chosen?.Count > 0) { void Then() { v.Arrived -= Then; v.PickAll(chosen); } v.Arrived += Then; } v.Refresh(); }
        }

        // ---- copying and moving

        public async void Take(IReadOnlyList<string> from, string to, bool move) => await TakeNow(from, to, move);
        public async Task TakeNow(IReadOnlyList<string> from, string to, bool move)
        {
            if (from.Count == 0) return; if (to == Bin.Place) { Delete(from.ToList(), false, View, null); return; }
            var job = new Job { Title = $"{(move ? "Moving" : "Copying")} {Things(from)}", Where = to }; FastCopy plan = null; string trouble = null; bool stopped = false; var parents = from.Select(Path.GetDirectoryName).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            try
            {
                await Task.Run(() => plan = new FastCopy(from, to, move, job)); if (plan.Files == 0 && job.Trouble.IsEmpty && plan.Clashes.Count == 0 && move) return; var how = Clash.Replace;
                if (plan.Clashes.Count > 0)
                {
                    var names = plan.Clashes.Take(6).Select(c => Path.GetRelativePath(to, c)).ToList(); var more = new StackPanel { Margin = new Thickness(0, 4, 0, 0) }; foreach (var n in names) more.Children.Add(Parts.Text(n, 12.5, false, "Quiet")); if (plan.Clashes.Count > 6) more.Children.Add(Parts.Text($"and {plan.Clashes.Count - 6:N0} more", 12.5, false, "Quiet"));
                    int a = await Ask(plan.Clashes.Count == 1 ? "This file is already there" : $"{plan.Clashes.Count:N0} files are already there", $"What should happen with {(plan.Clashes.Count == 1 ? "it" : "them")} in “{TitleOf(to)}”?", more, "Keep both", "Replace", "Skip"); if (a < 0) return; how = a == 0 ? Clash.Both : a == 1 ? Clash.Replace : Clash.Skip;
                }
                await Jobs.Run(job, () => plan.Run(how));
            }
            catch (OperationCanceledException) { stopped = true; }
            catch (Refused ex) { trouble = ex.Message; }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is AggregateException) { trouble = ex.Message; Log.Error("copy", ex); }
            if (plan != null && (plan.Made.Count > 0 || plan.Moved.Count > 0))
            {
                var made = plan.Made.ToList(); var moved = plan.Moved.ToList(); string what = move ? "Move" : "Copy";
                if (move) Undo.Add(what, () => PutBack(moved, made)); else Undo.Add(what, async () => { await Engine.Recycle(window.Handle, made.Where(Names.Exists).ToList()); Again(new[] { to }); });
            }
            Again(parents.Append(to), plan?.Made.Concat(plan.Moved.Select(m => m.to)).Where(p => Names.Same(Path.GetDirectoryName(p), to)).ToList(), View); LoadDrives();
            if (trouble != null) await Ask(move ? "Moving didn't work" : "Copying didn't work", trouble, null, "OK"); else if (stopped) return; else if (!job.Trouble.IsEmpty) await Failed(job, move ? "moved" : "copied", async paths => { await Engine.Copy(window.Handle, paths, to, move); Again(parents.Append(to)); });
        }
        async Task PutBack(List<(string from, string to)> moved, List<string> made)
        {
            var job = new Job { Title = "Putting things back", Where = "" };
            await Jobs.Run(job, () =>
            {
                foreach (var (from, to) in Enumerable.Reverse(moved)) try { if (!Names.Exists(to) || Names.Exists(from)) { job.Failed(to, Names.Exists(from) ? "its old place is taken" : "isn't there any more"); continue; } Directory.CreateDirectory(Path.GetDirectoryName(from)); if (Directory.Exists(to)) Directory.Move(to, from); else File.Move(to, from); } catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { job.Failed(to, FastCopy.Reason(ex)); }
                foreach (var d in made.OrderByDescending(m => m.Length)) try { if (Directory.Exists(d) && !Directory.EnumerateFiles(d, "*", SearchOption.AllDirectories).Any()) Directory.Delete(d, true); } catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { } // folders that were only made to move something into
            });
            Again(moved.SelectMany(m => new[] { Path.GetDirectoryName(m.from), Path.GetDirectoryName(m.to) }).Concat(made.Select(Path.GetDirectoryName)).Distinct()); if (!job.Trouble.IsEmpty) await Failed(job, "put back", null);
        }
        async Task Failed(Job job, string what, Func<List<string>, Task> windows)
        {
            var all = job.Trouble.ToList(); var more = new StackPanel { Margin = new Thickness(0, 4, 0, 0) }; foreach (var (path, why) in all.Take(6)) more.Children.Add(Parts.Text($"{Path.GetFileName(path)}: {why}", 12.5, false, "Quiet")); if (all.Count > 6) more.Children.Add(Parts.Text($"and {all.Count - 6:N0} more", 12.5, false, "Quiet"));
            bool denied = windows != null && all.All(t => t.why == "Windows doesn't allow it") && all.All(t => Names.Exists(t.path)); int a = await Ask(all.Count == 1 ? $"One thing wasn't {what}" : $"{all.Count:N0} things weren't {what}", "Everything else is done." , more, denied ? new[] { "Try as administrator", "Leave it" } : new[] { "OK" }); if (denied && a == 0) await windows(all.Select(t => t.path).ToList());
        }

        internal static IDataObject Sample; // for the tests: pasted instead of what is in the clipboard, which belongs to whoever uses this PC
        public async void Paste(string to)
        {
            try
            {
                var data = Sample ?? Clipboard.GetDataObject(); if (data == null) return;
                if (data.GetDataPresent(DataFormats.FileDrop) && data.GetData(DataFormats.FileDrop) is string[] files) { bool cut = data.GetData("Preferred DropEffect") is MemoryStream m && m.ReadByte() is int b && (b & 2) != 0 && (b & 1) == 0; await TakeNow(files, to, cut); if (cut && Sample == null) try { Clipboard.Clear(); } catch (System.Runtime.InteropServices.COMException) { } return; }
                string made = null;
                if (Clipboard.ContainsImage() && Clipboard.GetImage() is BitmapSource pic) { var e = new PngBitmapEncoder(); e.Frames.Add(BitmapFrame.Create(pic)); made = Names.Free(Path.Combine(to, "Picture.png")); using var f = File.Create(made); e.Save(f); }
                else if (Clipboard.ContainsText()) { made = Names.Free(Path.Combine(to, "Text.txt")); var text = Clipboard.GetText(); await Task.Run(() => File.WriteAllText(made, text)); }
                if (made != null) { Undo.Add("Paste", async () => { await Engine.Recycle(window.Handle, new[] { made }); Again(new[] { to }); }); Again(new[] { to }, new[] { made }, View); }
            }
            catch (Exception ex) when (ex is System.Runtime.InteropServices.COMException || ex is IOException || ex is UnauthorizedAccessException) { Log.Error("paste", ex); Explain("That couldn't be pasted", ex is UnauthorizedAccessException ? "Windows doesn't allow it here." : ex.Message); }
        }

        // ---- dropping: between folders of one drive it moves, otherwise it copies; Ctrl always copies and Shift always moves

        static DragDropEffects Means(DragEventArgs e, string to, out string[] files)
        {
            files = null; if (to == null || !e.Data.GetDataPresent(DataFormats.FileDrop)) return DragDropEffects.None; try { files = e.Data.GetData(DataFormats.FileDrop) as string[]; } catch (System.Runtime.InteropServices.COMException) { } if (files == null || files.Length == 0) return DragDropEffects.None;
            if (to == Bin.Place) return e.AllowedEffects.HasFlag(DragDropEffects.Move) ? DragDropEffects.Move : DragDropEffects.None; if (files.Any(f => Names.Inside(to, f)) ) return DragDropEffects.None; bool ctrl = e.KeyStates.HasFlag(DragDropKeyStates.ControlKey), shift = e.KeyStates.HasFlag(DragDropKeyStates.ShiftKey), here = files.All(f => Names.Same(Path.GetDirectoryName(f), to));
            var want = ctrl ? DragDropEffects.Copy : shift ? DragDropEffects.Move : files.All(f => Names.Same(Path.GetPathRoot(f), Path.GetPathRoot(to))) ? DragDropEffects.Move : DragDropEffects.Copy; if (here && want == DragDropEffects.Move) return DragDropEffects.None; return e.AllowedEffects.HasFlag(want) ? want : e.AllowedEffects.HasFlag(DragDropEffects.Copy) ? DragDropEffects.Copy : DragDropEffects.None;
        }
        public void Hint(DragEventArgs e, string to) => e.Effects = Means(e, to, out _);
        public void Dropped(DragEventArgs e, string to) { var how = Means(e, to, out var files); e.Effects = DragDropEffects.None; if (how == DragDropEffects.None) return; e.Effects = how == DragDropEffects.Move ? DragDropEffects.None : how; root.Dispatcher.BeginInvoke(new Action(() => Take(files, to, how == DragDropEffects.Move))); } // we move the files ourselves, so the other side must not delete them as well
        void Droppable(FrameworkElement e, Func<string> to, Action linger = null)
        {
            e.AllowDrop = true; var wait = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(650) }; wait.Tick += (s, a) => { wait.Stop(); linger?.Invoke(); }; void Off() { wait.Stop(); e.Opacity = 1; }
            e.DragEnter += (s, a) => { if (linger != null) wait.Start(); }; e.DragOver += (s, a) => { Hint(a, to()); e.Opacity = a.Effects == DragDropEffects.None ? 1 : .6; a.Handled = true; }; e.DragLeave += (s, a) => Off(); e.Drop += (s, a) => { Off(); var t = to(); if (t != null) Dropped(a, t); a.Handled = true; };
        }

        // ---- deleting and bringing back

        public async void Delete(List<string> paths, bool forGood, FolderView view, string next) => await DeleteNow(paths, forGood, view, next);
        public async Task DeleteNow(List<string> paths, bool forGood, FolderView view, string next)
        {
            var parents = paths.Select(Path.GetDirectoryName).Distinct(StringComparer.OrdinalIgnoreCase).ToList(); peek?.Close();
            if (forGood) { if (await Ask($"Delete {Things(paths)} for good?", "This can't be undone, and it won't be in the Recycle Bin.", null, "Delete for good", "Keep") != 0) return; await Engine.Destroy(window.Handle, paths); }
            else
            {
                var since = DateTime.UtcNow.AddSeconds(-2); await Engine.Recycle(window.Handle, paths); var gone = paths.Where(p => !Names.Exists(p)).ToHashSet(StringComparer.OrdinalIgnoreCase);
                if (gone.Count > 0) Undo.Add("Delete", async () => { var job = new Job { Title = "Putting things back", Where = "" }; await Jobs.Run(job, () => { var back = Bin.Read().Where(t => gone.Contains(t.From) && t.Deleted >= since).ToList(); if (back.Count == 0) job.Failed(gone.First(), "isn't in the Recycle Bin any more"); Bin.Restore(back, job); }); Again(parents.Append(Bin.Place), gone, View); if (!job.Trouble.IsEmpty) await Failed(job, "put back", null); });
            }
            if (view.Query != null) view.EndSearch(); else { Again(parents.Where(p => !Names.Same(p, view.Place))); view.Refresh(next); }
        }
        public async void Restore(List<Bin.Thing> things) => await RestoreNow(things);
        public async Task RestoreNow(List<Bin.Thing> things) { if (things.Count == 0) return; var job = new Job { Title = "Putting things back", Where = "" }; await Jobs.Run(job, () => Bin.Restore(things, job)); Again(things.Select(t => Path.GetDirectoryName(t.From)).Append(Bin.Place)); if (!job.Trouble.IsEmpty) await Failed(job, "put back", null); }
        public async void Destroy(List<Bin.Thing> things) { if (things.Count == 0 || await Ask(things.Count == 1 ? $"Delete “{Path.GetFileName(things[0].From)}” for good?" : $"Delete {things.Count:N0} things for good?", "This can't be undone.", null, "Delete for good", "Keep") != 0) return; var job = new Job { Title = "Deleting", Where = "" }; await Jobs.Run(job, () => Bin.Destroy(things, job)); Again(new[] { Bin.Place }); LoadDrives(); if (!job.Trouble.IsEmpty) await Failed(job, "deleted", null); }
        public async void EmptyBin(int n) { if (n < 0) n = await Task.Run(() => Bin.Read().Count); if (n == 0) return; if (await Ask("Empty the Recycle Bin?", $"{Say.Count(n, "thing", "things")} will be deleted for good. This can't be undone.", null, "Empty it", "Keep") != 0) return; await Jobs.Run(new Job { Title = "Emptying the Recycle Bin", Where = "" }, Bin.Empty); Again(new[] { Bin.Place }); LoadDrives(); }
        public async void TakeBack() { try { await Undo.Take(); View.Refresh(); } catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { Explain("That couldn't be taken back", FastCopy.Reason(ex)); } }

        // ---- names

        static void Move(string from, string to) { if (Directory.Exists(from)) { if (Names.Same(from, to)) { var between = from + ".~pilldock"; Directory.Move(from, between); Directory.Move(between, to); } else Directory.Move(from, to); } else File.Move(from, to); }
        // Gives back the new path, or null if it stayed as it was.
        public async Task<string> Rename(string path, string name)
        {
            string to = Path.Combine(Path.GetDirectoryName(path), name); if (!Names.Same(path, to) && await Task.Run(() => Names.Exists(to))) { Explain("That name is taken", $"There already is “{name}” in this folder."); return null; }
            try { await Task.Run(() => Move(path, to)); } catch (UnauthorizedAccessException) { if (!await Engine.Rename(window.Handle, path, name) || !Names.Exists(to)) return null; } catch (IOException ex) { Explain("The name couldn't be changed", FastCopy.Reason(ex)); return null; }
            Undo.Add("Rename", async () => { await Task.Run(() => Move(to, path)); Again(new[] { Path.GetDirectoryName(path) }, new[] { path }, View); }); return to;
        }

        public async void RenameMany(List<FileItem> items, FolderView view)
        {
            TextBox Field(string name, string text, double wide) { var t = new TextBox { Text = text, Width = wide, Height = 32, Margin = new Thickness(0, 4, 8, 4), Padding = new Thickness(11, 0, 11, 0) }; t.SetResourceReference(FrameworkElement.StyleProperty, "Field"); t.SetResourceReference(TextBox.CaretBrushProperty, "Ink"); AutomationProperties.SetName(t, name); return t; }
            StackPanel Labelled(string label, TextBox t) { var s = new StackPanel(); s.Children.Add(Parts.Text(label, 11.5, false, "Quiet")); s.Children.Add(t); return s; }
            bool number = false; TextBox find = Field("Find", "", 190), with = Field("Replace with", "", 190), stem = Field("New name", Path.GetFileNameWithoutExtension(items[0].Name), 250), first = Field("First number", "1", 90); var swap = new StackPanel { Orientation = Orientation.Horizontal }; swap.Children.Add(Labelled("Replace this", find)); swap.Children.Add(Labelled("with this", with)); var count = new StackPanel { Orientation = Orientation.Horizontal, Visibility = Visibility.Collapsed }; count.Children.Add(Labelled("New name", stem)); count.Children.Add(Labelled("Start at", first));
            var list = new StackPanel { Margin = new Thickness(0, 6, 0, 0) }; Button a = null, b = null; void Kind(bool n) { number = n; swap.Visibility = n ? Visibility.Collapsed : Visibility.Visible; count.Visibility = n ? Visibility.Visible : Visibility.Collapsed; a.SetResourceReference(Control.BackgroundProperty, n ? "Tile" : "Pick"); b.SetResourceReference(Control.BackgroundProperty, n ? "Pick" : "Tile"); Preview(); }
            List<(FileItem item, string name)> Plan()
            {
                int n = int.TryParse(first.Text, out int f) && f >= 0 ? f : 1, digits = Math.Max(first.Text.Trim().Length, (n + items.Count - 1).ToString().Length);
                return items.Select((x, i) => (x, number ? $"{stem.Text.Trim()} {(n + i).ToString().PadLeft(digits, '0')}{(x.IsFolder ? "" : Path.GetExtension(x.Name))}" : find.Text.Length == 0 ? x.Name : Regex.Replace(x.Name, Regex.Escape(find.Text), with.Text.Replace("$", "$$"), RegexOptions.IgnoreCase))).ToList();
            }
            string Wrong(List<(FileItem item, string name)> plan) { var bad = plan.Select(p => Names.Wrong(p.name)).FirstOrDefault(w => w != null); if (bad != null) return bad; if (plan.Select(p => Path.Combine(p.item.Folder, p.name)).Distinct(StringComparer.OrdinalIgnoreCase).Count() < plan.Count) return "Two of them would get the same name."; var own = items.Select(i => i.Path).ToHashSet(StringComparer.OrdinalIgnoreCase); return plan.Any(p => !own.Contains(Path.Combine(p.item.Folder, p.name)) && Names.Exists(Path.Combine(p.item.Folder, p.name))) ? "One of these names is already taken." : null; }
            void Preview() { list.Children.Clear(); var plan = Plan(); foreach (var (x, name) in plan.Take(6)) list.Children.Add(Parts.Text(name == x.Name ? x.Name : $"{x.Name}  →  {name}", 12.5, false, name == x.Name ? "Quiet" : "Ink")); if (plan.Count > 6) list.Children.Add(Parts.Text($"and {plan.Count - 6:N0} more", 12.5, false, "Quiet")); }
            a = Parts.Button("Text", "Replace text", "Replace text", () => Kind(false)); b = Parts.Button("Text", "New name and number", "New name and number", () => Kind(true)); b.Margin = new Thickness(6, 0, 0, 0); var kinds = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 4, 0, 8) }; kinds.Children.Add(a); kinds.Children.Add(b); foreach (var t in new[] { find, with, stem, first }) t.TextChanged += (s, e) => Preview(); var more = new StackPanel(); more.Children.Add(kinds); more.Children.Add(swap); more.Children.Add(count); more.Children.Add(list); Kind(false);
            var answer = Ask($"Rename {items.Count:N0} things", null, more, "Rename", "Cancel"); find.Focus(); if (await answer != 0) return; var final = Plan().Where(p => p.name != p.item.Name).ToList(); if (final.Count == 0) return; if (Wrong(final) is string w) { Explain("Nothing was renamed", w); return; }
            await RenameAll(final.Select(p => (p.item.Path, Path.Combine(p.item.Folder, p.name))).ToList(), view);
        }
        // Names may change places among each other (a to b while b becomes a), so everything first gets a name of its own in between.
        public async Task RenameAll(List<(string from, string to)> pairs, FolderView view, bool undo = true)
        {
            var job = new Job { Title = "Renaming", Where = "", Total = pairs.Count }; var done = new List<(string from, string to)>();
            await Jobs.Run(job, () =>
            {
                var between = new List<(string from, string mid, string to)>(); foreach (var (from, to) in pairs) { var mid = Path.Combine(Path.GetDirectoryName(from), Guid.NewGuid().ToString("N")[..8] + FastCopy.Unfinished); try { Move(from, mid); between.Add((from, mid, to)); } catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { job.Failed(from, FastCopy.Reason(ex)); } }
                foreach (var (from, mid, to) in between) try { Move(mid, to); done.Add((from, to)); job.Add(1); } catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { job.Failed(from, FastCopy.Reason(ex)); try { Move(mid, Names.Free(from)); } catch (Exception e2) when (e2 is IOException || e2 is UnauthorizedAccessException) { Log.Error("rename back " + mid, e2); } }
            });
            if (done.Count > 0 && undo) Undo.Add("Rename", () => { var back = done.Select(d => (d.to, d.from)).ToList(); return RenameBack(back, view); }); Again(pairs.Select(p => Path.GetDirectoryName(p.from)).Distinct(), done.Select(d => d.to).ToList(), view); if (!job.Trouble.IsEmpty) await Failed(job, "renamed", null);
        }
        async Task RenameBack(List<(string from, string to)> pairs, FolderView view) => await RenameAll(pairs, view, false);

        // ---- archives

        public async Task<List<string>> Extract(string file, string inside, ICollection<string> names, string to)
        {
            var job = new Job { Title = $"Taking out {(names == null ? $"“{Path.GetFileName(file)}”" : Things(names.ToList()))}", Where = to }; List<string> made = null; string trouble = null;
            try { await Jobs.Run(job, () => made = Archives.Extract(file, inside, names, to, job)); } catch (OperationCanceledException) { } catch (Exception ex) when (ex is Refused || ex is IOException || ex is UnauthorizedAccessException) { trouble = ex.Message; }
            if (trouble != null) { await Ask("This couldn't be taken out", trouble, null, "OK"); return null; } if (!job.Trouble.IsEmpty) await Failed(job, "taken out", null); return made;
        }
        public async void Unpack(string file, string inside, ICollection<string> names, string to) => await UnpackNow(file, inside, names, to);
        public async Task UnpackNow(string file, string inside, ICollection<string> names, string to)
        {
            string into = to; bool own = names == null; if (own) { var n = inside.Length > 0 ? inside.Split('/')[^1] : Path.GetFileNameWithoutExtension(file); if (n.EndsWith(".tar", StringComparison.OrdinalIgnoreCase)) n = n[..^4]; into = Names.Free(Path.Combine(to, n)); }
            var made = await Extract(file, inside, names, into); if (own && Directory.Exists(into) && !Directory.EnumerateFileSystemEntries(into).Any()) { Directory.Delete(into); return; } if (own && Directory.Exists(into)) made = new List<string> { into }; if (made == null || made.Count == 0) return; var all = made; Undo.Add("Taking out", async () => { await Engine.Recycle(window.Handle, all.Where(Names.Exists).ToList()); Again(new[] { to }); }); if (View.InArchive) View.Go(to, all[0]); else Again(new[] { to }, all, View);
        }
        public async void Pack(IReadOnlyList<string> paths, string place) => await PackNow(paths, place);
        public async Task PackNow(IReadOnlyList<string> paths, string place)
        {
            string zip = Names.Free(Path.Combine(place, (paths.Count == 1 ? Directory.Exists(paths[0]) ? Path.GetFileName(paths[0]) : Path.GetFileNameWithoutExtension(paths[0]) : TitleOf(place).TrimEnd(':')) + ".zip")); var job = new Job { Title = $"Packing {Things(paths)}", Where = place };
            try { await Jobs.Run(job, () => Archives.Pack(paths, zip, job)); } catch (OperationCanceledException) { return; } catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { Explain("The ZIP file couldn't be made", FastCopy.Reason(ex)); return; }
            Undo.Add("Packing", async () => { await Engine.Recycle(window.Handle, new[] { zip }); Again(new[] { place }); }); Again(new[] { place }, new[] { zip }, View); if (!job.Trouble.IsEmpty) await Failed(job, "packed", null);
        }

        public void Look(FolderView v) { var x = v.Selected.FirstOrDefault(); if (x == null || v.InBin) return; if (peek != null && peek.Open) { peek.Close(); return; } peek = new Peek(this, v); peek.Show(x); }

        // ---- cards: a question in the middle of the window

        TaskCompletionSource<int> asked;
        public void Explain(string title, string text) => _ = Ask(title, text, null, "OK");
        // The first answer is the one Enter gives. Esc means none of them: -1.
        public Task<int> Ask(string title, string text, UIElement more, params string[] answers)
        {
            asked?.TrySetResult(-1); var mine = asked = new TaskCompletionSource<int>(); cards.Children.Clear(); cards.Children.Add(new Border { Background = new SolidColorBrush(Color.FromArgb((byte)(dark ? 110 : 70), 0, 0, 0)), CornerRadius = new CornerRadius(window.Full ? 0 : 22) });
            var page = new StackPanel { Margin = new Thickness(22, 18, 22, 18) }; var head = Parts.Text(title, 16, true); head.TextWrapping = TextWrapping.Wrap; page.Children.Add(head); if (text != null) { var t = Parts.Text(text, 13, false, "Quiet"); t.TextWrapping = TextWrapping.Wrap; t.Margin = new Thickness(0, 6, 0, 0); page.Children.Add(t); } if (more != null) page.Children.Add(more);
            var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 18, 0, 0) }; for (int i = answers.Length - 1; i >= 0; i--) { int n = i; var b = Parts.Button(i == 0 ? "Main" : "Text", answers[i], answers[i], () => Answer(n)); b.MinWidth = 76; b.Margin = new Thickness(8, 0, 0, 0); row.Children.Add(b); } page.Children.Add(row);
            var card = new Border { Child = page, CornerRadius = new CornerRadius(20), BorderThickness = new Thickness(1), MinWidth = 340, MaxWidth = 480, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(20), RenderTransformOrigin = new Point(.5, .5) }.Colour(Border.BackgroundProperty, "Card").Colour(Border.BorderBrushProperty, "Line"); var grow = new ScaleTransform(.96, .96); card.RenderTransform = grow; cards.Children.Add(card); cards.Visibility = Visibility.Visible;
            var time = TimeSpan.FromMilliseconds(170 / Glass.Motion.Speed); foreach (var p in new[] { ScaleTransform.ScaleXProperty, ScaleTransform.ScaleYProperty }) grow.BeginAnimation(p, new DoubleAnimation(1, time) { EasingFunction = new CubicEase() }); cards.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, time)); ((Button)row.Children[^1]).Focus(); Asked?.Invoke(title); return mine.Task;
        }
        public event Action<string> Asked; // for the tests
        public void Answer(int n) { var a = asked; asked = null; cards.Visibility = Visibility.Collapsed; cards.Children.Clear(); List.Focus(); a?.TrySetResult(n); }
        bool CardKey(Key k) { if (k == Key.Escape) { Answer(-1); return true; } if (k == Key.Enter && Keyboard.FocusedElement is not Button) { Answer(0); return true; } return false; }

        // ---- how far it is

        readonly Dictionary<Job, (TextBlock now, Border bar, Button hold)> shown = new Dictionary<Job, (TextBlock, Border, Button)>();
        void Progress()
        {
            var all = Jobs.All.Where(j => (DateTime.UtcNow - j.Started).TotalMilliseconds > 350).ToList(); if (Jobs.Busy) tick.Start(); else tick.Stop();
            foreach (var j in shown.Keys.Where(j => !all.Contains(j)).ToList()) { jobs.Children.Remove((UIElement)((FrameworkElement)shown[j].now.Parent).Parent); shown.Remove(j); }
            foreach (var j in all)
            {
                if (!shown.TryGetValue(j, out var s))
                {
                    var page = new StackPanel(); var top = new DockPanel(); var stop = Parts.Button("Round", "\uE711", "Stop", j.Cancel); var hold = Parts.Button("Round", "\uE769", "Pause", () => j.Paused = !j.Paused); foreach (var b in new[] { stop, hold }) { b.Width = b.Height = 24; b.FontSize = 10; b.Focusable = false; DockPanel.SetDock(b, Dock.Right); top.Children.Add(b); } stop.ToolTip = "Stop"; top.Children.Add(Parts.Text(j.Title, 12, true));
                    var fill = new Border { CornerRadius = new CornerRadius(2), HorizontalAlignment = HorizontalAlignment.Left, Width = 0 }.Colour(Border.BackgroundProperty, "Accent"); var line = new Grid { Height = 4, Margin = new Thickness(0, 7, 0, 6) }; line.Children.Add(new Border { CornerRadius = new CornerRadius(2) }.Colour(Border.BackgroundProperty, "Track")); line.Children.Add(fill); var now = Parts.Text("", 11, false, "Quiet"); page.Children.Add(top); page.Children.Add(line); page.Children.Add(now); jobs.Children.Add(new Border { Child = page, CornerRadius = new CornerRadius(14), Padding = new Thickness(12, 7, 8, 9), Margin = new Thickness(0, 6, 0, 0) }.Colour(Border.BackgroundProperty, "Tile")); shown[j] = s = (now, fill, hold);
                }
                s.now.Text = j.Say(); s.bar.Width = j.Part * 158; s.hold.Content = j.Paused ? "\uE768" : "\uE769"; s.hold.ToolTip = j.Paused ? "Go on" : "Pause";
            }
        }
    }
}
