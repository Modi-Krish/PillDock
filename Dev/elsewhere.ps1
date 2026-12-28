# Runs the self-tests on a machine that was made for this and is thrown away afterwards (see .github/workflows/elsewhere.yml). Not for a PC somebody uses:
# it changes the resolution and closes PillDock without asking.
param([string]$Exe, [string]$Out = 'out', [string]$Part = 'a')
if (-not $env:GITHUB_ACTIONS) { throw 'Only for the test machines of GitHub' }
$Out = (New-Item -ItemType Directory -Force $Out).FullName; $work = (New-Item -ItemType Directory -Force "$env:RUNNER_TEMP\pilldock").FullName; $log = "$Out\summary.txt"
function Say($t) { Write-Host $t; Add-Content $log $t }
Add-Type -ReferencedAssemblies System.Drawing.Common, System.Windows.Forms, System.Drawing.Primitives, System.Windows.Forms.Primitives -TypeDefinition @'
using System; using System.Runtime.InteropServices;
public static class Screen9 {
 [StructLayout(LayoutKind.Sequential, CharSet=CharSet.Unicode)] public struct MODE { [MarshalAs(UnmanagedType.ByValTStr, SizeConst=32)] public string Name; public short Spec, Driver, Size, Extra; public int Fields, X, Y, Turn, Fixed; public short Color, Duplex, YRes, TT, Collate; [MarshalAs(UnmanagedType.ByValTStr, SizeConst=32)] public string Form; public short Log; public int Bits, W, H, Flags, Hz, a, b, c, d, e, f, g, h; }
 [DllImport("user32.dll", CharSet=CharSet.Unicode)] static extern bool EnumDisplaySettings(string d, int n, ref MODE m);
 [DllImport("user32.dll", CharSet=CharSet.Unicode)] static extern int ChangeDisplaySettings(ref MODE m, int f);
 [DllImport("user32.dll")] static extern bool SetProcessDPIAware();
 [DllImport("user32.dll")] static extern int GetSystemMetrics(int i);
 [DllImport("user32.dll")] static extern bool SetCursorPos(int x, int y);
 public static string Set(int w, int h) { SetProcessDPIAware(); var m = new MODE(); m.Size = (short)Marshal.SizeOf(typeof(MODE)); string all = ""; bool have = false; for (int i = 0; EnumDisplaySettings(null, i, ref m); i++) { all += m.W + "x" + m.H + " "; if (m.W == w && m.H == h && m.Bits == 32) { have = true; break; } } int r = have ? ChangeDisplaySettings(ref m, 0) : -9; return "resolution " + r + ", now " + GetSystemMetrics(0) + "x" + GetSystemMetrics(1); }
 public static void Point(int x, int y) { SetCursorPos(x, y); }
 public static void Shot(string file) { using (var b = new System.Drawing.Bitmap(GetSystemMetrics(0), GetSystemMetrics(1))) { using (var g = System.Drawing.Graphics.FromImage(b)) g.CopyFromScreen(0, 0, 0, 0, b.Size); b.Save(file); } }
}
'@
$v = Get-ItemProperty 'HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion'; Say "$($v.ProductName) $($v.CurrentBuild).$($v.UBR), $([Runtime.InteropServices.RuntimeInformation]::OSArchitecture), session $((Get-Process -Id $PID).SessionId), explorer: $((Get-Process explorer -ErrorAction SilentlyContinue).Count)"
Say (Get-CimInstance Win32_VideoController | ForEach-Object { "graphics $($_.Name)" })
Say ([Screen9]::Set(1920, 1080))
$look = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize'; Say "transparency was $((Get-ItemProperty $look -ErrorAction SilentlyContinue).EnableTransparency)"; New-Item -Force $look -ErrorAction SilentlyContinue | Out-Null; Set-ItemProperty $look EnableTransparency 1 -Type DWord
if (-not (Get-Process explorer -ErrorAction SilentlyContinue)) { Start-Process explorer; Start-Sleep 8 }
[Screen9]::Point(960, 500); Start-Sleep 2; [Screen9]::Shot("$Out\desktop.png")

# The symbols PillDock uses have to be in the older symbol font as well.
Add-Type -AssemblyName PresentationCore; $font = New-Object Windows.Media.GlyphTypeface (New-Object Uri 'C:\Windows\Fonts\segmdl2.ttf'); $missing = @{}
Get-ChildItem -Recurse -Include *.cs, *.xaml | ForEach-Object { foreach ($m in [regex]::Matches([IO.File]::ReadAllText($_.FullName), '(?:\\u|&#x)([Ee][0-9A-Fa-f]{3}|[Ff][0-8][0-9A-Fa-f]{2})')) { $c = [Convert]::ToInt32($m.Groups[1].Value, 16); if ($c -ge 0xE700 -and -not $font.CharacterToGlyphMap.ContainsKey($c)) { $missing[$m.Groups[1].Value] = $_.Name } } }
Say "symbols missing in MDL2 $($font.Version): $(($missing.Keys | Sort-Object | ForEach-Object { "$_ ($($missing[$_]))" }) -join ', ')"; Say "tar: $(tar --version)"

function Fresh($name, $settings) { $d = "$work\$name"; New-Item -ItemType Directory -Force $d | Out-Null; Copy-Item $Exe "$d\PillDock.exe" -Force; Set-Content "$d\settings.json" $settings; $d }
function Suite($name, $max) {
  $d = Fresh $name '{"AutoUpdate":false,"FilesSeen":true,"TermsAccepted":3}'; $o = "$Out\$name"; New-Item -ItemType Directory -Force $o | Out-Null
  $env:PILLDOCK_SELFTEST = $o; $env:PILLDOCK_TEST_MODE = $name; $env:PILLDOCK_TEST_SCALE = '1'; $env:PILLDOCK_TEST_TONE = '0'; $t = Get-Date
  $p = Start-Process "$d\PillDock.exe" -ArgumentList '--quiet' -PassThru; $done = $p.WaitForExit($max * 1000); if (-not $done) { [Screen9]::Shot("$o\stuck.png"); Stop-Process -Id $p.Id -Force }
  Get-ChildItem Env:PILLDOCK_* | Remove-Item; Copy-Item "$d\error.log" $o -ErrorAction SilentlyContinue
  $r = Get-Content "$o\report.txt" -ErrorAction SilentlyContinue; Say ("`n== {0}: {1} in {2:0} s, exit {3}" -f $name, $(if ($r) { $r[-1] } elseif ($done) { 'NO REPORT' } else { 'TIMEOUT' }), ((Get-Date) - $t).TotalSeconds, $(if ($done) { '0x{0:X}' -f $p.ExitCode })); $r | Where-Object { $_ -match '^FAIL|^info' } | ForEach-Object { Say "   $_" }
  if (Test-Path "$d\error.log") { Get-Content "$d\error.log" | Select-Object -First 25 | ForEach-Object { Say "   log: $_" } }
  Start-Sleep 2
}
function Look($name, $settings, $seconds = 12) {
  $d = Fresh $name $settings; $p = Start-Process "$d\PillDock.exe" -ArgumentList '--quiet' -PassThru; Start-Sleep $seconds; [Screen9]::Shot("$Out\$name.png"); $alive = -not $p.HasExited
  $m = if ($alive) { $p.Refresh(); '{0:0} MB' -f ($p.PrivateMemorySize64 / 1MB) }; $e = [Threading.EventWaitHandle]::new($false, 'ManualReset', 'PillDock.Exit'); $e.Set() | Out-Null; $ended = $p.WaitForExit(15000); $e.Dispose(); if (-not $ended) { Stop-Process -Id $p.Id -Force }
  Say "`n== look ${name}: running $alive, private $m, ended by itself $ended"; if (Test-Path "$d\error.log") { Get-Content "$d\error.log" | Select-Object -First 25 | ForEach-Object { Say "   log: $_" } }; Copy-Item "$d\taskbar\look.log" "$Out\$name-look.log" -ErrorAction SilentlyContinue; Start-Sleep 3
}
$stay = '"AutoUpdate":false,"FilesSeen":true,"TermsAccepted":3,"DockAutoHide":false,"StatusAutoHide":false'
if ($Part -eq 'a') { Look 'dock' "{$stay}" 14; [Screen9]::Shot("$Out\after-dock.png"); Look 'glass' "{$stay,`"DockEnabled`":false,`"TrimTaskbar`":true}" 16; [Screen9]::Shot("$Out\after-glass.png"); foreach ($s in 'looks', 'clicks', 'stress', 'extras', 'panels') { Suite $s 150 } }
else { foreach ($s in 'launcher', 'real', 'taskbar', 'place', 'media', 'connect', 'keys', 'notes', 'peek', 'pages', 'news', 'typing') { Suite $s 150 } }
[Screen9]::Shot("$Out\end.png")
