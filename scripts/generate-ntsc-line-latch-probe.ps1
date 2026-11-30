param(
    [Parameter(Mandatory)][string]$Path,
    [ValidateSet(32, 33)][int]$SwitchLine = 32,
    [switch]$AcrossFields
)

$ErrorActionPreference = 'Stop'
$code = [Collections.Generic.List[uint16]]::new()

function Word([uint16]$Value) { $code.Add($Value) }

function WriteWord([uint16]$Value, [uint32]$Address) {
    Word 0x33FC; Word $Value; Word ($Address -shr 16); Word ($Address -band 0xFFFF)
}

function Marker([uint16]$Value) { Word 0x32FC; Word $Value }

function Sample {
    Word 0x32F9; Word 0x00DF; Word 0xF004   # MOVE.W VPOSR,(A1)+
    Word 0x32F9; Word 0x00DF; Word 0xF006   # MOVE.W VHPOSR,(A1)+
}

function RecordAt([int]$Line) {
    $top = $code.Count
    Word 0x2039; Word 0x00DF; Word 0xF004   # MOVE.L VPOSR,D0
    Word 0x0280; Word 0x0007; Word 0xFFE0   # Keep the raster and high horizontal bits.
    Word 0x0C80; Word ($Line -shr 8); Word ((($Line -band 255) -shl 8) -bor 0x40)
    $branch = 2 * ($top - $code.Count - 1)
    Word (0x6600 -bor ($branch -band 255))
    Marker $Line
    Sample
}

Word 0x2C78; Word 4        # MOVEA.L $4.W,A6
Word 0x4BFA; Word 6        # LEA supervisor(PC),A5
Word 0x4EAE; Word 0xFFE2   # JSR Supervisor(A6)
Word 0x46FC; Word 0x2700   # MOVE.W #$2700,SR
WriteWord 0x7FFF 0xDFF09A
WriteWord 0x7FFF 0xDFF09C
WriteWord 0x7FFF 0xDFF096
Word 0x227C; Word 0x0007; Word 0   # MOVEA.L #$70000,A1

# Switch from PAL to NTSC and record the current and following lines.
RecordAt $SwitchLine
WriteWord 0 0xDFF1DC
Marker 0xA001
Sample
for ($delta = 1; $delta -le 4; $delta++) { RecordAt ($SwitchLine + $delta) }

# Disable the toggle on a long line and re-enable it two lines later.
RecordAt ($SwitchLine + 5)
WriteWord 0x0800 0xDFF1DC
Marker 0xA002
Sample
RecordAt ($SwitchLine + 6)
RecordAt ($SwitchLine + 7)
WriteWord 0 0xDFF1DC
Marker 0xA003
Sample
RecordAt ($SwitchLine + 8)

# Preserve LOF and clear LOL through VPOSW.
Word 0x3039; Word 0x00DF; Word 0xF004   # MOVE.W VPOSR,D0
Word 0x0240; Word 0x8000                # ANDI.W #$8000,D0
Word 0x33C0; Word 0x00DF; Word 0xF02A   # MOVE.W D0,VPOSW
Marker 0xA004
Sample
RecordAt ($SwitchLine + 9)
RecordAt ($SwitchLine + 10)
if ($AcrossFields) {
    Marker 0xA100
    Sample
    foreach ($line in 261, 0, 1, 261, 0, 1) { RecordAt $line }
}
Marker 0x600D
Word 0x4E72; Word 0x2700               # STOP #$2700

if ($code.Count -gt 506) { throw 'Probe exceeds the boot block.' }
$disk = [byte[]]::new(901120)
[Text.Encoding]::ASCII.GetBytes('DOS').CopyTo($disk, 0)
$disk[10] = 3
$disk[11] = 112
for ($index = 0; $index -lt $code.Count; $index++) {
    $disk[12 + 2 * $index] = [byte]($code[$index] -shr 8)
    $disk[13 + 2 * $index] = [byte]($code[$index] -band 255)
}

$sum = [uint64]0
for ($offset = 0; $offset -lt 1024; $offset += 4) {
    $word = ([uint64]$disk[$offset] -shl 24) -bor ([uint64]$disk[$offset + 1] -shl 16) -bor
        ([uint64]$disk[$offset + 2] -shl 8) -bor $disk[$offset + 3]
    $sum += $word
    $sum = ($sum -band 0xFFFFFFFFL) + ($sum -shr 32)
}
$sum = 0xFFFFFFFFL - $sum
for ($index = 0; $index -lt 4; $index++) {
    $disk[4 + $index] = [byte](($sum -shr (24 - 8 * $index)) -band 255)
}
[IO.File]::WriteAllBytes([IO.Path]::GetFullPath($Path), $disk)
