# Runs the self-tests on a machine that was made for this and is thrown away afterwards (see .github/workflows/elsewhere.yml). Not for a PC somebody uses:
# it changes the resolution and closes PillDock without asking.
param([string]$Exe, [string]$Out = 'out', [string]$Part = 'a')
if (-not $env:GITHUB_ACTIONS) { throw 'Only for the test machines of GitHub' }
$Out = (New-Item -ItemType Directory -Force $Out).FullName; $work = (New-Item -ItemType Directory -Force "$env:RUNNER_TEMP\pilldock").FullName; $log = "$Out\summary.txt"
function Say($t) { Write-Host $t; Add-Content $log $t }
Add-Type -ReferencedAssemblies System.Drawing -TypeDefinition @'
using System; using System.Runtime.InteropServices;
public static class Screen9 {
 [StructLayout(LayoutKind.Sequential, CharSet=CharSet.Unicode)] public struct MODE { [MarshalAs(UnmanagedType.ByValTStr, SizeConst=32)] public string Name; public short Spec, Driver, Size, Extra; public int Fields, X, Y, Turn, Fixed; public short Color, Duplex, YRes, TT, Collate; [MarshalAs(UnmanagedType.ByValTStr, SizeConst=32)] public string Form; public short Log; public int Bits, W, H, Flags, Hz, a, b, c, d, e, f, g, h; }
 [DllImport("user32.dll", CharSet=CharSet.Unicode)] static extern bool EnumDisplaySettings(string d, int n, ref MODE m);
 [DllImport("user32.dll", CharSet=CharSet.Unicode)] static extern int ChangeDisplaySettings(ref MODE m, int f);
 [DllImport("user32.dll")] static extern bool SetProcessDPIAware();
 [DllImport("user32.dll")] static extern int GetSystemMetrics(int i);
 [DllImport("user32.dll")] static extern bool SetCursorPos(int x, int y);
 public static string Set(int w, int h) { SetProcessDPIAware(); var m = new MODE(); m.Size = (short)Marshal.SizeOf(typeof(MODE)); string all = ""; bool have = false; for (int i = 0; EnumDisplaySettings(null, i, ref m); i++) { all += m.W + "x" + m.H + " "; if (m.W == w && m.H == h && m.Bits == 32) { have = true; break; } } int r = have ? ChangeDisplaySettings(ref m, 0) : -9; return "resolution " + r + ", now " + GetSystemMetrics(0) + "x" + GetSystemMetrics(1); }
 [DllImport("user32.dll", CharSet=CharSet.Unicode)] static extern IntPtr FindWindow(string c, string t);
 [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h, int a, out int v, int s);
 [DllImport("user32.dll")] static extern void keybd_event(byte v, byte s, uint f, UIntPtr e);
 static bool Open(string n) { var h = FindWindow("Windows.UI.Core.CoreWindow", n); int v = 1; if (h != IntPtr.Zero) DwmGetWindowAttribute(h, 14, out v, 4); return h != IntPtr.Zero && v == 0; }
 public static string Quiet() { string was = ""; for (int i = 0; i < 6 && (Open("Start") || Open("Search")); i++) { was += Open("Start") ? "Start " : "Search "; keybd_event(0x1B, 0, 0, UIntPtr.Zero); keybd_event(0x1B, 0, 2, UIntPtr.Zero); System.Threading.Thread.Sleep(900); } return was; }
 public static void Point(int x, int y) { SetCursorPos(x, y); }
 [StructLayout(LayoutKind.Sequential)] struct R { public int l, t, r, b; } [DllImport("user32.dll")] static extern bool SystemParametersInfo(int a, int b, out R r, int f);
 public static int Free() { R r; SystemParametersInfo(0x30, 0, out r, 0); return r.b; } // where the space for windows ends
 public static void Shot(string file) { using (var b = new System.Drawing.Bitmap(GetSystemMetrics(0), GetSystemMetrics(1))) { using (var g = System.Drawing.Graphics.FromImage(b)) g.CopyFromScreen(0, 0, 0, 0, b.Size); b.Save(file); } }
}
'@
$v = Get-ItemProperty 'HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion'; Say "$($v.ProductName) $($v.CurrentBuild).$($v.UBR), $([Runtime.InteropServices.RuntimeInformation]::OSArchitecture), session $((Get-Process -Id $PID).SessionId), explorer: $((Get-Process explorer -ErrorAction SilentlyContinue).Count)"
Say (Get-CimInstance Win32_VideoController | ForEach-Object { "graphics $($_.Name)" })
Say ([Screen9]::Set(1920, 1080))
$look = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize'; Say "transparency was $((Get-ItemProperty $look -ErrorAction SilentlyContinue).EnableTransparency)"; New-Item -Force $look -ErrorAction SilentlyContinue | Out-Null; Set-ItemProperty $look EnableTransparency 1 -Type DWord
$env:TEMP = $env:TMP = (New-Item -ItemType Directory -Force "$work\temp").FullName; $env:PILLDOCK_TEST_BARE = '1' # one drive for everything, as on a normal PC
# Windows' first-run questions would cover the whole screen. They are closed, not answered.
$oobe = Get-Process WWAHost, UserOOBEBroker, CloudExperienceHostBroker -ErrorAction SilentlyContinue; if ($oobe) { Say "closing first-run screens: $(($oobe | ForEach-Object Name) -join ', ')"; New-Item -Force 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\OOBE' | Out-Null; Set-ItemProperty 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\OOBE' DisablePrivacyExperience 1 -Type DWord; $oobe | Stop-Process -Force -ErrorAction SilentlyContinue; Start-Sleep 3; Get-Process explorer | Stop-Process -Force; Start-Sleep 8 }
if (-not (Get-Process explorer -ErrorAction SilentlyContinue)) { Start-Process explorer; Start-Sleep 8 }
[Screen9]::Point(960, 500); Start-Sleep 2; [Screen9]::Shot("$Out\desktop.png")

# The symbols PillDock uses have to be in the older symbol font as well.
Add-Type -AssemblyName PresentationCore; $font = New-Object Windows.Media.GlyphTypeface (New-Object Uri 'C:\Windows\Fonts\segmdl2.ttf'); $missing = @{}
Get-ChildItem -Recurse -Include *.cs, *.xaml | ForEach-Object { foreach ($m in [regex]::Matches([IO.File]::ReadAllText($_.FullName), '(?:\\u|&#x)([Ee][0-9A-Fa-f]{3}|[Ff][0-8][0-9A-Fa-f]{2})')) { $c = [Convert]::ToInt32($m.Groups[1].Value, 16); if ($c -ge 0xE700 -and -not $font.CharacterToGlyphMap.ContainsKey($c)) { $missing[$m.Groups[1].Value] = $_.Name } } }
Say "symbols missing in MDL2 $($font.Version): $(($missing.Keys | Sort-Object | ForEach-Object { "$_ ($($missing[$_]))" }) -join ', ')"; Say "tar: $(tar --version)"

function Fresh($name, $settings) { $d = "$work\$name"; New-Item -ItemType Directory -Force $d | Out-Null; Copy-Item $Exe "$d\PillDock.exe" -Force; Set-Content "$d\settings.json" $settings; $d }
function Suite($name, $max) {
  [void][Screen9]::Quiet(); Get-Process PillDock, wsl, wslhost -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue # left open by the suite before
  $d = Fresh $name '{"AutoUpdate":false,"FilesSeen":true,"TermsAccepted":99}'; $o = "$Out\$name"; New-Item -ItemType Directory -Force $o | Out-Null
  $env:PILLDOCK_SELFTEST = $o; $env:PILLDOCK_TEST_MODE = $name; $env:PILLDOCK_TEST_SCALE = '1'; $env:PILLDOCK_TEST_TONE = '0'; $t = Get-Date
  $p = Start-Process "$d\PillDock.exe" -ArgumentList '--quiet' -PassThru; $done = $p.WaitForExit($max * 1000); if (-not $done) { [Screen9]::Shot("$o\stuck.png"); Stop-Process -Id $p.Id -Force }
  Get-ChildItem Env:PILLDOCK_* | Where-Object Name -ne PILLDOCK_TEST_BARE | Remove-Item; Copy-Item "$d\error.log" $o -ErrorAction SilentlyContinue
  $r = Get-Content "$o\report.txt" -ErrorAction SilentlyContinue; Say ("`n== {0}: {1} in {2:0} s, exit {3}" -f $name, $(if ($r) { $r[-1] } elseif ($done) { 'NO REPORT' } else { 'TIMEOUT' }), ((Get-Date) - $t).TotalSeconds, $(if ($done) { '0x{0:X}' -f $p.ExitCode })); $r | Where-Object { $_ -match '^FAIL|^info|^skip' } | ForEach-Object { Say "   $_" }
  if (Test-Path "$d\error.log") { Get-Content "$d\error.log" | Where-Object { $_ -notmatch '^\s+at ' } | Select-Object -First 12 | ForEach-Object { Say "   log: $_" } }
  Start-Sleep 2
}
function Look($name, $settings, $seconds = 12) {
  $d = Fresh $name $settings; $p = Start-Process "$d\PillDock.exe" -ArgumentList '--quiet' -PassThru; Start-Sleep $seconds; [Screen9]::Shot("$Out\$name.png"); $alive = -not $p.HasExited
  $m = if ($alive) { $p.Refresh(); '{0:0} MB' -f ($p.PrivateMemorySize64 / 1MB) }; $e = [Threading.EventWaitHandle]::new($false, 'ManualReset', 'PillDock.Exit'); $e.Set() | Out-Null; $ended = $p.WaitForExit(15000); $e.Dispose(); if (-not $ended) { Stop-Process -Id $p.Id -Force }
  Say "`n== look ${name}: running $alive, private $m, ended by itself $ended"; if (Test-Path "$d\error.log") { Get-Content "$d\error.log" | Select-Object -First 25 | ForEach-Object { Say "   log: $_" } }; Copy-Item "$d\taskbar\look.log" "$Out\$name-look.log" -ErrorAction SilentlyContinue; Start-Sleep 3
}
# PillDock Files, with a few files and a 7z archive, which only Windows 11 can read.
function Files {
  $f = (New-Item -ItemType Directory -Force "$work\Sample folder").FullName; 'Trip plan', 'Budget', 'Reading list' | ForEach-Object { Set-Content "$f\$_.txt" "Some words about $_" }; New-Item -ItemType Directory -Force "$f\Photos" | Out-Null; Copy-Item docs\images\*.png "$f\Photos"; Compress-Archive "$f\*.txt" "$f\Texts.zip" -Force; if (Get-Command 7z -ErrorAction SilentlyContinue) { 7z a "$f\Texts.7z" "$f\*.txt" | Out-Null }
  $d = Fresh 'files' "{$stay}"; foreach ($x in @(('files', $f), ('files-pictures', "$f\Photos"), ('files-zip', "$f\Texts.zip"), ('files-7z', "$f\Texts.7z"))) { $p = Start-Process "$d\PillDock.exe" -ArgumentList '--files', "`"$($x[1])`"" -PassThru; Start-Sleep 5; [Screen9]::Shot("$Out\$($x[0]).png"); $alive = -not $p.HasExited; if ($alive) { Stop-Process -Id $p.Id -Force }; Say "== $($x[0]): running $alive" ; Start-Sleep 1 }
  # Many starts, to catch what only goes wrong now and then.
  $bad = 0; for ($i = 0; $i -lt 12; $i++) { $p = Start-Process "$d\PillDock.exe" -ArgumentList '--files', "`"$f`"" -PassThru; Start-Sleep -Milliseconds (1200 + 250 * ($i % 4)); if ($p.HasExited) { $bad++ } else { Stop-Process -Id $p.Id -Force; $p.WaitForExit() } }; Say "== files, 12 more starts: $bad ended early"
  if (Test-Path "$d\error.log") { Get-Content "$d\error.log" | Select-Object -First 40 | ForEach-Object { Say "   log: $_" } }
}
# The version for Intel and AMD, on an ARM PC, with an update on offer that also has the ARM version.
function Changeover {
  $new = (Resolve-Path built\PillDock-arm64.exe).Path; $v = [Version](Get-Item $new).VersionInfo.FileVersion; $kinds = 'PillDock.exe', 'PillDock-arm64.exe'
  $json = @{ tag_name = 'v' + $v.ToString(3); body = 'Test'; assets = @($kinds | ForEach-Object { $x = (Resolve-Path "built\$_").Path; @{ name = $_; size = (Get-Item $x).Length; digest = 'sha256:' + (Get-FileHash $x).Hash.ToLower(); browser_download_url = "http://127.0.0.1:41874/$_" } }) } | ConvertTo-Json -Depth 5
  $job = Start-Job -ArgumentList $json, (Resolve-Path built).Path { param($json, $built) $l = New-Object Net.HttpListener; $l.Prefixes.Add('http://127.0.0.1:41874/'); $l.Start(); while ($true) { $c = $l.GetContext(); $n = $c.Request.Url.AbsolutePath.Trim('/'); $b = if ($n -eq 'latest') { [Text.Encoding]::UTF8.GetBytes($json) } else { [IO.File]::ReadAllBytes("$built\$n") }; $c.Response.ContentLength64 = $b.Length; $c.Response.OutputStream.Write($b, 0, $b.Length); $c.Response.Close(); $n } }
  function Kind($f) { $s = [IO.File]::OpenRead($f); $b = New-Object byte[] 1024; [void]$s.Read($b, 0, 1024); $s.Close(); '{0:X4}' -f [BitConverter]::ToUInt16($b, [BitConverter]::ToInt32($b, 60) + 4) }
  Start-Sleep 3; $d = Fresh 'switch' '{"TermsAccepted":99,"FilesSeen":true,"DockAutoHide":false,"StatusAutoHide":false,"DockHeight":66}'; $e = "$d\PillDock.exe"; Say "`n== switch: before $(Kind $e)"; $env:PILLDOCK_TEST_FEED = 'http://127.0.0.1:41874/latest'; $t = Get-Date; Start-Process $e -ArgumentList '--quiet'
  while (((Get-Date) - $t).TotalSeconds -lt 100) { Start-Sleep 1; try { if ((Kind $e) -eq 'AA64') { break } } catch {} }; $came = ((Get-Date) - $t).TotalSeconds; Start-Sleep 25; $env:PILLDOCK_TEST_FEED = $null; [Screen9]::Shot("$Out\switched.png")
  Say ("   after {0:0} s: {1}, running {2}, settings kept {3}, left over: {4}" -f $came, (Kind $e), @(Get-Process PillDock -ErrorAction SilentlyContinue).Count, ((Get-Content "$d\settings.json" -Raw) -match '66'), ((Get-ChildItem $d -Filter 'PillDock.*' | ForEach-Object Name) -join ', ')); Say "   $(Get-Content "$d\update.json" -Raw)"; if (Test-Path "$d\error.log") { Get-Content "$d\error.log" | Select-Object -First 12 | ForEach-Object { Say "   log: $_" } }
  Get-Process PillDock -ErrorAction SilentlyContinue | Stop-Process -Force; Stop-Job $job; Receive-Job $job | ForEach-Object { Say "   asked for $_" }
}
# A dock that keeps its strip free, over a real program, and what is left of that when PillDock ends, one way or the other.
function Strip {
  $before = [Screen9]::Free(); foreach ($end in 'asked', 'killed') {
    $d = Fresh "strip-$end" "{$stay,`"DockHill`":true,`"DockHeight`":44,`"IconSize`":20}"; $n = Start-Process notepad -WindowStyle Maximized -PassThru; $p = Start-Process "$d\PillDock.exe" -ArgumentList '--quiet' -PassThru; Start-Sleep 9; $kept = [Screen9]::Free(); [Screen9]::Shot("$Out\strip-$end.png")
    if ($end -eq 'asked') { $e = [Threading.EventWaitHandle]::new($false, 'ManualReset', 'PillDock.Exit'); $e.Set() | Out-Null; [void]$p.WaitForExit(15000); $e.Dispose() } else { Stop-Process -Id $p.Id -Force }
    $t = Get-Date; while ([Screen9]::Free() -lt $before -and ((Get-Date) - $t).TotalSeconds -lt 12) { Start-Sleep -Milliseconds 200 }; Say ("== strip, {0}: {1} free before, {2} with the dock, {3} afterwards ({4:0.0} s)" -f $end, $before, $kept, [Screen9]::Free(), ((Get-Date) - $t).TotalSeconds); Start-Sleep 1; [Screen9]::Shot("$Out\strip-$end-after.png")
    if (Test-Path "$d\error.log") { Get-Content "$d\error.log" | Select-Object -First 12 | ForEach-Object { Say "   log: $_" } }; Get-Process notepad -ErrorAction SilentlyContinue | Stop-Process -Force; Start-Sleep 2
  }
}
# Whether the dock still notices the mouse while a program with administrator rights is in front, and what the version before did. PillDock itself runs
# without those rights here, as it does everywhere else.
function Above {
  Add-Type -TypeDefinition @'
using System; using System.Runtime.InteropServices;
public static class Lower {
 [StructLayout(LayoutKind.Sequential, CharSet=CharSet.Unicode)] struct SI { public int cb; public string a, b, c; public int x, y, w, h, cx, cy, f, flags; public short s, r; public IntPtr p, i, o, e; } [StructLayout(LayoutKind.Sequential)] struct PI { public IntPtr p, t; public int id, tid; }
 [DllImport("advapi32.dll")] static extern bool SaferCreateLevel(int scope, int level, int open, out IntPtr l, IntPtr r); [DllImport("advapi32.dll")] static extern bool SaferComputeTokenFromLevel(IntPtr l, IntPtr token, out IntPtr made, int f, IntPtr r);
 [DllImport("advapi32.dll", CharSet=CharSet.Unicode)] static extern bool ConvertStringSidToSid(string s, out IntPtr sid); [StructLayout(LayoutKind.Sequential)] struct LABEL { public IntPtr Sid; public int Attr; } [DllImport("advapi32.dll")] static extern bool SetTokenInformation(IntPtr t, int what, ref LABEL l, int size);
 [DllImport("advapi32.dll", CharSet=CharSet.Unicode, SetLastError=true)] static extern bool CreateProcessAsUser(IntPtr t, string app, string cmd, IntPtr a, IntPtr b, bool inherit, int flags, IntPtr env, string dir, ref SI si, out PI pi);
 public static int Start(string cmd, string dir) { IntPtr l, t, sid; SaferCreateLevel(2, 0x20000, 1, out l, IntPtr.Zero); SaferComputeTokenFromLevel(l, IntPtr.Zero, out t, 0, IntPtr.Zero); ConvertStringSidToSid("S-1-16-8192", out sid); var m = new LABEL { Sid = sid, Attr = 0x20 }; if (!SetTokenInformation(t, 25, ref m, Marshal.SizeOf(typeof(LABEL)) + 12)) throw new System.ComponentModel.Win32Exception(); var si = new SI(); si.cb = Marshal.SizeOf(typeof(SI)); PI pi; if (!CreateProcessAsUser(t, null, cmd, IntPtr.Zero, IntPtr.Zero, false, 0, IntPtr.Zero, dir, ref si, out pi)) throw new System.ComponentModel.Win32Exception(); return pi.id; }
 [DllImport("user32.dll")] static extern void mouse_event(uint f, int x, int y, int d, UIntPtr e); public static void Throw() { for (int i = 0; i < 60; i++) { mouse_event(1, 0, 30, 0, UIntPtr.Zero); System.Threading.Thread.Sleep(8); } }
 [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h); [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow(); [DllImport("user32.dll")] static extern int GetWindowThreadProcessId(IntPtr h, out int pid); [DllImport("user32.dll", CharSet=CharSet.Unicode)] static extern IntPtr FindWindow(string c, string t); public static bool Front() { return GetForegroundWindow() == FindWindow(null, "Front test"); } [StructLayout(LayoutKind.Sequential)] struct P { public int X, Y; } [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(P p); [DllImport("user32.dll")] static extern bool GetCursorPos(out P p); [DllImport("user32.dll", CharSet=CharSet.Unicode)] static extern int GetClassName(IntPtr h, System.Text.StringBuilder s, int n);
 public static string Under() { P p; GetCursorPos(out p); var h = WindowFromPoint(p); int id; GetWindowThreadProcessId(h, out id); var s = new System.Text.StringBuilder(200); GetClassName(h, s, 200); return p.X + "," + p.Y + " over " + s + " of " + System.Diagnostics.Process.GetProcessById(id).ProcessName; }
 public static void Bring() { mouse_event(1, 0, 0, 0, UIntPtr.Zero); SetForegroundWindow(FindWindow(null, "Front test")); }
}
'@
  function Differ($a, $b) { $x = [Drawing.Bitmap]::FromFile($a); $y = [Drawing.Bitmap]::FromFile($b); $n = 0; for ($i = 700; $i -lt 1220; $i += 4) { for ($j = 1010; $j -lt 1075; $j += 3) { if ($x.GetPixel($i, $j) -ne $y.GetPixel($i, $j)) { $n++ } } }; $x.Dispose(); $y.Dispose(); $n }
  Set-Content "$work\front.ps1" 'Add-Type -AssemblyName System.Windows.Forms; $f = New-Object Windows.Forms.Form; $f.Text = "Front test"; $f.WindowState = "Maximized"; [Windows.Forms.Application]::Run($f)'; $front = "powershell.exe -NoProfile -WindowStyle Hidden -ExecutionPolicy Bypass -File `"$work\front.ps1`""; icacls "$work\front.ps1" /grant 'Everyone:F' | Out-Null
  $last = "$work\before.exe"; Invoke-WebRequest 'https://github.com/Modi-Krish/PillDock/releases/download/v1.10.0/PillDock.exe' -OutFile $last -UseBasicParsing
  foreach ($which in 'before', 'now') { foreach ($rights in 'ordinary', 'administrator') {
    $d = Fresh "above-$which-$rights" '{"AutoUpdate":false,"FilesSeen":true,"TermsAccepted":99,"Magnify":true}'; if ($which -eq 'before') { Copy-Item $last "$d\PillDock.exe" -Force }; New-Item "$d\trace.on" -ItemType File -Force | Out-Null; icacls $d /grant 'Everyone:(OI)(CI)F' /t | Out-Null
    [Screen9]::Point(960, 400); $id = [Lower]::Start("`"$d\PillDock.exe`" --quiet", $d); Start-Sleep 10
    $n = if ($rights -eq 'administrator') { (Start-Process powershell -ArgumentList $front.Substring(15) -PassThru).Id } else { [Lower]::Start($front, $d) }; Start-Sleep 5; [Lower]::Bring(); Start-Sleep 1
    $a = "$Out\above-$which-$rights-1.png"; $b = "$Out\above-$which-$rights-2.png"; [Screen9]::Shot($a); [Lower]::Throw(); $under = [Lower]::Under(); Start-Sleep -Milliseconds 900; [Screen9]::Shot($b); $came = Differ $a $b; [Screen9]::Point(960, 400); Start-Sleep 7; $c = "$Out\above-$which-$rights-3.png"; [Screen9]::Shot($c); $left = Differ $a $c
    Say "== above, ${which}, $rights program in front ($([Lower]::Front())): $(if ($came -gt 200) { 'the dock comes' } else { 'NO DOCK' }) ($came), $(if ($left -lt 200) { 'and goes' } else { 'AND STAYS' }) ($left); the pointer is at $under"
    if (Test-Path "$d\trace.log") { Get-Content "$d\trace.log" | Select-Object -Last 16 | ForEach-Object { Say "   trace: $_" } }; if (Test-Path "$d\error.log") { Get-Content "$d\error.log" | Select-Object -First 6 | ForEach-Object { Say "   log: $_" } }
    $e = [Threading.EventWaitHandle]::new($false, 'ManualReset', 'PillDock.Exit'); $e.Set() | Out-Null; Start-Sleep 5; $e.Dispose(); Get-Process PillDock -ErrorAction SilentlyContinue | Stop-Process -Force; Stop-Process -Id $n -Force -ErrorAction SilentlyContinue; Start-Sleep 2
  } }
}
# A program that listens makes the firewall ask, in front of everything. Here nobody is there to answer.
Say "firewall asks: $((Get-NetFirewallProfile | ForEach-Object { "$($_.Name) $($_.NotifyOnListen)" }) -join ', ')"; Set-NetFirewallProfile -All -NotifyOnListen False
$stay = '"AutoUpdate":false,"FilesSeen":true,"TermsAccepted":99,"DockAutoHide":false,"StatusAutoHide":false'
if ($oobe) { Start-Sleep 20 }; Get-Process wsl, SystemPropertiesAdvanced, SystemPropertiesPerformance -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue # what this machine starts with Explorer
# The ARM machine keeps asking to install WSL, in front of everything.
if ((Get-CimInstance Win32_OperatingSystem).OSArchitecture -like '*ARM*') { $null = Start-Job { while ($true) { Get-Process wsl, WindowsTerminal -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue; Start-Sleep -Milliseconds 250 } } }
Say "open by itself: $([Screen9]::Quiet())"; (New-Object -ComObject Shell.Application).MinimizeAll(); Start-Sleep 1
if ($Part -eq 'a') {
  Look 'dock' "{$stay}" 12; [Screen9]::Shot("$Out\after-dock.png"); Look 'glass' "{$stay,`"DockEnabled`":false,`"TrimTaskbar`":true}" 14; [Screen9]::Shot("$Out\after-glass.png"); Look 'light' "{$stay,`"Theme`":`"Light`"}" 10; Files
  if ($Exe -notlike '*arm64*' -and (Get-CimInstance Win32_OperatingSystem).OSArchitecture -like '*ARM*') { try { Changeover } catch { Say "changeover: $_" } }
}
elseif ($Part -eq 'd') {
  foreach ($k in '', '\NonPackaged') { $r = "HKCU:\Software\Microsoft\Windows\CurrentVersion\CapabilityAccessManager\ConsentStore\userNotificationListener$k"; New-Item -Force $r | Out-Null; Set-ItemProperty $r Value Allow } # lets PillDock read this machine's notifications
  foreach ($s in 'slope', 'ceiling', 'popup', 'row') { Suite $s 200 }; Say "free after the tests: $([Screen9]::Free())"; Strip
}
elseif ($Part -eq 'f') { # one test again and again, with the version before and with this one, to tell a rare fault from a bad moment of the machine
  $now = $Exe; $last = "$work\before.exe"; Invoke-WebRequest 'https://github.com/Modi-Krish/PillDock/releases/download/v1.10.0/PillDock.exe' -OutFile $last -UseBasicParsing
  for ($i = 1; $i -le 10; $i++) { foreach ($w in 'before', 'now') { $script:Exe = if ($w -eq 'before') { $last } else { $now }; Say "-- round $i, $w"; Suite 'real' 60; Get-Content "$Out\real\report.txt" | Where-Object { $_ -like 'round*' } | ForEach-Object { Say "   $_" } } }
}
elseif ($Part -eq 'e') { $env:PILLDOCK_TEST_MOUSE = '1'; Suite 'care' 120; Suite 'edges' 200; Suite 'basic' 150; try { Above } catch { Say "above: $_" } }
elseif ($Part -eq 'b') { foreach ($s in 'looks', 'clicks', 'stress', 'extras', 'panels', 'launcher', 'real', 'phone') { Suite $s 150 } }
else { foreach ($s in 'taskbar', 'taskbar', 'taskbar', 'place', 'media', 'connect', 'keys', 'notes', 'peek', 'pages', 'news', 'typing') { Suite $s 150 } }
[Screen9]::Shot("$Out\end.png")
