param(
    [Parameter(Mandatory)][string]$Path,
    [ValidateSet('Early', 'Normal')][string]$FetchWindow = 'Early'
)

$ErrorActionPreference = 'Stop'
$words = [Collections.Generic.List[uint16]]::new()
function Emit([uint16[]]$opcodes) {
    $words.AddRange($opcodes)
}
function Write-Word([uint16]$value, [uint32]$address) {
    Emit @(0x33FC, $value, ($address -shr 16), ($address -band 0xFFFF))
}

Emit @(0x2C78, 4, 0x4BFA, 6, 0x4EAE, 0xFFE2) # Exec Supervisor
Emit @(0x46FC, 0x2700)
Write-Word 0x7FFF 0xDFF09A
Write-Word 0x7FFF 0xDFF096
Write-Word 0x7FFF 0xDFF09C
Write-Word 0x7FFF 0xDFF09E

Write-Word 0x1050 0xDFF08E
Write-Word 0x40CC 0xDFF090
$ddfStart = if ($FetchWindow -eq 'Early') { 0x0030 } else { 0x0038 }
Write-Word $ddfStart 0xDFF092
Write-Word 0x00D8 0xDFF094
Write-Word 0x4200 0xDFF100
Write-Word 0 0xDFF102
Write-Word 0 0xDFF104
Write-Word 0 0xDFF108
Write-Word 0 0xDFF10A
Write-Word 0 0xDFF180
Write-Word 0x000F 0xDFF1BA

Write-Word 0 0x61000
Write-Word 0 0x61002
Write-Word 0x2858 0x62000
Write-Word 0x2C00 0x62002
for ($row = 0; $row -lt 4; $row++) {
    Write-Word 0xFFFF (0x62004 + 4 * $row)
    Write-Word 0 (0x62006 + 4 * $row)
}
Write-Word 0 0x62014
Write-Word 0 0x62016

# Reset DMA pointers at the start of each field, before the PAL sprite
# control-word slots at raster 25.
Emit @(0x41FA)
$copperReference = $words.Count
Emit @(0, 0x23C8, 0x00DF, 0xF080) # LEA copper(PC),A0 and MOVE.L A0,$DFF080
Write-Word 0 0xDFF088
Write-Word 0x83A0 0xDFF096 # Master, bitplane, Copper and sprite DMA
Emit @(0x4E72, 0x2700, 0x60FE) # Leave the CPU stopped during the repeating DMA test
$words[$copperReference] = [uint16](2 * ($words.Count - $copperReference))
for ($plane = 0; $plane -lt 4; $plane++) {
    Emit @((0x00E0 + 4 * $plane), 4, (0x00E2 + 4 * $plane), (0x4000 * $plane))
}
for ($sprite = 0; $sprite -lt 8; $sprite++) {
    $spriteOffset = if ($sprite -eq 6) { 0x2000 } else { 0x1000 }
    Emit @((0x0120 + 4 * $sprite), 6, (0x0122 + 4 * $sprite), $spriteOffset)
}
Emit @(0xFFFF, 0xFFFE)

$disk = [byte[]]::new(901120)
[Text.Encoding]::ASCII.GetBytes('DOS').CopyTo($disk, 0)
$disk[10] = 3
$disk[11] = 112
if (12 + 2 * $words.Count -gt 1024) { throw 'Probe exceeds the boot block' }
for ($index = 0; $index -lt $words.Count; $index++) {
    $disk[12 + 2 * $index] = [byte]($words[$index] -shr 8)
    $disk[13 + 2 * $index] = [byte]($words[$index] -band 0xFF)
}
$checksum = [uint64]0
for ($index = 0; $index -lt 1024; $index += 4) {
    $dword = ([uint64]$disk[$index] -shl 24) -bor ([uint64]$disk[$index + 1] -shl 16) -bor
        ([uint64]$disk[$index + 2] -shl 8) -bor [uint64]$disk[$index + 3]
    $checksum += $dword
    $checksum = ($checksum -band 0xFFFFFFFFL) + ($checksum -shr 32)
}
$checksum = 0xFFFFFFFFL - $checksum
for ($index = 0; $index -lt 4; $index++) {
    $disk[4 + $index] = [byte](($checksum -shr (24 - 8 * $index)) -band 0xFF)
}
[IO.File]::WriteAllBytes([IO.Path]::GetFullPath($Path), $disk)
