# Middle Click Fix for Instant A804F mice (USB 30FA:1340). Run START.cmd for the menu.
param([ValidateSet('Menu', 'Status', 'Fix', 'Restore', 'Record')][string]$Action = 'Menu')
$ErrorActionPreference = 'Stop'
$backupDir = Join-Path $PSScriptRoot 'backups'
$codes = @{ 0x21 = 'Left click'; 0x22 = 'Middle click'; 0x23 = 'Right click'; 0x24 = 'Back'; 0x25 = 'Forward'; 0x27 = 'Show desktop (Win+D)'; 0x2D = 'Lock PC (Win+L)' }

function Say($text, $color = 'Green') { Write-Host "  $text" -ForegroundColor $color }
function Format-Bytes($b) { [BitConverter]::ToString($b).Replace('-', ' ') }
function Get-CodeName($c) { if ($codes.ContainsKey([int]$c)) { $codes[[int]$c] } else { 'Unknown' } }

function Open-Mouse {
    $all = @(Get-PnpDevice -PresentOnly | Where-Object InstanceId -match '^USB\\VID_30FA&PID_([0-9A-F]{4})\\')
    $found = @(Get-PnpDevice -PresentOnly | Where-Object InstanceId -match '^HID\\VID_30FA&PID_1340&MI_01&COL04\\')
    if ($found.Count -gt 1) { throw 'More than one matching mouse is plugged in. Unplug all but one.' }
    if ($found.Count -eq 0) {
        if ($all.Count) { throw "Found a related mouse ($($all[0].InstanceId.Split('\')[1])), but only VID_30FA&PID_1340 is supported. Nothing was sent to it." }
        throw 'No supported mouse found (USB ID 30FA:1340). Plug it in and try again.'
    }
    if (-not ('InstantMouse' -as [type])) { Add-Type -Path (Join-Path $PSScriptRoot 'src\InstantMouse.cs') }
    New-Object HidReports ('\\?\' + $found[0].InstanceId.Replace('\', '#') + '#{4d1e55b2-f16f-11cf-88cb-001111000030}')
}

function Show-Status($mouse) {
    $b = $mouse.Read([InstantMouse]::ButtonBlock)
    Say "Button memory : $(Format-Bytes $b)"
    if (-not [InstantMouse]::LooksLikeMouse($b)) { Say 'These settings are not laid out as expected, so this tool will not change them.' Yellow; return $null }
    Say ('Middle button : {0:X2} = {1}' -f $b[1], (Get-CodeName $b[1]))
    return , $b
}

function Save-Backup($mouse) {
    New-Item -ItemType Directory -Force $backupDir | Out-Null
    $file = Join-Path $backupDir ('mouse-' + (Get-Date -Format 'yyyyMMdd-HHmmss') + '.txt')
    $lines = @("Mouse 30FA:1340 settings backup, $(Get-Date -Format s)")
    foreach ($block in [InstantMouse]::Blocks) { $lines += 'Block {0:X2}  read 1: {1}' -f $block, (Format-Bytes $mouse.Read($block)) }
    $lines | Out-File $file -Encoding utf8
    Say "Backup saved  : backups\$(Split-Path $file -Leaf)"
}

# Middle button code from the newest backup that holds something other than a middle click.
function Get-OriginalCode {
    foreach ($f in Get-ChildItem $backupDir -Filter 'mouse-*.txt' -ErrorAction SilentlyContinue | Sort-Object Name -Descending) {
        foreach ($line in Get-Content $f.FullName) {
            if ($line -match '^Block 08\s+read 1: 21 (2[0-9A-F]) 23 ' -and $Matches[1] -ne '22') { return [Convert]::ToByte($Matches[1], 16) }
        }
    }
}

function Set-Middle($mouse, [byte]$code, $word) {
    Say ''
    Say ('Will change   : middle button to {0:X2} = {1}. Nothing else.' -f $code, (Get-CodeName $code))
    Say 'Risk          : there is no factory reset for this mouse. If a write fails badly it' Yellow
    Say '                could stop working properly. Keep it plugged in. Have a touchpad or' Yellow
    Say '                spare mouse ready.' Yellow
    if ((Read-Host "  Type $word to continue, or press Enter to cancel") -cne $word) { Say 'Cancelled. Nothing was written.'; return }
    Save-Backup $mouse
    switch ($mouse.SetMiddle($code)) {
        'Changed' { Say 'DONE. The mouse reports the new setting. Try the middle button now,'; Say 'then unplug the mouse, plug it back in and try again.' }
        'AlreadySet' { Say 'Already set. Nothing was written.' }
        'NotChanged' { Say 'The mouse kept its old settings, so nothing changed.' Yellow }
        'RolledBack' { Say 'The write went wrong. Your original settings were put back.' Yellow }
        'Damaged' { Say 'The write went wrong and the original could not be restored. Leave the mouse' Red; Say 'plugged in and open an issue with your newest file from the backups folder.' Red }
    }
}

function Invoke-Step($name) {
    if ($name -eq 'Record') {
        if (-not ('Recorder' -as [type])) { Add-Type -Path (Join-Path $PSScriptRoot 'src\Recorder.cs') -ReferencedAssemblies System.dll, System.Drawing.dll, System.Windows.Forms.dll }
        $log = Join-Path $PSScriptRoot 'recording.txt'
        Say 'Follow the recorder window. Only this mouse is recorded, never your keyboard.'
        [Recorder]::Record('VID_30FA&PID_1340', $log)
        Get-Content $log | ForEach-Object { Say $_ }
        return
    }
    $hid = Open-Mouse
    try {
        $mouse = New-Object InstantMouse $hid
        $b = Show-Status $mouse
        if ($null -eq $b -or $name -eq 'Status') { return }
        if ($name -eq 'Fix') {
            if ($b[1] -eq [InstantMouse]::MiddleClick) { Say 'The middle button is already a normal middle click. Nothing to fix.'; return }
            Set-Middle $mouse ([InstantMouse]::MiddleClick) 'FIX'
        }
        else {
            $code = Get-OriginalCode
            if ($null -eq $code) { Say 'No backup with an earlier middle button setting was found.' Yellow; return }
            if ($b[1] -eq $code) { Say 'The original setting is already in place.'; return }
            Set-Middle $mouse $code 'RESTORE'
        }
    }
    finally { $hid.Dispose() }
}

function Show-Menu {
    Clear-Host
    Write-Host ''
    Say '+--------------------------------------------------------------+'
    Say '|   M I D D L E   C L I C K   F I X                            |'
    Say '|   for INSTANT A804F mice (USB 30FA:1340)                     |'
    Say '+--------------------------------------------------------------+'
    Say '|   [1]  CHECK    read the mouse, change nothing               |'
    Say '|   [2]  FIX      make the middle button click again           |'
    Say '|   [3]  RESTORE  put the original setting back                |'
    Say '|   [4]  RECORD   see what every button sends                  |'
    Say '|   [Q]  QUIT                                                  |'
    Say '+--------------------------------------------------------------+'
    Write-Host ''
}

if ($Action -ne 'Menu') {
    try { Invoke-Step $Action } catch { Say "STOPPED: $($_.Exception.Message)" Red; exit 1 }
    exit 0
}
while ($true) {
    Show-Menu
    $step = switch ((Read-Host '  READY').Trim().ToUpper()) { '1' { 'Status' } '2' { 'Fix' } '3' { 'Restore' } '4' { 'Record' } 'Q' { 'Quit' } }
    if ($step -eq 'Quit') { break }
    if (-not $step) { continue }
    Write-Host ''
    try { Invoke-Step $step } catch { Say "STOPPED: $($_.Exception.Message)" Red }
    Write-Host ''
    Read-Host '  Press Enter for the menu' | Out-Null
}
