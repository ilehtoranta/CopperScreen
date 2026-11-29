# Copyright (C) 2026 Ilkka Lehtoranta. SPDX-License-Identifier: MIT
param(
    [Parameter(Mandatory)][string]$Path,
    [ValidateRange(1, 3)][int]$Mode,
    [ValidateSet(0, 2, 4, 6)][int]$Offset,
    [ValidateRange(-8, 8)][int]$Modulo,
    [switch]$Sprite
)

$ErrorActionPreference = 'Stop'
$code = [Collections.Generic.List[uint16]]::new()
$copper = [Collections.Generic.List[uint16]]::new()
function Add-Word([uint16]$Value) { $code.Add($Value) }
function Emit-Write([uint16]$Value, [uint32]$Address) {
    Add-Word 0x33FC
    Add-Word $Value
    Add-Word ($Address -shr 16)
    Add-Word ($Address -band 0xFFFF)
}
function Emit-Copper([uint16]$Register, [uint16]$Value) {
    $copper.Add($Register)
    $copper.Add($Value)
}

Add-Word 0x2C78
Add-Word 4
Add-Word 0x4BFA
Add-Word 6
Add-Word 0x4EAE
Add-Word 0xFFE2
Add-Word 0x46FC
Add-Word 0x2700
Emit-Write 0x7FFF 0xDFF09A
Emit-Write 0x7FFF 0xDFF09C
Emit-Write 0x7FFF 0xDFF096

if ($Sprite) {
    if ($Mode -ne 3 -or $Offset -ne 6 -or $Modulo -ne 0) {
        throw 'The sprite fixture uses FMODE 3 and starts at word offset 6.'
    }
    Emit-Write 0x2C40 0x20006
    Emit-Write 0x3600 0x2000E
    for ($row = 0; $row -lt 10; $row++) {
        Emit-Write ((0xB4E7 -bxor ($row * 5923)) -band 0xFFFF) (0x20016 + $row * 16)
        Emit-Write 0 (0x2001E + $row * 16)
    }
    Emit-Write 0 0x200B6
    Emit-Write 0 0x200BE
} else {
    # Every word is distinctive so the second fetch also proves word selection.
    for ($word = 0; $word -lt 84; $word++) {
        $pattern = (0xB4E7 -bxor ($word * 5923)) -band 0xFFFF
        Emit-Write $pattern (0x20000 + $word * 2)
    }
}

Emit-Copper 0x008E 0x2C81
Emit-Copper 0x0090 0xF0C1
Emit-Copper 0x0092 0x0038
Emit-Copper 0x0094 $(if ($Mode -eq 3) { 0x58 } else { 0x48 })
Emit-Copper 0x0100 $(if ($Sprite) { 0x0201 } else { 0x1200 })
Emit-Copper 0x0102 0
Emit-Copper 0x0104 0
Emit-Copper 0x0106 $(if ($Sprite) { 0x0C42 } else { 0x0C00 })
if ($Sprite) {
    Emit-Copper 0x01FC ($Mode -shl 2)
    Emit-Copper 0x0120 2
    Emit-Copper 0x0122 $Offset
    Emit-Copper 0x01A2 0xFF0
} else {
    Emit-Copper 0x01FC $Mode
    Emit-Copper 0x00E0 2
    Emit-Copper 0x00E2 $Offset
    Emit-Copper 0x0108 ($Modulo -band 0xFFFF)
}
Emit-Copper 0x0180 0x012
Emit-Copper 0x0182 0xFF0
Emit-Copper 0xFFFF 0xFFFE

Add-Word 0x41FA
$listOffset = $code.Count
Add-Word 0
Add-Word 0x227C
Add-Word 1
Add-Word 0
Add-Word 0x303C
Add-Word ($copper.Count - 1)
Add-Word 0x32D8
Add-Word 0x51C8
Add-Word 0xFFFC
Emit-Write 1 0xDFF080
Emit-Write 0 0xDFF082
Emit-Write 0 0xDFF088
Emit-Write $(if ($Sprite) { 0x82A0 } else { 0x8380 }) 0xDFF096
Add-Word 0x4E72
Add-Word 0x2700
$code[$listOffset] = [uint16](2 * ($code.Count - $listOffset))
$code.AddRange($copper)
if ($code.Count -gt 506) { throw 'Probe exceeds the boot block.' }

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
    $value = ([uint64]$disk[$index] -shl 24) -bor ([uint64]$disk[$index + 1] -shl 16) -bor
        ([uint64]$disk[$index + 2] -shl 8) -bor $disk[$index + 3]
    $checksum += $value
    $checksum = ($checksum -band 0xFFFFFFFFL) + ($checksum -shr 32)
}
$checksum = 0xFFFFFFFFL - $checksum
for ($index = 0; $index -lt 4; $index++) {
    $disk[4 + $index] = [byte](($checksum -shr (24 - 8 * $index)) -band 0xFF)
}
[IO.File]::WriteAllBytes([IO.Path]::GetFullPath($Path), $disk)
