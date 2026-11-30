param(
    [Parameter(Mandatory)][string]$Path,
    [switch]$EarlierOddModulo
)

$ErrorActionPreference = 'Stop'
$code = [Collections.Generic.List[uint16]]::new()
$copper = [Collections.Generic.List[uint16]]::new()

function Word([uint16]$Value) { $code.Add($Value) }

function WriteWord([uint16]$Value, [uint32]$Address) {
    Word 0x33FC
    Word $Value
    Word ($Address -shr 16)
    Word ($Address -band 0xFFFF)
}

function MoveCopper([uint16]$Register, [uint16]$Value) {
    $copper.Add($Register)
    $copper.Add($Value)
}

Word 0x2C78; Word 4         # MOVEA.L $4.W,A6
Word 0x4BFA; Word 6         # LEA supervisor(PC),A5
Word 0x4EAE; Word 0xFFE2    # JSR Supervisor(A6)
Word 0x46FC; Word 0x2700    # MOVE.W #$2700,SR
WriteWord 0x7FFF 0xDFF09A
WriteWord 0x7FFF 0xDFF09C
WriteWord 0x7FFF 0xDFF096

WriteWord 0x0022 0xDFF028
WriteWord 0x0022 0xDFF028
WriteWord 0xF0F0 0x080022
WriteWord 0xAAAA 0x07FFF8
WriteWord 0xCCCC 0x07FFEC

for ($index = 0; $index -lt 20; $index++) {
    $odd = if ($index % 4 -eq 0) { 0xC000 -shr ($index % 14) } else { 0 }
    $even = (0xE200 -bxor ($index * 5027)) -band 0xFFFF
    WriteWord $odd (0x20000 + 2 * $index)
    WriteWord $even (0x21000 + 2 * $index)
    WriteWord 0 (0x22000 + 2 * $index)
}

MoveCopper 0x008E 0x2C81
MoveCopper 0x0090 0xF0C1
MoveCopper 0x0092 0x0030
MoveCopper 0x0094 0x00D8
MoveCopper 0x0100 0x4200
MoveCopper 0x0104 0x0024
MoveCopper 0x0106 0x0C00
MoveCopper 0x010C 0x0011
MoveCopper 0x01FC 0

# Show plane 1 in red and plane 3 in green.
for ($index = 0; $index -lt 16; $index++) {
    $color = 0
    if ($index -band 1) { $color = $color -bor 0x0F00 }
    if ($index -band 4) { $color = $color -bor 0x00F0 }
    MoveCopper (0x0180 + 2 * $index) $color
}

MoveCopper 0x0108 0xFFD4
MoveCopper 0x010A 0xFFD4
for ($plane = 0; $plane -lt 7; $plane++) {
    $offset = if ($plane -eq 0) { 0 } elseif ($plane -eq 1) { 0x1000 } else { 0x2000 }
    MoveCopper (0x00E0 + 4 * $plane) 2
    MoveCopper (0x00E2 + 4 * $plane) $offset
}

MoveCopper 0x0102 0x00F0
MoveCopper 0x39B1 0xFFFE
$precedingModulo = if ($EarlierOddModulo) { 0xFFC8 } else { 0xFFD4 }
MoveCopper 0x0108 $precedingModulo
MoveCopper 0x3A09 0xFFFE
MoveCopper 0x0096 0x0100
MoveCopper 0x3A23 0xFFFE

# Restore the same live modulo and initial odd-plane pointers in both variants.
MoveCopper 0x0108 0xFFD4
MoveCopper 0x00E0 2
MoveCopper 0x00E2 0
MoveCopper 0x00E8 2
MoveCopper 0x00EA 0x2000
# These moves preserve the late-enable fetch phase.
for ($index = 0; $index -lt 11; $index++) { MoveCopper 0x0180 0 }
MoveCopper 0x0106 0x0C00
MoveCopper 0x010A 0xFFFC
for ($plane = 1; $plane -lt 8; $plane += 2) {
    MoveCopper (0x00E0 + 4 * $plane) 2
    $offset = if ($plane -eq 1) { 0x1000 } else { 0x2000 }
    MoveCopper (0x00E2 + 4 * $plane) $offset
}
MoveCopper 0x3A29 0xFFFE
MoveCopper 0x0100 0x4200
MoveCopper 0x0096 0x8100

MoveCopper 0x3B01 0xFFFE
MoveCopper 0x010A 0xFFD4
MoveCopper 0x3C0B 0xFFFE
MoveCopper 0x00E0 2
MoveCopper 0x00E2 0
MoveCopper 0x00E8 2
MoveCopper 0x00EA 0x2000
MoveCopper 0xFFFF 0xFFFE

# Copy the Copper list into Chip RAM at $10000 before starting DMA.
Word 0x41FA
$pointerOffset = $code.Count
Word 0
Word 0x227C; Word 1; Word 0
Word 0x303C; Word ($copper.Count - 1)
Word 0x32D8
Word 0x51C8; Word 0xFFFC
WriteWord 1 0xDFF080
WriteWord 0 0xDFF082
WriteWord 0 0xDFF088
WriteWord 0x8380 0xDFF096
Word 0x4E72; Word 0x2700

$code[$pointerOffset] = [uint16](2 * ($code.Count - $pointerOffset))
$code.AddRange($copper)
if ($code.Count -gt 506) { throw 'Probe exceeds the 1 KiB boot block.' }

$disk = [byte[]]::new(901120)
[Text.Encoding]::ASCII.GetBytes('DOS').CopyTo($disk, 0)
$disk[10] = 3
$disk[11] = 112
for ($index = 0; $index -lt $code.Count; $index++) {
    $disk[12 + 2 * $index] = [byte]($code[$index] -shr 8)
    $disk[13 + 2 * $index] = [byte]($code[$index] -band 0xFF)
}
$checksum = [uint64]0
for ($index = 0; $index -lt 1024; $index += 4) {
    $word = ([uint64]$disk[$index] -shl 24) -bor ([uint64]$disk[$index + 1] -shl 16) -bor
        ([uint64]$disk[$index + 2] -shl 8) -bor $disk[$index + 3]
    $checksum += $word
    $checksum = ($checksum -band 0xFFFFFFFFL) + ($checksum -shr 32)
}
$checksum = 0xFFFFFFFFL - $checksum
for ($index = 0; $index -lt 4; $index++) {
    $disk[4 + $index] = [byte](($checksum -shr (24 - 8 * $index)) -band 0xFF)
}
[IO.File]::WriteAllBytes([IO.Path]::GetFullPath($Path), $disk)
