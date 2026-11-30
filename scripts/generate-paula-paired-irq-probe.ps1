param(
    [Parameter(Mandatory)][string]$Path,
    [ValidateRange(1, 3)][int]$Channel2Length = 3
)

$ErrorActionPreference = 'Stop'
$words = [Collections.Generic.List[uint16]]::new()
function Emit([uint16[]]$opcodes) {
    $words.AddRange($opcodes)
}
function Write-Word([uint16]$value, [uint32]$address) {
    Emit @(0x33FC, $value, ($address -shr 16), ($address -band 0xFFFF))
}
function Capture-Word([uint32]$register, [uint16]$resultOffset) {
    Emit @(0x33F9, ($register -shr 16), ($register -band 0xFFFF), 0x0007, $resultOffset)
}

Emit @(0x2C78, 4, 0x4BFA, 6, 0x4EAE, 0xFFE2) # Exec Supervisor
Emit @(0x46FC, 0x2700, 0x41FA)                 # Mask CPU IPL and load the handler address
$handlerReference = $words.Count
Emit @(0, 0x21C8, 0x0070)                     # Install the level 4 autovector
Write-Word 0x7FFF 0xDFF09A
Write-Word 0x7FFF 0xDFF096
Write-Word 0x7FFF 0xDFF09C
Write-Word 0x7FFF 0xDFF09E
Write-Word 0 0xDFF100

for ($index = 0; $index -lt 16; $index++) {
    Write-Word (0x1000 + $index) (0x60000 + 2 * $index)
}
Write-Word 0x7F80 0x61000
Write-Word 0x2211 0x61002
if ($Channel2Length -gt 1) {
    Write-Word 0x3344 0x61004
    Write-Word 0x5566 0x61006
}
Write-Word 6 0xDFF0B0
Write-Word 0 0xDFF0B2
Write-Word 16 0xDFF0B4
Write-Word 203 0xDFF0B6
Write-Word 32 0xDFF0B8
Write-Word 6 0xDFF0C0
Write-Word 0x1000 0xDFF0C2
Write-Word $Channel2Length 0xDFF0C4
Write-Word 350 0xDFF0C6
Write-Word 32 0xDFF0C8
Write-Word 0x5041 0x70000
Write-Word 0 0x70008
Write-Word 0 0x70010
Write-Word 0xC200 0xDFF09A                   # AUD2 is the only enabled IRQ
Emit @(0x3039, 0x00DF, 0xF006, 0x0240, 0xFF00, 0x0C40, 0x6500, 0x66F0)
Capture-Word 0xDFF006 0x0002
Write-Word 0x8206 0xDFF096                   # Enable DMA for AUD1 and AUD2
Emit @(0x4E72, 0x2000, 0x4E72, 0x2000, 0x60FE) # Wake on startup and loop IRQs

$words[$handlerReference] = [uint16](2 * ($words.Count - $handlerReference))
Emit @(0x4A79, 0x0007, 0x0008, 0x6700)       # Branch to the startup IRQ on the first entry
$startupReference = $words.Count
Emit @(0)
Capture-Word 0xDFF01E 0x000A
Capture-Word 0xDFF006 0x000C
Write-Word 0x0002 0xDFF096                   # Channel 2 IRQ stops channel 1 DMA
Capture-Word 0xDFF006 0x000E
Write-Word 0x0004 0xDFF096
Write-Word 0x0200 0xDFF09A
Write-Word 0x0200 0xDFF09C
Write-Word 0x600D 0x70010
Emit @(0x4E73)

$words[$startupReference] = [uint16](2 * ($words.Count - $startupReference))
Capture-Word 0xDFF01E 0x0004
Capture-Word 0xDFF006 0x0006
Write-Word 0x5354 0x70008
Write-Word 0x0200 0xDFF09C
Emit @(0x4E73)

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
