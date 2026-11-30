param([Parameter(Mandatory)][string]$Path)

$ErrorActionPreference = 'Stop'
$words = [Collections.Generic.List[uint16]]::new()
function Word([uint16]$value) { $words.Add($value) }
function Set-Displacement([int]$index) {
    $words[$index] = [uint16](2 * ($words.Count - $index))
}

Word 0x2C78; Word 0x0004    # MOVEA.L $4.W,A6
Word 0x4BFA; Word 0x0006    # LEA supervisor(PC),A5
Word 0x4EAE; Word 0xFFE2    # JSR Supervisor(A6)
Word 0x46FC; Word 0x2700    # MOVE.W #$2700,SR
Word 0x33FC; Word 0x7FFF; Word 0x00DF; Word 0xF096
Word 0x247C; Word 7; Word 0 # MOVEA.L #$70000,A2

for ($trial = 0; $trial -lt 8; $trial++) {
    for ($padding = 0; $padding -lt $trial; $padding++) { Word 0x4E71 }
    Word 0x303C; Word 0x3E00       # MOVE.W #$3E00,D0
    Word 0x41FA                    # LEA target(PC),A0
    $target = $words.Count
    Word 0
    Word 0x6002; Word 0x4E71       # BRA.S eor
    Word 0xB158                    # EOR.W D0,(A0)+
    Word 0x4E71                    # First prefetched successor
    Set-Displacement $target
    Word 0x4E71                    # Second successor, changed to MOVEQ #$71,D0
    Word 0x34C0                    # MOVE.W D0,(A2)+
    Word 0x34E0                    # MOVE.W -(A0),(A2)+
}
Word 0x34FC; Word 0x600D
Word 0x4E72; Word 0x2700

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
