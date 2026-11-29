param(
    [Parameter(Mandatory)][string]$Path,
    [ValidateSet('ForceLoad', 'Start', 'OneShotForceLoad', 'OneShotHighByte')]
    [string]$Mode = 'ForceLoad',
    [ValidateRange(1, 65535)][int]$Latch = 4
)

$ErrorActionPreference = 'Stop'
$words = [Collections.Generic.List[uint16]]::new()

function Word([uint16]$value) { $words.Add($value) }
function Address([uint32]$value) { Word ($value -shr 16); Word ($value -band 0xFFFF) }
function WriteWord([uint16]$value, [uint32]$address) { Word 0x33FC; Word $value; Address $address }
function WriteByte([byte]$value, [uint32]$address) { Word 0x13FC; Word $value; Address $address }
function CopyWord([uint32]$from, [uint32]$to) { Word 0x33F9; Address $from; Address $to }
function CopyByte([uint32]$from, [uint32]$to) { Word 0x13F9; Address $from; Address $to }

Word 0x2C78; Word 4         # MOVEA.L $4.W,A6
Word 0x4BFA; Word 6         # LEA supervisor(PC),A5
Word 0x4EAE; Word 0xFFE2    # JSR Supervisor(A6)
Word 0x46FC; Word 0x2700    # MOVE.W #$2700,SR
WriteWord 0x7FFF 0xDFF09A
WriteWord 0x7FFF 0xDFF096
WriteWord 0xC1A0 0x070000

# Repeat at the same raster line so a DMA debugger can read a complete field.
$loopAddress = $words.Count
Word 0x3039; Address 0xDFF006 # MOVE.W VHPOSR,D0
Word 0x0240; Word 0xFF00      # ANDI.W #$FF00,D0
Word 0x0C40; Word 0xA000      # CMPI.W #$A000,D0
Word 0x66F0                   # BNE.S loopAddress

$controlValue = switch ($Mode) {
    'Start' { 0x01 }
    'ForceLoad' { 0x11 }
    'OneShotForceLoad' { 0x19 }
    'OneShotHighByte' { 0x08 }
}
$index = 0
foreach ($base in 0xBFE001, 0xBFD000) {
    $request = if ($base -eq 0xBFE001) { 0x0008 } else { 0x2000 }
    $icr = $base + 0xD00
    foreach ($timer in 0, 1) {
        $result = 0x070004 + 16 * $index
        $timerControl = $base + 0xE00 + 0x100 * $timer
        $latchLow = $base + 0x400 + 0x200 * $timer
        WriteByte 0 ($base + 0xE00)
        WriteByte 0 ($base + 0xF00)
        WriteByte 0x7F $icr
        CopyByte $icr ($result + 8)
        WriteWord $request 0xDFF09C
        WriteByte ($Latch -band 0xFF) $latchLow
        if ($Mode -eq 'OneShotHighByte') { WriteByte $controlValue $timerControl }
        else { WriteByte ($Latch -shr 8) ($latchLow + 0x100) }
        WriteByte (0x80 -bor (1 -shl $timer)) $icr
        CopyWord 0xDFF006 $result
        if ($Mode -eq 'OneShotHighByte') { WriteByte ($Latch -shr 8) ($latchLow + 0x100) }
        else { WriteByte $controlValue $timerControl }
        CopyWord 0xDFF006 ($result + 2)
        Word 0x7210                  # MOVEQ #16,D1
        Word 0x3039; Address 0xDFF01E # MOVE.W INTREQR,D0
        Word 0x0240; Word $request   # ANDI.W #request,D0
        Word 0x56C9; Word 0xFFF4     # DBNE D1,poll (stop after 17 reads)
        CopyWord 0xDFF006 ($result + 4)
        CopyByte $icr ($result + 6)
        Word 0x33C1; Address ($result + 10) # MOVE.W D1,result
        $index++
    }
}
WriteWord 0xD06E 0x070002
Word 0x6000 # BRA.W loopAddress
Word ((2 * ($loopAddress - $words.Count)) -band 0xFFFF)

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
