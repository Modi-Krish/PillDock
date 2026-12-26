using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32;

namespace PillDock.Files
{
    // Windows' own right-click menu, with everything other programs have added to it. Those additions can be slow, so the menu lives on a thread of
    // its own and the window never waits for it.
    static class ShellMenu
    {
        [ComImport, Guid("000214E6-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IShellFolder
        {
            void ParseDisplayName(IntPtr h, IntPtr b, [MarshalAs(UnmanagedType.LPWStr)] string name, IntPtr eaten, out IntPtr id, IntPtr marks); void EnumObjects(IntPtr h, int flags, out IntPtr list); void BindToObject(IntPtr id, IntPtr b, in Guid iid, [MarshalAs(UnmanagedType.Interface)] out object o); void BindToStorage(IntPtr id, IntPtr b, in Guid iid, out IntPtr o);
            [PreserveSig] int CompareIDs(IntPtr l, IntPtr a, IntPtr b); void CreateViewObject(IntPtr h, in Guid iid, [MarshalAs(UnmanagedType.Interface)] out object o); void GetAttributesOf(uint n, IntPtr ids, ref uint marks); void GetUIObjectOf(IntPtr h, uint n, [MarshalAs(UnmanagedType.LPArray, SizeParamIndex = 1)] IntPtr[] ids, in Guid iid, IntPtr r, [MarshalAs(UnmanagedType.Interface)] out object o);
        }
        [ComImport, Guid("000214e4-0000-0000-c000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IContextMenu { [PreserveSig] int QueryContextMenu(IntPtr m, uint at, uint first, uint last, uint flags); [PreserveSig] int InvokeCommand(ref INVOKE i); [PreserveSig] int GetCommandString(UIntPtr id, uint what, IntPtr r, IntPtr name, uint n); }
        [ComImport, Guid("000214f4-0000-0000-c000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IContextMenu2 { [PreserveSig] int QueryContextMenu(IntPtr m, uint at, uint first, uint last, uint flags); [PreserveSig] int InvokeCommand(ref INVOKE i); [PreserveSig] int GetCommandString(UIntPtr id, uint what, IntPtr r, IntPtr name, uint n); [PreserveSig] int HandleMenuMsg(uint m, IntPtr w, IntPtr l); }
        [ComImport, Guid("BCFCE0A0-EC17-11d0-8D10-00A0C90F2719"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IContextMenu3 { [PreserveSig] int QueryContextMenu(IntPtr m, uint at, uint first, uint last, uint flags); [PreserveSig] int InvokeCommand(ref INVOKE i); [PreserveSig] int GetCommandString(UIntPtr id, uint what, IntPtr r, IntPtr name, uint n); [PreserveSig] int HandleMenuMsg(uint m, IntPtr w, IntPtr l); [PreserveSig] int HandleMenuMsg2(uint m, IntPtr w, IntPtr l, out IntPtr result); }
        [StructLayout(LayoutKind.Sequential)] struct INVOKE { public int Size, Mask; public IntPtr Window, Verb, Parameters, Directory; public int Show, HotKey; public IntPtr Icon, Title, VerbW, ParametersW, DirectoryW, TitleW; public POINT At; }
        [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = false)] static extern void SHParseDisplayName(string name, IntPtr b, out IntPtr id, uint want, out uint got);
        [DllImport("shell32.dll", PreserveSig = false)] static extern void SHBindToParent(IntPtr id, in Guid iid, [MarshalAs(UnmanagedType.Interface)] out object parent, out IntPtr child);
        [DllImport("shell32.dll", PreserveSig = false)] static extern void SHGetDesktopFolder(out IShellFolder f);
        [DllImport("user32.dll")] static extern IntPtr CreatePopupMenu(); [DllImport("user32.dll")] static extern bool DestroyMenu(IntPtr m);
        [DllImport("user32.dll")] static extern int TrackPopupMenuEx(IntPtr m, uint flags, int x, int y, IntPtr h, IntPtr p);

        sealed class Host : System.Windows.Forms.NativeWindow
        {
            public object Menu; public Host() => CreateHandle(new System.Windows.Forms.CreateParams { Caption = "PillDock menu", Style = unchecked((int)0x80000000), ExStyle = 0x80 });
            protected override void WndProc(ref System.Windows.Forms.Message m)
            {
                if (m.Msg is 0x117 or 0x2B or 0x2C or 0x120) // other programs draw some entries themselves
                    try { if (Menu is IContextMenu3 c3) { if (c3.HandleMenuMsg2((uint)m.Msg, m.WParam, m.LParam, out var r) == 0) { m.Result = r; return; } } else if (Menu is IContextMenu2 c2 && c2.HandleMenuMsg((uint)m.Msg, m.WParam, m.LParam) == 0) return; } catch (Exception ex) { Log.Error("menu", ex); }
                base.WndProc(ref m);
            }
        }

        // Without paths it is the menu of the folder's background. Calls back once the menu has gone.
        public static void Show(IntPtr owner, string folder, IReadOnlyList<string> paths, int x, int y, Action closed)
        {
            var t = new Thread(() =>
            {
                var ids = new List<IntPtr>(); IntPtr popup = IntPtr.Zero; Host host = null;
                try
                {
                    host = new Host(); object o; Guid folderId = typeof(IShellFolder).GUID, menuId = typeof(IContextMenu).GUID;
                    if (paths.Count > 0)
                    {
                        IShellFolder parent = null; var children = new List<IntPtr>(); foreach (var p in paths) { SHParseDisplayName(p, IntPtr.Zero, out var id, 0, out _); ids.Add(id); SHBindToParent(id, folderId, out var f, out var child); parent ??= (IShellFolder)f; children.Add(child); }
                        parent.GetUIObjectOf(host.Handle, (uint)children.Count, children.ToArray(), menuId, IntPtr.Zero, out o);
                    }
                    else { SHParseDisplayName(folder, IntPtr.Zero, out var id, 0, out _); ids.Add(id); SHGetDesktopFolder(out var desk); desk.BindToObject(id, IntPtr.Zero, folderId, out var f); ((IShellFolder)f).CreateViewObject(host.Handle, menuId, out o); }
                    var menu = (IContextMenu)o; host.Menu = o; popup = CreatePopupMenu(); menu.QueryContextMenu(popup, 0, 1, 0x7FFF, Native.GetAsyncKeyState(0x10) < 0 ? 0x100u : 0); Native.SetForegroundWindow(host.Handle);
                    int picked = TrackPopupMenuEx(popup, 0x100 | 2, x, y, host.Handle, IntPtr.Zero); Native.SetForegroundWindow(owner);
                    if (picked > 0)
                    {
                        var at = Marshal.StringToHGlobalAnsi(folder); var atW = Marshal.StringToHGlobalUni(folder);
                        var i = new INVOKE { Size = Marshal.SizeOf<INVOKE>(), Mask = 0x4000 | 0x20000000, Window = owner, Verb = (IntPtr)(picked - 1), VerbW = (IntPtr)(picked - 1), Directory = at, DirectoryW = atW, Show = 1, At = new POINT { X = x, Y = y } }; int hr = menu.InvokeCommand(ref i); Marshal.FreeHGlobal(at); Marshal.FreeHGlobal(atW); if (hr < 0) Log.Error("menu command", Marshal.GetExceptionForHR(hr));
                    }
                    closed(); closed = null; if (picked > 0) { var end = Environment.TickCount64 + 8000; while (Environment.TickCount64 < end) { System.Windows.Forms.Application.DoEvents(); Thread.Sleep(30); } } // some commands only start their work now
                }
                catch (Exception ex) { Log.Error("windows menu", ex); }
                finally { if (popup != IntPtr.Zero) DestroyMenu(popup); foreach (var id in ids) Marshal.FreeCoTaskMem(id); host?.DestroyHandle(); closed?.Invoke(); }
            }) { IsBackground = true, Name = "Windows menu" };
            t.SetApartmentState(ApartmentState.STA); t.Start();
        }
    }

    static class ShellHelp
    {
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern bool ShellExecuteEx(ref EXECUTE e);
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] struct EXECUTE { public int Size; public uint Mask; public IntPtr Window; public string Verb, File, Parameters, Directory; public int Show; public IntPtr App, IdList; public string Class; public IntPtr Key; public uint HotKey; public IntPtr Icon, Process; }
        public static void Properties(IntPtr owner, string path) { var e = new EXECUTE { Size = Marshal.SizeOf<EXECUTE>(), Mask = 0xC, Window = owner, Verb = "properties", File = path, Show = 5 }; ShellExecuteEx(ref e); }
        public static void OpenWith(string path) { try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("rundll32.exe", $"shell32.dll,OpenAs_RunDLL {path}") { UseShellExecute = false })?.Dispose(); } catch (System.ComponentModel.Win32Exception ex) { Log.Error("open with", ex); } }
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern int SHParseDisplayName(string name, IntPtr b, out IntPtr id, uint want, out uint got); [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern int SHGetNameFromIDList(IntPtr id, uint form, out IntPtr name);
        // "shell:Downloads" is a folder like any other; Control Panel is not. Gives the path, or null.
        public static string Resolve(string place)
        {
            if (SHParseDisplayName(place, IntPtr.Zero, out var id, 0, out _) != 0) return null; try { if (SHGetNameFromIDList(id, 0x80058000, out var name) != 0) return null; var s = Marshal.PtrToStringUni(name); Marshal.FreeCoTaskMem(name); return Directory.Exists(s) ? s : null; } finally { Marshal.FreeCoTaskMem(id); }
        }
        // Control Panel, Fonts and the like are shown by Explorer. It has to be asked with a verb of its own: opened the plain way, they would come straight back
        // to whoever opens folders, which is us.
        public static void InExplorer(string place) { var e = new EXECUTE { Size = Marshal.SizeOf<EXECUTE>(), Mask = 0x100 | 0x400, Verb = "opennewwindow", File = place, Show = 1 }; if (!ShellExecuteEx(ref e)) Log.Error("open in explorer", new System.ComponentModel.Win32Exception()); }
        public static void Terminal(string folder)
        {
            foreach (var (exe, args) in new[] { ("wt.exe", $"-d \"{folder.TrimEnd('\\')}\\.\""), ("powershell.exe", "") })
                try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(exe, args) { UseShellExecute = true, WorkingDirectory = folder })?.Dispose(); return; } catch (System.ComponentModel.Win32Exception) { }
        }

        // Windows' own Share window.
        public static async void Share(IntPtr owner, IReadOnlyList<string> paths)
        {
            try
            {
                var items = new List<Windows.Storage.IStorageItem>(); foreach (var p in paths) items.Add(Directory.Exists(p) ? await Windows.Storage.StorageFolder.GetFolderFromPathAsync(p) : await Windows.Storage.StorageFile.GetFileFromPathAsync(p));
                var m = Windows.ApplicationModel.DataTransfer.DataTransferManagerInterop.GetForWindow(owner); void Give(Windows.ApplicationModel.DataTransfer.DataTransferManager s, Windows.ApplicationModel.DataTransfer.DataRequestedEventArgs e) { m.DataRequested -= Give; e.Request.Data.Properties.Title = paths.Count == 1 ? Path.GetFileName(paths[0]) : paths.Count + " files"; e.Request.Data.SetStorageItems(items); }
                m.DataRequested += Give; Windows.ApplicationModel.DataTransfer.DataTransferManagerInterop.ShowShareUIForWindow(owner);
            }
            catch (Exception ex) { Log.Error("share", ex); }
        }

        // Asks Windows to let go of a USB drive. Answers whether it is really gone.
        public static Task<bool> Eject(string drive)
        {
            var done = new TaskCompletionSource<bool>();
            var t = new Thread(() =>
            {
                try
                {
                    dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application")); shell.NameSpace(17).ParseName(drive).InvokeVerb("Eject");
                    for (int i = 0; i < 60; i++) { System.Windows.Forms.Application.DoEvents(); Thread.Sleep(100); if (!Directory.Exists(drive)) { done.SetResult(true); return; } } done.SetResult(false);
                }
                catch (Exception ex) { Log.Error("eject", ex); done.TrySetResult(false); }
            }) { IsBackground = true, Name = "Eject" }; t.SetApartmentState(ApartmentState.STA); t.Start(); return done.Task;
        }
    }

    // Lets folders, Win+E and the Recycle Bin open in PillDock Files. Everything is written for this user only and beside what Windows has, which is not
    // touched: taking our entries away brings File Explorer back.
    static class Default
    {
        const string Classes = @"Software\Classes", WinE = @"CLSID\{52205fd8-5dfb-447d-801a-d0b52f2e83e1}\shell\opennewwindow\command", BinId = @"CLSID\{645FF040-5081-101B-9F08-00AA002F954E}\shell\open\command";
        static readonly string[] keys = { @"Folder\shell\open\command", @"Folder\shell\explore\command", WinE, BinId };
        internal static string Root = Classes; // the test uses a place of its own

        static string Command(string exe, string key) => $"\"{exe}\" {FilesApp.Argument}" + (key == WinE ? "" : key == BinId ? $" \"{Bin.Place}\"" : " \"%1\"");
        static bool Ours(string command) => command != null && command.Contains("PillDock.exe\" " + FilesApp.Argument, StringComparison.OrdinalIgnoreCase);

        public static bool On { get { using var k = Registry.CurrentUser.OpenSubKey(Root + "\\" + keys[0]); return Ours(k?.GetValue("") as string); } }
        public static void Set(bool on, string exe = null)
        {
            exe ??= Environment.ProcessPath;
            foreach (var key in keys)
            {
                string path = Root + "\\" + key; string had; using (var k = Registry.CurrentUser.OpenSubKey(path)) had = k?.GetValue("") as string;
                // Another file manager's entry is remembered and put back later.
                if (on) { using var k = Registry.CurrentUser.CreateSubKey(path); if (had != null && !Ours(had)) k.SetValue("PillDockBefore", had); k.SetValue("", Command(exe, key)); k.SetValue("DelegateExecute", ""); }
                else if (Ours(had))
                {
                    string before; using (var k = Registry.CurrentUser.OpenSubKey(path, true)) { before = k.GetValue("PillDockBefore") as string; if (before != null) { k.SetValue("", before); k.DeleteValue("PillDockBefore"); } }
                    if (before == null) { Registry.CurrentUser.DeleteSubKey(path, false); for (var up = Path.GetDirectoryName(path); up != null && up.Length > Root.Length; up = Path.GetDirectoryName(up)) { using (var k = Registry.CurrentUser.OpenSubKey(up)) if (k == null || k.SubKeyCount > 0 || k.ValueCount > 0) break; Registry.CurrentUser.DeleteSubKey(up, false); } }
                }
            }
            SHChangeNotify(0x8000000, 0, IntPtr.Zero, IntPtr.Zero);
        }
        [DllImport("shell32.dll")] static extern void SHChangeNotify(int what, uint flags, IntPtr a, IntPtr b);
    }
}
