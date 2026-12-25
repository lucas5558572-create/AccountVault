param()
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName UIAutomationClient
Add-Type -AssemblyName UIAutomationTypes
Add-Type -TypeDefinition @"
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
public static class Win32Enum {
    public delegate bool EnumProc(IntPtr hwnd, IntPtr lParam);
    [DllImport("user32.dll")] public static extern bool EnumWindows(EnumProc callback, IntPtr lParam);
    [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
    [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr hwnd);
    public static IntPtr[] GetVisibleWindows(int pid) {
        List<IntPtr> list = new List<IntPtr>();
        EnumWindows(delegate(IntPtr hwnd, IntPtr lParam) {
            uint owner;
            GetWindowThreadProcessId(hwnd, out owner);
            if ((int)owner == pid && IsWindowVisible(hwnd)) list.Add(hwnd);
            return true;
        }, IntPtr.Zero);
        return list.ToArray();
    }
}
"@
$AE = [System.Windows.Automation.AutomationElement]
$TS = [System.Windows.Automation.TreeScope]
$CT = [System.Windows.Automation.ControlType]
function U([string]$s) { return [regex]::Unescape($s) }
function Ascii([string]$s) {
    $b = New-Object System.Text.StringBuilder
    foreach ($ch in $s.ToCharArray()) {
        if ([int]$ch -lt 128) { [void]$b.Append($ch) }
        else { [void]$b.AppendFormat('\u{0:x4}', [int]$ch) }
    }
    return $b.ToString()
}
function Get-AppWindows([int]$id) {
    $r = @()
    foreach ($h in [Win32Enum]::GetVisibleWindows($id)) {
        try {
            $e = $AE::FromHandle($h)
            if ($e -ne $null -and $e.Current.ControlType -eq $CT::Window) { $r += $e }
        } catch { }
    }
    return $r
}
function Wait-AppWindows([int]$id, [int]$seconds) {
    $sw = [System.Diagnostics.Stopwatch]::StartNew()
    while ($sw.Elapsed.TotalSeconds -lt $seconds) {
        $w = @(Get-AppWindows $id)
        if ($w.Count -gt 0) { return $w }
        Start-Sleep -Milliseconds 250
    }
    return @()
}
function Get-Descendants($root) {
    return $root.FindAll($TS::Descendants, [System.Windows.Automation.Condition]::TrueCondition)
}
function Get-Named($root, $ctrlType) {
    $out = @()
    foreach ($e in (Get-Descendants $root)) {
        if ($e.Current.ControlType -eq $ctrlType) { $out += $e }
    }
    return $out
}
function Get-AllText($root) {
    $parts = @()
    foreach ($e in (Get-Descendants $root)) {
        if ($e.Current.ControlType -eq $CT::Text -and $e.Current.Name) { $parts += $e.Current.Name }
    }
    return ($parts -join "`n")
}
function Get-Value($edit) {
    $vp = $edit.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern)
    return $vp.Current.Value
}

$root = Split-Path -Parent $PSScriptRoot
$exe = Join-Path $root 'dist\AccountVault.exe'
$art = Join-Path $root 'test-artifacts'
$data = Join-Path $art 'exe-data'
if (Test-Path -LiteralPath $data) { Remove-Item -LiteralPath $data -Recurse -Force }
[void](New-Item -ItemType Directory -Path $data -Force)
$env:ACCOUNTVAULT_DATA_DIR = $data
$settingsFile = Join-Path $data 'settings.json'
[System.IO.File]::WriteAllText($settingsFile, '{"AutoLockMinutes":5,"ClipboardClearSeconds":30,"CloseToTray":false}', (New-Object System.Text.UTF8Encoding($true)))

$password = 'ExeSmoke#Pass2026!'
$p = $null
try {
    $p = Start-Process -FilePath $exe -WorkingDirectory $root -PassThru
    $wins = @(Wait-AppWindows $p.Id 25)
    if ($wins.Count -eq 0) { throw 'Main window did not appear' }
    $win = $wins[0]
    "PASS main window appears: " + (Ascii $win.Current.Name) + " ; rect=" + $win.Current.BoundingRectangle
    if ($win.Current.Name -notlike 'AccountVault*') { throw 'Unexpected main window title' }

    $p2 = Start-Process -FilePath $exe -WorkingDirectory $root -PassThru
    if (-not $p2.WaitForExit(8000)) { try { $p2.Kill() } catch { }; throw 'Second instance did not exit' }
    "PASS second instance exits; exitcode=$($p2.ExitCode); firstAlive=$(-not $p.HasExited)"
    $p2.Dispose()
    if ($p.HasExited) { throw 'First instance exited when second launched' }
    Start-Sleep -Milliseconds 500

    $texts = Get-AllText $win
    Write-Output ("SETUP_TEXTS: " + (Ascii $texts))
    if ($texts -notmatch 'PBKDF2' -or $texts -notmatch '600,000') { throw 'Setup page text missing PBKDF2 / 600,000' }
    "PASS setup page indicates PBKDF2 600,000 iterations"

    $edits = @(Get-Named $win $CT::Edit | Where-Object { -not $_.Current.IsOffscreen })
    $buttons = @(Get-Named $win $CT::Button)
    if ($edits.Count -ne 2) { throw "Expected 2 Edit controls on setup page; got $($edits.Count)" }
    if (-not ($edits[0].Current.IsPassword -and $edits[1].Current.IsPassword)) { throw 'Setup edits are not both password boxes' }
    $edits[0].GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).SetValue($password)
    $edits[1].GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).SetValue($password)
    Start-Sleep -Milliseconds 250

    $create = $null
    foreach ($b in $buttons) {
        if ($b.Current.Name -like ('*' + (U '\u2192') + '*')) { $create = $b; break }
    }
    if ($null -eq $create) { throw 'Create vault button not found' }
    "PASS filled both password fields and found create button"
    $create.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()

    $dialog = $null
    $sw = [System.Diagnostics.Stopwatch]::StartNew()
    while ($sw.Elapsed.TotalSeconds -lt 90) {
        $ws = @(Get-AppWindows $p.Id)
        if ($ws.Count -gt 1) { $dialog = $ws[1]; break }
        if ($p.HasExited) { throw 'App exited while creating vault' }
        Start-Sleep -Milliseconds 250
    }
    if ($null -eq $dialog) { throw 'Recovery key dialog did not appear within 90 s' }
    "PASS recovery-key dialog appears after PBKDF2 derivation: " + (Ascii $dialog.Current.Name)

    $dialogEdits = @(Get-Named $dialog $CT::Edit)
    $recovery = $null
    foreach ($e in $dialogEdits) {
        $v = Get-Value $e
        if ($v.Length -eq 39) { $recovery = $v; break }
    }
    if ($null -eq $recovery) { throw 'Recovery code field (39 chars) not found' }
    if ($recovery -notmatch '^[0-9A-Z]{4}(-[0-9A-Z]{4}){7}$') { throw 'Recovery code format unexpected' }
    "PASS recovery code shown as 8x4 Crockford groups"

    $checkboxes = @(Get-Named $dialog $CT::CheckBox)
    if ($checkboxes.Count -lt 1) { throw 'Recovery acknowledgement checkbox not found' }
    $checkboxes[0].GetCurrentPattern([System.Windows.Automation.TogglePattern]::Pattern).Toggle()
    Start-Sleep -Milliseconds 250

    $done = $null
    $sw.Restart()
    while ($sw.Elapsed.TotalSeconds -lt 6 -and $null -eq $done) {
        foreach ($b in (Get-Named $dialog $CT::Button)) {
            if ($b.Current.IsEnabled -and $b.Current.Name -match (U '\u5b8c\u6210')) { $done = $b; break }
        }
        if ($null -eq $done) { Start-Sleep -Milliseconds 150 }
    }
    if ($null -eq $done) { throw 'Enabled recovery acknowledgement button not found after toggling checkbox' }
    $done.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()

    $sw.Restart()
    $entered = $false
    while ($sw.Elapsed.TotalSeconds -lt 20) {
        $ws = @(Get-AppWindows $p.Id)
        if ($ws.Count -eq 1) {
            $allText = Get-AllText $ws[0]
            if ($allText -match (U '\u5df2\u89e3\u9501') -and $allText -match (U '\u8fd8\u6ca1\u6709\u8d26\u53f7')) { $entered = $true; $win = $ws[0]; break }
        }
        Start-Sleep -Milliseconds 300
    }
    if (-not $entered) { throw 'Vault view did not appear after acknowledging recovery key' }
    "PASS acknowledging recovery key enters unlocked vault view with empty-state"

    $vaultFile = Join-Path $data 'vault.avault'
    if (-not (Test-Path -LiteralPath $vaultFile)) { throw 'vault.avault missing after creation' }
    $vaultBytes = [System.IO.File]::ReadAllBytes($vaultFile)
    if ($vaultBytes.Length -lt 200) { throw 'vault.avault unexpectedly small' }
    $vaultText = [System.Text.Encoding]::UTF8.GetString($vaultBytes)
    if ($vaultText.Contains($password) -or $vaultText.Contains('ExeSmoke')) { throw 'Plaintext test password present in vault file' }
    "PASS encrypted vault file exists ($($vaultBytes.Length) bytes) and contains no plaintext test password"
    $si = [System.Text.Encoding]::UTF8.GetString($vaultBytes) | ConvertFrom-Json
    if ($si.Version -ne 1 -or $si.Iterations -ne 600000) { throw "Vault envelope metadata unexpected (Version=$($si.Version), Iterations=$($si.Iterations))" }
    "PASS envelope metadata Version=1 Iterations=600000"

    $logPath = Join-Path $data 'AccountVault.log'
    $logText = ''
    if (Test-Path -LiteralPath $logPath) { $logText = [System.IO.File]::ReadAllText($logPath) }
    if ($logText -match '\[ERROR\]') { throw 'Error entries exist in application log' }
    "PASS application log has no ERROR entries after creation"

    $wp = $win.GetCurrentPattern([System.Windows.Automation.WindowPattern]::Pattern)
    $wp.Close()
    if (-not $p.WaitForExit(15000)) { throw 'App did not exit after closing window with CloseToTray=false' }
    "PASS clean exit with CloseToTray=false; exitcode=$($p.ExitCode)"
    if ($p.ExitCode -ne 0) { throw 'Non-zero exit code' }

    $logText = [System.IO.File]::ReadAllText($logPath)
    if ($logText -notmatch (U '\u5e94\u7528\u9000\u51fa')) { throw 'Application exit was not logged' }
    if ($logText -match '\[ERROR\]') { throw 'Error entries exist in application log after exit' }
    "PASS exit logged and no ERROR entries"
    "EXE SMOKE RESULT: PASS"
}
catch {
    Write-Output ("EXE SMOKE RESULT: FAIL - " + $_.Exception.Message)
    try { Write-Output ("AT: " + $_.ScriptStackTrace) } catch { }
    if ($p -ne $null) {
        try {
            $ws = @(Get-AppWindows $p.Id)
            foreach ($w in $ws) {
                Write-Output ("WINDOW: " + (Ascii $w.Current.Name))
                foreach ($e in (Get-Descendants $w)) {
                    if ($e.Current.ControlType -eq $CT::Button -or $e.Current.ControlType -eq $CT::Edit -or $e.Current.ControlType -eq $CT::CheckBox) {
                        Write-Output ("  " + $e.Current.ControlType.ProgrammaticName + " name=" + (Ascii $e.Current.Name) + " enabled=" + $e.Current.IsEnabled)
                    }
                }
            }
        } catch { }
        try { Write-Output ("PROCESS exited=" + $p.HasExited) } catch { }
        try { if (Test-Path -LiteralPath (Join-Path $data 'AccountVault.log')) { Write-Output 'LOG TAIL:'; Get-Content -LiteralPath (Join-Path $data 'AccountVault.log') -Encoding UTF8 -Tail 20 | ForEach-Object { Write-Output (Ascii $_) } } } catch { }
    }
    exit 1
}
finally {
    if ($p -ne $null) {
        try { if (-not $p.HasExited) { $p.Kill(); $p.WaitForExit(5000) | Out-Null } } catch { }
        try { $p.Dispose() } catch { }
    }
}
