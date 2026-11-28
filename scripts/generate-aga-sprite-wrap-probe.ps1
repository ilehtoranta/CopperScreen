param([Parameter(Mandatory)][string]$Path, [switch]$Ntsc)

$ErrorActionPreference = 'Stop'
$words = [Collections.Generic.List[uint16]]::new()
function Word([uint16]$value) { $words.Add($value) }
function WriteWord([uint16]$value, [uint32]$address) {
    Word 0x33FC; Word $value; Word ($address -shr 16); Word ($address -band 0xFFFF)
}
function MoveCopper([uint16]$offset, [uint16]$value) { Word $offset; Word $value }

Word 0x2C78; Word 4         # MOVEA.L $4.W,A6
Word 0x4BFA; Word 6         # LEA supervisor(PC),A5
Word 0x4EAE; Word 0xFFE2    # JSR Supervisor(A6)
Word 0x46FC; Word 0x2700    # MOVE.W #$2700,SR
WriteWord 0x7FFF 0xDFF09A
WriteWord 0x7FFF 0xDFF096
if ($Ntsc) { WriteWord 0 0xDFF1DC }
Word 0x41FA                 # LEA copper(PC),A0
$copperAddress = $words.Count
Word 0
Word 0x23C8; Word 0x00DF; Word 0xF080 # MOVE.L A0,$DFF080
WriteWord 0 0xDFF088
WriteWord 0x8280 0xDFF096
Word 0x60FE                 # BRA.S *

$words[$copperAddress] = [uint16](2 * ($words.Count - $copperAddress))
MoveCopper 0x100 0x0001
MoveCopper 0x104 0
MoveCopper 0x10C 0x0011
MoveCopper 0x1FC 0
MoveCopper 0x180 0x0016
MoveCopper 0x1A2 0x0F00

$line = 42
foreach ($mode in 0x0042,0x0082,0x00C2) {
    MoveCopper 0x106 $mode
    foreach ($position in 0,1,2,4,8,12,16,18,20,24,28,100,440,448) {
        Word (($line -shl 8) -bor 1); Word 0xFFFE
        MoveCopper 0x140 ($position -shr 1)
        MoveCopper 0x142 ($position -band 1)
        MoveCopper 0x146 0
        MoveCopper 0x144 0xFFFF
        $line += 5
    }
}
Word 0xFFFF; Word 0xFFFE
if ($words.Count -gt 506) { throw 'Probe exceeds the 1 KiB boot block.' }

$disk = [byte[]]::new(901120)
[Text.Encoding]::ASCII.GetBytes('DOS').CopyTo($disk, 0)
$disk[10] = 3
$disk[11] = 112
for ($index = 0; $index -lt $words.Count; $index++) {
    $disk[12 + 2 * $index] = [byte]($words[$index] -shr 8)
    $disk[13 + 2 * $index] = [byte]($words[$index] -band 0xFF)
}
$checksum = [uint64]0
for ($index = 0; $index -lt 1024; $index += 4) {
    $dword = ([uint64]$disk[$index] -shl 24) -bor ([uint64]$disk[$index + 1] -shl 16) -bor
        ([uint64]$disk[$index + 2] -shl 8) -bor $disk[$index + 3]
    $checksum += $dword
    $checksum = ($checksum -band 0xFFFFFFFFL) + ($checksum -shr 32)
}
$checksum = 0xFFFFFFFFL - $checksum
for ($index = 0; $index -lt 4; $index++) {
    $disk[4 + $index] = [byte](($checksum -shr (24 - 8 * $index)) -band 0xFF)
}
[IO.File]::WriteAllBytes([IO.Path]::GetFullPath($Path), $disk)
