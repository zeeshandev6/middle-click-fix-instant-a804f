# Tests against a simulated mouse. Never touches real hardware.
$ErrorActionPreference = 'Stop'
$fake = @'

public class FakeMouse : IReports {
    public byte[][] Memory = new byte[32][];
    public System.Collections.Generic.List<string> Sent = new System.Collections.Generic.List<string>();
    public string Fault = ""; public int Saves;
    byte[] buffer = new byte[8]; byte reply; int reads;
    public FakeMouse(byte[] buttons) { Memory[8] = buttons; Memory[0x10] = new byte[8]; Memory[0x18] = new byte[8]; }
    public void Set(byte[] r) {
        Sent.Add(BitConverter.ToString(r).Replace("-", " "));
        if (r[2] == 3) { if (Fault == "load" && r[3] == 4) throw new Win32Exception(5); buffer[r[3]] = r[6]; }
        if (r[2] == 5) reply = Memory[r[4]][r[3]];
        if (r[2] == 9) { Saves++;
            if (Fault == "ignore") return;
            Memory[r[4]] = (byte[])buffer.Clone();
            if ((Fault == "corrupt" && Saves == 1) || Fault == "broken") Memory[r[4]][5] ^= 0xFF; }
    }
    public byte[] Get() { reads++; return new byte[] { 7, (byte)(Fault == "noise" ? reads : reply), 0, 0, 0, 0, 0, 0 }; }
    public string Buttons { get { return BitConverter.ToString(Memory[8]).Replace("-", " "); } }
}
'@
Add-Type -TypeDefinition ((Get-Content "$PSScriptRoot\..\src\InstantMouse.cs" -Raw) + $fake)
$script:failed = 0
function Assert-Equal($name, $actual, $expected) {
    if ("$actual" -ceq "$expected") { "PASS  $name" } else { $script:failed++; "FAIL  $name`n      expected [$expected]`n      actual   [$actual]" }
}
function New-Fake([string]$bytes, $fault = '') {
    $f = New-Object FakeMouse (, [byte[]]($bytes -split ' ' | ForEach-Object { [Convert]::ToByte($_, 16) }))
    $f.Fault = $fault; $f
}
function Invoke-Set($f, $code = 0x22) { try { "$((New-Object InstantMouse $f).SetMiddle($code))" } catch { 'refused' } }
$locked = '21 2D 23 2F 27 06 20 20'; $fixed = '21 22 23 2F 27 06 20 20'

$f = New-Fake $locked
Assert-Equal 'fix changes only the middle button' "$(Invoke-Set $f) $($f.Buttons) saves=$($f.Saves)" "Changed $fixed saves=1"
# These are the exact commands that worked on real hardware.
$expected = @('21', '22', '23', '2F', '27', '06', '20', '20'); $i = -1
$frames = @($expected | ForEach-Object { $i++; '07 18 03 {0:X2} 08 00 {1} 07' -f $i, $_ }) + '07 18 09 00 08 00 00 07', '07 18 00 00 08 00 00 00', '07 18 10 00 00 00 00 00', '07 18 00 00 00 00 00 00'
$start = $f.Sent.IndexOf($frames[0])
Assert-Equal 'write commands match the proven ones' ($f.Sent.GetRange($start, 12) -join '|') ($frames -join '|')
Assert-Equal 'restore puts Lock PC back' "$(Invoke-Set $f 0x2D) $($f.Buttons)" "Changed $locked"

$f = New-Fake $fixed; Assert-Equal 'already fixed: no write' "$(Invoke-Set $f) saves=$($f.Saves)" 'AlreadySet saves=0'
$f = New-Fake $locked; $null = (New-Object InstantMouse $f).Read(8)
Assert-Equal 'reading sends only read and end commands' (@($f.Sent | ForEach-Object { $_.Substring(6, 2) } | Sort-Object -Unique) -join ',') '00,05'
foreach ($bad in '00 00 00 00 00 00 00 00', 'FF FF FF FF FF FF FF FF', '23 2D 21 2F 27 06 20 20', '21 06 23 2F 27 06 20 20') {
    $f = New-Fake $bad; Assert-Equal "unknown layout refused ($bad)" "$(Invoke-Set $f) saves=$($f.Saves)" 'refused saves=0'
}
$f = New-Fake $locked; Assert-Equal 'invalid code refused' "$(Invoke-Set $f 0x99) saves=$($f.Saves)" 'refused saves=0'
$f = New-Fake $locked 'noise'; Assert-Equal 'unstable reads refused' "$(Invoke-Set $f) saves=$($f.Saves)" 'refused saves=0'
$f = New-Fake $locked 'load'; Assert-Equal 'failed load is never saved' "$(Invoke-Set $f) saves=$($f.Saves) $($f.Buttons)" "NotChanged saves=0 $locked"
$f = New-Fake $locked 'ignore'; Assert-Equal 'ignored save reported' (Invoke-Set $f) 'NotChanged'
$f = New-Fake $locked 'corrupt'; Assert-Equal 'bad write rolled back' "$(Invoke-Set $f) $($f.Buttons)" "RolledBack $locked"
$f = New-Fake $locked 'broken'; Assert-Equal 'failed rollback reported' "$(Invoke-Set $f) saves=$($f.Saves)" 'Damaged saves=2'

if ($script:failed) { "$script:failed failed"; exit 1 }
'All passed'
