param(
    [Parameter(Mandatory)][string]$Path,
    [ValidateSet('Before', 'After')][string]$WritePhase = 'Before'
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
Write-Word 0 0xDFF100

Write-Word 0x1122 0x61000
Write-Word 0x3344 0x61002
Write-Word 0x5566 0x61004
Write-Word 0x7788 0x61006
Write-Word 6 0xDFF0B0
Write-Word 0x1000 0xDFF0B2
Write-Word 4 0xDFF0B4
Write-Word 269 0xDFF0B6
Write-Word 32 0xDFF0B8

# AUD1 starts on the second DMA grant at raster 102, CCK 16. The first
# low byte is due at 103:59. The Copper controls the period write.
$wait = if ($WritePhase -eq 'Before') { 0x672D } else { 0x6749 }
Write-Word $wait 0x62000
Write-Word 0xFFFE 0x62002
Write-Word 0x00B6 0x62004
Write-Word 404 0x62006
Write-Word 0xFFFF 0x62008
Write-Word 0xFFFE 0x6200A
Write-Word 6 0xDFF080
Write-Word 0x2000 0xDFF082

# Observe raster 99 first so the enable write lands near the start of 100.
Emit @(0x3039, 0x00DF, 0xF006, 0x0240, 0xFF00, 0x0C40, 0x6300, 0x66F0)
Emit @(0x3039, 0x00DF, 0xF006, 0x0240, 0xFF00, 0x0C40, 0x6400, 0x66F0)
Write-Word 0x8282 0xDFF096
Write-Word 0 0xDFF088

# Stop DMA later in the same field to keep subsequent fields quiet.
Emit @(0x3039, 0x00DF, 0xF006, 0x0240, 0xFF00, 0x0C40, 0x7000, 0x66F0)
Write-Word 0x0082 0xDFF096
Emit @(0x60FE)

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
        ([uint64]$disk[$index + 2] -shl 8) -bor $disk[$index + 3]
    $checksum += $dword
    $checksum = ($checksum -band 0xFFFFFFFFL) + ($checksum -shr 32)
}
$checksum = 0xFFFFFFFFL - $checksum
for ($index = 0; $index -lt 4; $index++) {
    $disk[4 + $index] = [byte](($checksum -shr (24 - 8 * $index)) -band 0xFF)
}
[IO.File]::WriteAllBytes([IO.Path]::GetFullPath($Path), $disk)
