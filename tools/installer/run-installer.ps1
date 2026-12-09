# SPDX-FileCopyrightText: 2026 TrayKey contributors
# SPDX-License-Identifier: GPL-3.0-or-later
# With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

<#
.SYNOPSIS
    Runs TrayKey's setup and uninstaller the way a person does, safely, and photographs every page.

.DESCRIPTION
    The installer shares its AppId with whatever copy of the app is installed, so a plain run would replace that copy's shortcuts,
    uninstall entry and "Open with" keys. This harness makes that safe:

      - it refuses to start while TrayKey is running, and installs only into its own throwaway folder
        (<Out>\install, under TestResults), refusing any other destination;
      - before anything runs it exports every HKCU key the installer can touch and copies both shortcuts aside, and in a finally
        block (which also runs when it stops itself) puts them back, then compares a before and an after snapshot. Any
        difference fails the run and is printed;
      - it drives the wizard with window messages (no mouse, no keyboard), saves each new screen as a PNG with PrintWindow and
        its controls' texts beside it, and answers only the uninstaller's "remove it?" question: any other question stops the run;
      - it unticks the finished page's "start now" box and proves it (the box's pixels change) before pressing Finish, because
        a copy started from a build rewrites the person's Start-with-Windows entry. Any TrayKey process fails the run.

    Light and dark come from compiling with -Define WizardMode=... (tools/installer/compile-installer.ps1), never from changing
    Windows' settings. The windows pop up while it runs: the screen must be on and unlocked.

    Exit 0 only when every scenario ran, every guard held, no app started, and the restore diff is empty.

.EXAMPLE
    pwsh tools/installer/run-installer.ps1 -Language english,spanish -Scenario All
    pwsh tools/installer/run-installer.ps1 -Language english -Scenario ReadyOnly -ExtraArgs /NOSTYLE
#>
[CmdletBinding()]
param(
    # Default: the newest setup in TestResults/installer/build.
    [string]$Setup,
    [string[]]$Language = @('english', 'spanish'),
    [string[]]$Scenario = @('All'),
    # Only labels the pictures: light and dark come from how the setup was compiled.
    [ValidateSet('dynamic', 'light', 'dark')][string]$Mode = 'dynamic',
    [string]$Out,
    # /TASKS for the first-install run, and for the upgrade run when -UpgradeTasks is not given.
    [string]$Tasks = '',
    # An empty -UpgradeTasks '' still passes /TASKS="" (every box off); -NoUpgradeTasks passes no /TASKS at all, so the boxes open
    # showing what is installed, as for a person who just presses Next.
    [string]$UpgradeTasks,
    [switch]$NoUpgradeTasks,
    # The upgrade scenario starts from a silent install by -BaseSetup (default: -Setup) with -BaseArgs added, so an older installer, or one
    # that left a part out (/COMPONENTS="core"), can be updated by the current one.
    [string]$BaseSetup,
    [string]$BaseArgs = '',
    # Run the upgrade silently (no pages, no pictures), with /TASKS as -UpgradeTasks says: what a package manager's update does.
    [switch]$SilentUpgrade,
    # The uninstaller asks whether to keep the settings and the log: the harness answers Keep unless this is given.
    [switch]$DeleteSettings,
    # Appended to the visible runs' arguments, for example /NOSTYLE.
    [string]$ExtraArgs = '',
    [int]$TimeoutSeconds = 180
)

$ErrorActionPreference = 'Stop'
$root = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
$testResults = Join-Path $root 'TestResults'
$guid = '{0403C814-C8B1-46AE-9B8E-3B4D5387E83F}_is1'
$uninstallKey = "HKCU\Software\Microsoft\Windows\CurrentVersion\Uninstall\$guid"
$failures = [System.Collections.Generic.List[string]]::new()

function Add-Failure([string]$message) {
    Write-Warning $message
    $failures.Add($message)
}

# ---- Checks that run before anything is touched ------------------------------------------------------------------------------

$Language = @($Language | ForEach-Object { $_ -split ',' } | ForEach-Object { $_.Trim().ToLowerInvariant() } | Where-Object { $_ })
$Scenario = @($Scenario | ForEach-Object { $_ -split ',' } | ForEach-Object { $_.Trim() } | Where-Object { $_ })
foreach ($l in $Language) { if ($l -notin 'english', 'spanish') { throw "Unknown language '$l': english or spanish." } }
$known = 'Fresh', 'Upgrade', 'Uninstall', 'ReadyOnly', 'All'
foreach ($s in $Scenario) { if ($known -notcontains $s) { throw "Unknown scenario '$s': $($known -join ', ')." } }
if (-not $Language) { throw 'No language given.' }
$steps = @(if ($Scenario -contains 'All') { 'Fresh', 'Upgrade', 'Uninstall' } else { $known[0..3] | Where-Object { $Scenario -contains $_ } })
if (-not $steps) { throw 'No scenario given.' }
if ($NoUpgradeTasks -and $PSBoundParameters.ContainsKey('UpgradeTasks')) { throw '-NoUpgradeTasks and -UpgradeTasks together make no sense.' }
$upgradeTasksGiven = $PSBoundParameters.ContainsKey('UpgradeTasks')
if (-not $upgradeTasksGiven) { $UpgradeTasks = $Tasks }
$upgradeHasTasks = -not $NoUpgradeTasks -and ($upgradeTasksGiven -or $Tasks)

if (-not $Setup) {
    $Setup = Get-ChildItem (Join-Path $testResults 'installer\build') -Filter '*-setup.exe' -ErrorAction SilentlyContinue |
        Sort-Object LastWriteTime -Descending | Select-Object -First 1 -ExpandProperty FullName
    if (-not $Setup) { throw "No setup found: run 'pwsh tools/installer/compile-installer.ps1' first, or pass -Setup." }
}
if (-not (Test-Path -LiteralPath $Setup -PathType Leaf) -or [IO.Path]::GetExtension($Setup) -ne '.exe') {
    throw "-Setup '$Setup' is not an existing .exe file."
}
$Setup = (Resolve-Path -LiteralPath $Setup).Path
if ($BaseSetup) {
    if (-not (Test-Path -LiteralPath $BaseSetup -PathType Leaf) -or [IO.Path]::GetExtension($BaseSetup) -ne '.exe') { throw "-BaseSetup '$BaseSetup' is not an existing .exe file." }
    $BaseSetup = (Resolve-Path -LiteralPath $BaseSetup).Path
} else { $BaseSetup = $Setup }
$setupBase = [IO.Path]::GetFileNameWithoutExtension($Setup)

if (-not $Out) { $Out = Join-Path $testResults ('installer\' + (Get-Date -Format 'yyyyMMdd-HHmmss')) }
$Out = [IO.Path]::GetFullPath($Out)
if (-not $Out.StartsWith($testResults + '\', [StringComparison]::OrdinalIgnoreCase)) { throw "-Out must be inside $testResults." }

# The one folder this harness may install into, and the only one it may delete.
$throwaway = Join-Path $Out 'install'
$realInstall = Join-Path $env:LOCALAPPDATA 'Programs\TrayKey'
function Assert-Throwaway([string]$path) {
    $full = [IO.Path]::GetFullPath($path).TrimEnd('\')
    $expected = [IO.Path]::GetFullPath($throwaway).TrimEnd('\')
    if ($full -ne $expected -or
        -not $full.StartsWith($testResults + '\', [StringComparison]::OrdinalIgnoreCase) -or
        $full -eq [IO.Path]::GetFullPath($realInstall).TrimEnd('\') -or
        (Split-Path $full -Leaf) -ne 'install') {
        throw "Refusing '$path': the harness works only in its own throwaway folder ($throwaway)."
    }
}
Assert-Throwaway $throwaway

# A running app would be asked to close by Setup (CloseApplications), and the person's own copy must never be.
if (Get-Process -Name TrayKey -ErrorAction SilentlyContinue) {
    throw 'TrayKey is running: close it first (this harness will not close or start it).'
}

$ours = '^(TrayKey-.*setup|unins\d+|_unins|' + [regex]::Escape($setupBase) + ')(\.tmp)?$'
if (Get-Process | Where-Object { $_.ProcessName -match $ours }) { throw 'A setup or uninstaller process is already running: let it finish first.' }

# The extensions come from the script itself, so this list cannot drift from what the installer writes.
$iss = Join-Path $root 'installer\TrayKey.iss'
$extensions = @(Select-String -Path $iss -Pattern 'Software\\Classes\\(\.\w+)\\OpenWithProgids' |
    ForEach-Object { $_.Matches[0].Groups[1].Value } | Select-Object -Unique)
if ($extensions.Count -eq 0) { throw "No OpenWithProgids lines found in $iss." }

New-Item -ItemType Directory -Force $Out | Out-Null

# ---- What is saved, restored and compared -----------------------------------------------------------------------------------

$ownKeys = @($uninstallKey, 'HKCU\Software\Classes\TrayKey.AudioFile', 'HKCU\Software\Classes\Applications\TrayKey.exe')
$valueKeys = @(
    @{ Key = 'HKCU\Software\Microsoft\Windows\CurrentVersion\Run'; Value = 'TrayKey' },
    @{ Key = 'HKCU\Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run'; Value = 'TrayKey' }
) + @($extensions | ForEach-Object { @{ Key = "HKCU\Software\Classes\$_\OpenWithProgids"; Value = 'TrayKey.AudioFile' } })
$links = @(
    @{ Path = Join-Path $env:APPDATA 'Microsoft\Windows\Start Menu\Programs\TrayKey.lnk'; Name = 'startmenu.lnk' },
    @{ Path = Join-Path ([Environment]::GetFolderPath('Desktop')) 'TrayKey.lnk'; Name = 'desktop.lnk' }
)
$backup = Join-Path $Out 'backup'
# The settings and the log, which an uninstall may delete when asked: copied aside, put back by mirroring and compared by hash. If there is
# none on this machine the harness makes one with a marker file, so that the question is asked, and removes it again afterwards.
$settingsDir = Join-Path $env:LOCALAPPDATA 'TrayKey'
$settingsBackup = Join-Path $backup 'settings'
$settingsMarker = 'harness-marker.txt'
$settingsExisted = Test-Path -LiteralPath $settingsDir

function Test-Key([string]$key) {
    & reg.exe query $key *> $null
    return $LASTEXITCODE -eq 0
}

function Save-State {
    New-Item -ItemType Directory -Force $backup | Out-Null
    $absent = [System.Collections.Generic.List[string]]::new()
    $i = 0
    foreach ($key in ($ownKeys + @($valueKeys | ForEach-Object { $_.Key }))) {
        $i++
        if (Test-Key $key) {
            & reg.exe export $key (Join-Path $backup ('{0:D2}.reg' -f $i)) /y *> $null
            if ($LASTEXITCODE -ne 0) { throw "Could not export $key." }
        } else { $absent.Add($key) }
    }
    # An extension's own key may be absent too, and the installer would create it: remember it so the restore can remove it.
    foreach ($e in $extensions) { if (-not (Test-Key "HKCU\Software\Classes\$e")) { $absent.Add("HKCU\Software\Classes\$e") } }
    $absent | Set-Content (Join-Path $backup 'absent.txt')
    if ($settingsExisted) {
        Copy-Item -LiteralPath $settingsDir -Destination $settingsBackup -Recurse -Force
        $original = Get-SettingsLines $settingsDir
        $copy = Get-SettingsLines $settingsBackup
        if (Compare-Object $original $copy) { throw 'The copy of the settings folder differs from it: nothing was run.' }
    }
    Reset-Settings
    # Both links are called TrayKey.lnk: different names, or the second copy overwrites the first.
    foreach ($l in $links) { if (Test-Path -LiteralPath $l.Path) { Copy-Item -LiteralPath $l.Path (Join-Path $backup $l.Name) } }
}

function Get-SettingsLines([string]$folder) {
    if (-not (Test-Path -LiteralPath $folder)) { return @('settings: absent') }
    $files = @(Get-ChildItem -LiteralPath $folder -Recurse -File | Where-Object { $_.Name -ne $settingsMarker })
    if (-not $files) { return @('settings: absent') }
    @($files | ForEach-Object { '{0} {1}' -f $_.FullName.Substring($folder.Length), (Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256).Hash } | Sort-Object)
}

# Puts the settings folder back as it was at the start (or, when there was none, a folder with only a marker), so that an uninstall has
# something to ask about. Only ever touches %LOCALAPPDATA%\TrayKey.
function Reset-Settings {
    if ($settingsDir -ne (Join-Path $env:LOCALAPPDATA 'TrayKey')) { throw 'Refusing to touch any other folder than the settings folder.' }
    if ($settingsExisted) {
        & robocopy.exe $settingsBackup $settingsDir /MIR /NFL /NDL /NJH /NJS /NP *> $null
        if ($LASTEXITCODE -ge 8) { throw "Could not put the settings folder back (robocopy $LASTEXITCODE)." }
    } else {
        New-Item -ItemType Directory -Force $settingsDir | Out-Null
        Set-Content (Join-Path $settingsDir $settingsMarker) 'made by the installer harness; removed again by it'
    }
}

function Restore-State {
    $absent = @(if (Test-Path (Join-Path $backup 'absent.txt')) { Get-Content (Join-Path $backup 'absent.txt') })
    foreach ($key in $ownKeys) { & reg.exe delete $key /f *> $null }
    foreach ($v in $valueKeys) { & reg.exe delete $v.Key /v $v.Value /f *> $null }
    # Keys that were not there at the start go whole (an extension's own key included), deepest last.
    foreach ($key in $absent) { & reg.exe delete $key /f *> $null }
    foreach ($file in Get-ChildItem $backup -Filter *.reg) { & reg.exe import $file.FullName *> $null }
    if ($settingsExisted) { Reset-Settings }
    elseif ((Test-Path -LiteralPath $settingsDir) -and $settingsDir -eq (Join-Path $env:LOCALAPPDATA 'TrayKey')) {
        # Only the marker (or nothing) may be in a folder the harness made: anything else is the app's and is left for a person to look at.
        $others = @(Get-ChildItem -LiteralPath $settingsDir -Recurse -File | Where-Object { $_.Name -ne $settingsMarker })
        if (-not $others) { Remove-Item -LiteralPath $settingsDir -Recurse -Force }
    }
    foreach ($l in $links) {
        $saved = Join-Path $backup $l.Name
        if (Test-Path $saved) { Copy-Item $saved $l.Path -Force } else { Remove-Item -LiteralPath $l.Path -ErrorAction SilentlyContinue }
    }
}

function Get-Snapshot {
    $lines = [System.Collections.Generic.List[string]]::new()
    foreach ($key in ($ownKeys + @($valueKeys | ForEach-Object { $_.Key }))) {
        $lines.Add("[$key]")
        foreach ($line in (& reg.exe query $key /s 2>$null)) { if ($line) { $lines.Add($line) } }
    }
    foreach ($e in $extensions) {
        $lines.Add("[HKCU\Software\Classes\$e]")
        foreach ($line in (& reg.exe query "HKCU\Software\Classes\$e" 2>$null)) { if ($line) { $lines.Add($line) } }
    }
    foreach ($l in $links) {
        if (Test-Path -LiteralPath $l.Path) {
            $target = (New-Object -ComObject WScript.Shell).CreateShortcut($l.Path).TargetPath
            $hash = (Get-FileHash -LiteralPath $l.Path -Algorithm SHA256).Hash
            $lines.Add("$($l.Name) -> $target | $((Get-Item -LiteralPath $l.Path).Length) bytes | $hash")
        } else { $lines.Add("$($l.Name) (absent)") }
    }
    foreach ($line in (Get-SettingsLines $settingsDir)) { $lines.Add("settings $line") }
    # The installed copy's folder is never an install target here: its file count and size must not move.
    if (Test-Path $realInstall) {
        $files = @(Get-ChildItem $realInstall -Recurse -File -ErrorAction SilentlyContinue)
        $lines.Add("installed copy: $($files.Count) files, $(($files | Measure-Object Length -Sum).Sum) bytes")
    } else { $lines.Add('installed copy: absent') }
    return $lines
}

# ---- Driving the windows ------------------------------------------------------------------------------------------------------

$references = 'System.Drawing.Common', 'System.Drawing.Primitives', 'System.Runtime.InteropServices', 'System.Private.Windows.GdiPlus',
    'System.Private.Windows.Core', 'System.Collections'
Add-Type -ReferencedAssemblies $references -TypeDefinition @'
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Text;
public static class Win
{
    public delegate bool EnumProc(IntPtr hwnd, IntPtr lParam);
    [DllImport("user32.dll")] public static extern bool SetProcessDpiAwarenessContext(IntPtr value);
    [DllImport("user32.dll")] static extern bool PrintWindow(IntPtr hwnd, IntPtr hdc, uint flags);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr hwnd, out RECT rect);
    [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr hwnd, int attribute, out RECT rect, int size);
    [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc proc, IntPtr lParam);
    [DllImport("user32.dll")] static extern bool EnumChildWindows(IntPtr parent, EnumProc proc, IntPtr lParam);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr hwnd, StringBuilder text, int max);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr hwnd, StringBuilder text, int max);
    [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr hwnd);
    [DllImport("user32.dll")] public static extern bool IsWindowEnabled(IntPtr hwnd);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
    [DllImport("user32.dll")] public static extern IntPtr SendMessage(IntPtr hwnd, uint msg, IntPtr w, IntPtr l);
    [DllImport("user32.dll")] public static extern bool PostMessage(IntPtr hwnd, uint msg, IntPtr w, IntPtr l);
    [StructLayout(LayoutKind.Sequential)] public struct RECT { public int L, T, R, B; }
    public static string Text(IntPtr h) { var b = new StringBuilder(1024); GetWindowText(h, b, b.Capacity); return b.ToString(); }
    public static string Class(IntPtr h) { var b = new StringBuilder(256); GetClassName(h, b, b.Capacity); return b.ToString(); }
    public static uint Pid(IntPtr h) { uint p; GetWindowThreadProcessId(h, out p); return p; }
    public static int[] Rect(IntPtr h) { RECT r; GetWindowRect(h, out r); return new[] { r.L, r.T, r.R - r.L, r.B - r.T }; }
    public static List<IntPtr> TopWindows() { var l = new List<IntPtr>(); EnumWindows((h, p) => { l.Add(h); return true; }, IntPtr.Zero); return l; }
    public static List<IntPtr> Children(IntPtr parent)
    {
        var l = new List<IntPtr>();
        EnumChildWindows(parent, (h, p) => { l.Add(h); return true; }, IntPtr.Zero);
        return l;
    }
    static Bitmap Render(IntPtr hwnd, out RECT w)
    {
        GetWindowRect(hwnd, out w);
        var bitmap = new Bitmap(w.R - w.L, w.B - w.T, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(bitmap)) { IntPtr dc = g.GetHdc(); PrintWindow(hwnd, dc, 2); g.ReleaseHdc(dc); }
        return bitmap;
    }
    public static string Save(IntPtr hwnd, string path)
    {
        RECT w; RECT f;
        using (var bitmap = Render(hwnd, out w))
        {
            if (DwmGetWindowAttribute(hwnd, 9, out f, Marshal.SizeOf(typeof(RECT))) != 0) f = w;
            var crop = new Rectangle(f.L - w.L, f.T - w.T, f.R - f.L, f.B - f.T);
            using (var part = bitmap.Clone(crop, bitmap.PixelFormat)) part.Save(path, ImageFormat.Png);
        }
        return (f.R - f.L) + "x" + (f.B - f.T);
    }
    // The pixels of one child control as the window draws them, to see whether a click changed it.
    public static byte[] Region(IntPtr window, IntPtr child)
    {
        RECT w; RECT c; GetWindowRect(child, out c);
        using (var bitmap = Render(window, out w))
        {
            var rect = new Rectangle(c.L - w.L, c.T - w.T, c.R - c.L, c.B - c.T);
            var data = bitmap.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            var bytes = new byte[Math.Abs(data.Stride) * rect.Height];
            Marshal.Copy(data.Scan0, bytes, 0, bytes.Length);
            bitmap.UnlockBits(data);
            return bytes;
        }
    }
}
'@
[void][Win]::SetProcessDpiAwarenessContext([IntPtr]-4)
$BM_CLICK = 0x00F5

function Get-OurProcesses { @(Get-Process | Where-Object { $_.ProcessName -match $ours }) }

function Stop-Ours([string]$why) {
    Write-Warning $why
    Get-OurProcesses | Stop-Process -Force -ErrorAction SilentlyContinue
}

# Anything named TrayKey is a copy Setup started: this harness never has one running at the start, so none may exist later.
function Stop-StartedApp {
    $started = @(Get-Process -Name TrayKey -ErrorAction SilentlyContinue)
    foreach ($p in $started) { $p | Stop-Process -Force -ErrorAction SilentlyContinue }
    return $started.Count -gt 0
}

function Get-OurWindows {
    $byPid = @{}
    foreach ($p in (Get-OurProcesses)) { $byPid[[int]$p.Id] = $p.ProcessName }
    foreach ($h in [Win]::TopWindows()) {
        $windowPid = [int][Win]::Pid($h)
        if ($byPid.ContainsKey($windowPid) -and [Win]::IsWindowVisible($h)) {
            $r = [Win]::Rect($h)
            if ($r[2] -gt 100 -and $r[3] -gt 60) { [pscustomobject]@{ H = $h; Process = $byPid[$windowPid] } }
        }
    }
}

function Get-Controls($window) {
    foreach ($h in [Win]::Children($window)) {
        if ([Win]::IsWindowVisible($h)) {
            [pscustomobject]@{ H = $h; Class = [Win]::Class($h); Text = [Win]::Text($h); Enabled = [Win]::IsWindowEnabled($h) }
        }
    }
}

function Get-ButtonTexts($window) {
    @(Get-Controls $window | Where-Object { $_.Enabled -and $_.Class -match 'Button' } | ForEach-Object { $_.Text -replace '&', '' })
}

# Button texts carry an ampersand (&Next): matched without it. UI Automation has no Invoke pattern on Inno 7's styled buttons.
function Press($window, [string]$pattern) {
    $button = Get-Controls $window | Where-Object { $_.Enabled -and $_.Class -match 'Button' -and ($_.Text -replace '&', '') -match $pattern } |
        Select-Object -First 1
    if (-not $button) { return $false }
    [void][Win]::PostMessage($button.H, $BM_CLICK, [IntPtr]::Zero, [IntPtr]::Zero)
    return $true
}

function Save-Screen($window, [string]$prefix, [int]$n) {
    $base = Join-Path $Out ('{0}-{1:D2}' -f $prefix, $n)
    $size = [Win]::Save($window, "$base.png")
    $lines = @("window: $([Win]::Text($window)) ($([Win]::Class($window)), $size)")
    $lines += Get-Controls $window | Where-Object { $_.Text -or $_.Class -match 'List|Check|Combo|Edit|Memo|Bitmap|Image' } |
        ForEach-Object { '{0}: {1}{2}' -f $_.Class, ($_.Text -replace "`r?`n", ' / '), $(if (-not $_.Enabled) { ' (disabled)' } else { '' }) }
    $lines | Set-Content -Encoding utf8 "$base.txt"
    Write-Host ('  {0}  {1}  {2}' -f (Split-Path "$base.png" -Leaf), [Win]::Class($window), [Win]::Text($window))
}

# Unticks "Start now" on the finished page: a click in the middle of its first item, sent to the list. Proven by the pixels of the
# list changing, since the control reports no state. Returns $false when nothing changed (the caller then aborts before Finish).
function Clear-Launch($window) {
    $list = Get-Controls $window | Where-Object { $_.Class -match 'CheckListBox' } | Select-Object -First 1
    if (-not $list) { return $false }
    $before = [Security.Cryptography.SHA256]::HashData([Win]::Region($window, $list.H))
    $item = [int][Win]::SendMessage($list.H, 0x01A1, [IntPtr]::Zero, [IntPtr]::Zero)    # LB_GETITEMHEIGHT
    $point = [IntPtr](([int]($item / 2) -shl 16) -bor [int]($item / 2))
    [void][Win]::SendMessage($list.H, 0x0201, [IntPtr]1, $point)   # WM_LBUTTONDOWN
    [void][Win]::SendMessage($list.H, 0x0202, [IntPtr]::Zero, $point)   # WM_LBUTTONUP
    Start-Sleep -Milliseconds 500
    $after = [Security.Cryptography.SHA256]::HashData([Win]::Region($window, $list.H))
    return [Convert]::ToBase64String($before) -ne [Convert]::ToBase64String($after)
}

# Runs one visible setup or uninstaller to its end. Returns what happened; problems are also added to $failures.
function Invoke-Wizard {
    param([string]$Exe, [string]$Arguments, [string]$Prefix, [switch]$StopAtInstall, [string]$Label)
    $result = [pscustomobject]@{ Screens = 0; ExitCode = $null; Aborted = $false }
    $process = if ($Arguments) { Start-Process $Exe -ArgumentList $Arguments -PassThru } else { Start-Process $Exe -PassThru }
    $null = $process.Handle
    $deadline = (Get-Date).AddSeconds($TimeoutSeconds)
    $last = ''; $quietSince = $null; $finishSeen = $false; $cancelling = $false; $yesPressed = 0; $settingsAnswered = $false
    while ((Get-Date) -lt $deadline) {
        $windows = @(Get-OurWindows)
        if (-not $windows) {
            # Setup and the uninstaller hand over to a second process that shows its window late: at least 8 s of nothing ends the run.
            if ($process.HasExited -and -not (Get-OurProcesses)) {
                if (-not $quietSince) { $quietSince = Get-Date }
                if (((Get-Date) - $quietSince).TotalSeconds -gt 8) { break }
            } else { $quietSince = $null }
            Start-Sleep -Milliseconds 300; continue
        }
        $quietSince = $null
        # A question above the wizard is the one to act on.
        $pick = $windows | Sort-Object { [Win]::Class($_.H) -in 'TWizardForm', 'TUninstallProgressForm' } | Select-Object -First 1
        $window = $pick.H
        Start-Sleep -Milliseconds 900
        if (-not [Win]::IsWindowVisible($window)) { continue }
        $signature = (Get-Controls $window | ForEach-Object { "$($_.Class)=$($_.Text)=$($_.Enabled)" }) -join '|'
        if ($signature -ne $last) { $result.Screens++; Save-Screen $window $Prefix $result.Screens; $last = $signature }

        # Never install anywhere but the throwaway folder: the destination box must show it before anything is pressed.
        $path = Get-Controls $window | Where-Object { $_.Class -eq 'TNewPathEdit' } | Select-Object -First 1
        if ($path -and $path.Text -ne $throwaway) {
            Stop-Ours "$Label proposes '$($path.Text)', not '$throwaway': stopped before Next."
            $failures.Add("$Label proposed a destination other than the throwaway folder"); $result.Aborted = $true; break
        }
        $isUninstaller = $pick.Process -match '^(unins\d+|_unins)(\.tmp)?$'
        if ([Win]::Class($window) -eq 'TTaskDialogForm') {
            $buttons = @(Get-ButtonTexts $window)
            $hasYesNo = ($buttons -match '^(Yes|Sí)$') -and ($buttons -match '^No$')
            if ($isUninstaller -and $hasYesNo -and $yesPressed -eq 0) { [void](Press $window '^(Yes|Sí)$'); $yesPressed++; continue }
            if ($cancelling -and $hasYesNo) { [void](Press $window '^(Yes|Sí)$'); continue }
            if ($isUninstaller -and $buttons.Count -eq 1 -and $buttons[0] -match '^(OK|Aceptar)$') {
                [void](Press $window '^(OK|Aceptar)$'); continue
            }
            # The one other question the uninstaller asks: keep the settings or delete them. Keep unless the run was told otherwise.
            if ($isUninstaller -and ($buttons -match '^(Keep|Conservar)$') -and ($buttons -match '^(Delete|Borrar)$') -and -not $settingsAnswered) {
                [void](Press $window $(if ($DeleteSettings) { '^(Delete|Borrar)$' } else { '^(Keep|Conservar)$' })); $settingsAnswered = $true; continue
            }
            $words = (Get-Controls $window | ForEach-Object Text) -join ' '
            Stop-Ours "$Label met a question it does not answer: $words"
            $failures.Add("$Label met an unexpected question: $words"); $result.Aborted = $true; break
        }
        $buttons = @(Get-ButtonTexts $window)
        # The unstyled wizard (light, or no style) asks "Exit Setup?" in a plain message box: the one question that follows our own Cancel.
        if ($cancelling -and [Win]::Class($window) -eq '#32770' -and ($buttons -match '^(Yes|Sí)$') -and ($buttons -match '^No$')) {
            [void](Press $window '^(Yes|Sí)$'); continue
        }
        # The unstyled uninstaller asks and reports in plain message boxes: the same two answers as the styled one.
        if ($isUninstaller -and [Win]::Class($window) -eq '#32770') {
            if (($buttons -match '^(Yes|Sí)$') -and ($buttons -match '^No$') -and $yesPressed -eq 0) { [void](Press $window '^(Yes|Sí)$'); $yesPressed++; continue }
            if ($buttons.Count -eq 1 -and $buttons[0] -match '^(OK|Aceptar)$') { [void](Press $window '^(OK|Aceptar)$'); continue }
            if (($buttons -match '^(Keep|Conservar)$') -and ($buttons -match '^(Delete|Borrar)$') -and -not $settingsAnswered) {
                [void](Press $window $(if ($DeleteSettings) { '^(Delete|Borrar)$' } else { '^(Keep|Conservar)$' })); $settingsAnswered = $true; continue
            }
        }
        if ($StopAtInstall -and -not $cancelling -and ($buttons -match '^(Install|Instalar)$')) {
            [void](Press $window '^(Cancel|Cancelar)$'); $cancelling = $true; continue
        }
        if ($buttons -match '^(Finish|Finalizar)$') {
            if (-not $finishSeen) {
                $finishSeen = $true
                if (-not (Clear-Launch $window)) {
                    Stop-Ours "$Label could not untick 'start now' (the box did not change): stopped before Finish."
                    $failures.Add("$Label could not untick the finished page's start box"); $result.Aborted = $true; break
                }
                $result.Screens++; Save-Screen $window $Prefix $result.Screens
                continue
            }
            [void](Press $window '^(Finish|Finalizar)$')
            Start-Sleep -Milliseconds 900
            continue
        }
        if (-not $cancelling) { [void](Press $window '^(Next|Siguiente|Install|Instalar)$') }
        Start-Sleep -Milliseconds 300     # installing or uninstalling: nothing to press yet
    }
    if ((Get-Date) -ge $deadline) {
        Stop-Ours "$Label did not finish in $TimeoutSeconds s."
        $failures.Add("$Label timed out"); $result.Aborted = $true
    }
    # Setup exits after Finish; a process still there after the quiet period is stopped by the next line, not left behind.
    Get-OurProcesses | ForEach-Object { $_.WaitForExit(2000) | Out-Null }
    if ($process.HasExited) { $result.ExitCode = $process.ExitCode } else { $process.Kill() }
    # The proof that the finished page's box really was unticked: nothing may start in the seconds after Finish.
    $watch = (Get-Date).AddSeconds(5)
    while ((Get-Date) -lt $watch) {
        if (Stop-StartedApp) { $failures.Add("$Label started TrayKey"); Write-Warning 'TrayKey started and was stopped.'; break }
        Start-Sleep -Milliseconds 500
    }
    if ($result.Screens -eq 0) { $failures.Add("$Label showed no window") }
    return $result
}

function Remove-Throwaway {
    if (-not (Test-Path -LiteralPath $throwaway)) { return }
    Assert-Throwaway $throwaway
    Remove-Item -LiteralPath $throwaway -Recurse -Force -ErrorAction SilentlyContinue
}

# Silent setup, for a scenario run on its own that needs an install to start from (nothing is shown, nothing is launched).
function Install-Silent([string]$lang) {
    Assert-Throwaway $throwaway
    $extra = if ($BaseArgs) { " $BaseArgs" } else { '' }
    $p = Start-Process $BaseSetup -ArgumentList "/VERYSILENT /SUPPRESSMSGBOXES /NORESTART /LANG=$lang /DIR=`"$throwaway`"$extra" -PassThru -Wait
    if ($p.ExitCode -ne 0) { Add-Failure "The silent set-up before $lang's run failed (exit $($p.ExitCode))." }
}

# A scenario run on its own starts from an install made silently, as a first install would.
function Start-FromSilentInstall([string]$lang) {
    Remove-Throwaway
    & reg.exe delete $uninstallKey /f *> $null
    Install-Silent $lang
}

function Test-Installed { Test-Path (Join-Path $throwaway 'TrayKey.exe') }

function Test-UninstallEntry { Test-Key $uninstallKey }

function Save-Snapshot([string]$name) { Get-Snapshot | Set-Content (Join-Path $Out "state-$name.txt") }

function Invoke-Scenario([string]$lang, [string]$step) {
    $label = "$lang $step"
    $prefix = "$Mode-$lang-$($step.ToLowerInvariant())"
    Write-Host "== $label" -ForegroundColor Cyan
    $extra = if ($ExtraArgs) { " $ExtraArgs" } else { '' }
    $common = "/LANG=$lang /DIR=`"$throwaway`" /LOG=`"$(Join-Path $Out "$prefix.log")`""
    switch ($step) {
        { $_ -in 'Fresh', 'ReadyOnly' } {
            # A first install is simulated by removing the uninstall entry (restored at the end): otherwise Setup skips the folder page.
            Remove-Throwaway
            & reg.exe delete $uninstallKey /f *> $null
            $tasks = if ($Tasks) { " /TASKS=`"$Tasks`"" } else { '' }
            $r = Invoke-Wizard -Exe $Setup -Arguments "$common$tasks$extra" -Prefix $prefix -Label $label -StopAtInstall:($step -eq 'ReadyOnly')
            if ($step -eq 'Fresh') {
                if ($r.ExitCode -ne 0) { Add-Failure "${label}: Setup exited with $($r.ExitCode)." }
                if (-not (Test-Installed)) { Add-Failure "${label}: TrayKey.exe is not in the throwaway folder." }
                if (-not (Test-UninstallEntry)) { Add-Failure "${label}: no uninstall entry was written." }
            } else {
                if ($r.ExitCode -notin 0, 2, 5) { Add-Failure "${label}: Setup exited with $($r.ExitCode)." }
                if (Test-Installed) { Add-Failure "${label}: something was installed although Setup was cancelled." }
            }
        }
        'Upgrade' {
            if (-not (Test-Installed) -or -not (Test-UninstallEntry)) { Start-FromSilentInstall $lang }
            $tasks = if ($upgradeHasTasks) { " /TASKS=`"$UpgradeTasks`"" } else { '' }
            if ($SilentUpgrade) {
                $p = Start-Process $Setup -ArgumentList "/VERYSILENT /SUPPRESSMSGBOXES /NORESTART /LANG=$lang /DIR=`"$throwaway`"$tasks" -PassThru -Wait
                $r = [pscustomobject]@{ ExitCode = $p.ExitCode }
            } else {
                $r = Invoke-Wizard -Exe $Setup -Arguments "$common$tasks$extra" -Prefix $prefix -Label $label
            }
            if ($r.ExitCode -ne 0) { Add-Failure "${label}: Setup exited with $($r.ExitCode)." }
            if (-not (Test-Installed)) { Add-Failure "${label}: TrayKey.exe is not in the throwaway folder." }
        }
        'Uninstall' {
            if (-not (Test-Installed) -or -not (Test-UninstallEntry)) { Start-FromSilentInstall $lang }
            Reset-Settings
            $unins = Join-Path $throwaway 'unins000.exe'
            Assert-Throwaway (Split-Path $unins -Parent)
            if (-not (Test-Path $unins)) { Add-Failure "${label}: unins000.exe is missing."; return }
            $r = Invoke-Wizard -Exe $unins -Arguments '' -Prefix $prefix -Label $label
            if ($r.ExitCode -ne 0) { Add-Failure "${label}: the uninstaller exited with $($r.ExitCode)." }
            if (Test-Installed) { Add-Failure "${label}: TrayKey.exe is still in the throwaway folder." }
            if (Test-UninstallEntry) { Add-Failure "${label}: the uninstall entry is still there." }
            $kept = (Get-SettingsLines $settingsDir) -join "`n"
            $expected = if ($DeleteSettings) { 'settings: absent' } else { (Get-SettingsLines $settingsBackup) -join "`n" }
            if (-not $settingsExisted -and -not $DeleteSettings) { $expected = 'settings: absent' }
            if ($kept -ne $expected) { Add-Failure "${label}: the settings folder is not as $(if ($DeleteSettings) { 'Delete' } else { 'Keep' }) should leave it." }
            if (-not $DeleteSettings -and -not (Test-Path -LiteralPath $settingsDir)) { Add-Failure "${label}: Keep removed the settings folder." }
            if ($DeleteSettings -and (Test-Path -LiteralPath $settingsDir)) { Add-Failure "${label}: Delete left the settings folder." }
        }
    }
    Save-Snapshot $prefix
}

# ---- The run ------------------------------------------------------------------------------------------------------------------

Write-Host "Setup:  $Setup"
Write-Host "Output: $Out"
Write-Host "Folder: $throwaway (the only one used)"
Save-State
$before = Get-Snapshot
$before | Set-Content (Join-Path $Out 'snapshot-before.txt')
$diff = @()
try {
    foreach ($lang in $Language) {
        foreach ($step in $steps) { Invoke-Scenario $lang $step }
    }
} catch {
    Add-Failure "The run stopped: $($_.Exception.Message)"
} finally {
    Stop-Ours 'Cleaning up.' 3>$null
    [void](Stop-StartedApp)
    Restore-State
    Remove-Throwaway
    $after = Get-Snapshot
    $after | Set-Content (Join-Path $Out 'snapshot-after.txt')
    $diff = @(Compare-Object $before $after | ForEach-Object { '{0} {1}' -f $_.SideIndicator, $_.InputObject })
}

Write-Host ''
if ($diff.Count -gt 0) {
    Add-Failure 'The restored state differs from the saved one (< before, > after):'
    $diff | ForEach-Object { Write-Host "  $_" -ForegroundColor Red }
    Write-Host "The exports are in $backup; the harness does not try to repair the registry by hand." -ForegroundColor Red
}
$pictures = @(Get-ChildItem $Out -Filter '*.png').Count
Write-Host "$pictures pictures in $Out"
if ($failures.Count -gt 0) {
    Write-Host 'FAILED:' -ForegroundColor Red
    $failures | ForEach-Object { Write-Host "  $_" -ForegroundColor Red }
    exit 1
}
Write-Host 'OK: every scenario ran, no app started, and the registry and shortcuts are back as they were.' -ForegroundColor Green
exit 0
