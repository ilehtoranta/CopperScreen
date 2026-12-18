# Generate a self-contained, destructive-takeover AGA boot probe. See
# probes/AgaAudioStartup.md for the screen key and measurement protocol.
param(
    [Parameter(Mandatory)][string]$Path,
    [ValidateSet('Native','NTSC','PAL')][string]$Standard = 'Native',
    [ValidateRange(100,101)][int]$Line = 100,
    [switch]$CopperNop
)
$ErrorActionPreference = 'Stop'
$code = [Collections.Generic.List[uint16]]::new()
function Emit-Words([uint16[]]$Words) { $code.AddRange($Words) }
function Write-Word([int]$Address, [uint16]$Value) {
    Emit-Words @(0x33FC, $Value, ($Address -shr 16), ($Address -band 65535))
}
function Wait-Raster([int]$Raster) {
    # Poll the middle quarter of a line. No instruction counting for DMA enable.
    Emit-Words @(0x3039,0xDF,0xF006, 0x0240,0xFFC0, 0x0C40,(256*$Raster+0x40), 0x66F0)
}
function Repeat-Block([int]$Register, [int]$Start) {
    Emit-Words @((0x51C8+$Register), ((2*($Start-$code.Count-1)) -band 65535))
}

# Two controls and a sweep on either side of horizontal rollover.
$waits = @(
    foreach ($h in 0xA0,0xD0,0xD4,0xD6,0xD8,0xDA,0xDC,0xDE) {
        256*($Line-1)+$h+1
    }
    foreach ($h in 0,2,4,6,8,10,12,14,16,18,20,0x30) {
        256*$Line+$h+1
    }
)
Emit-Words @(0x2C78,4, 0x4BFA,6, 0x4EAE,0xFFE2, 0x46FC,0x2700) # Exec Supervisor, IPL 7
foreach ($reg in 0x9A,0x96,0x9C,0x9E) { Write-Word (0xDFF000+$reg) 0x7FFF }
Write-Word 0xDFF100 0x0200
Write-Word 0xDFF106 0x0C00
Write-Word 0xDFF180 0x0013
if ($Standard -ne 'Native') {
    Wait-Raster 48
    Write-Word 0xDFF1DC $(if ($Standard -eq 'PAL') { 0x20 } else { 0 })
}
# One silent, zero-filled buffer shared by all channels. No loop IRQ in two lines.
Emit-Words @(0x247C,6,0x1000, 0x7C1F) # A2 = $61000, D6 = 31
$clear = $code.Count
Emit-Words @(0x429A) # CLR.L (A2)+
Repeat-Block 6 $clear
foreach ($channel in 0..3) {
    $base = 0xDFF0A0+16*$channel
    Write-Word $base 6
    Write-Word ($base+2) 0x1000
    Write-Word ($base+4) 64
    Write-Word ($base+6) 161
    Write-Word ($base+8) 0
}

# One Copper WAIT and one simultaneous DMACON write. Keep master DMA on.
Write-Word 0x60002 0xFFFE
$move = 0x60004
if ($CopperNop) {
    # Shift the enable across horizontal rollover in the previous-line sweep.
    Write-Word $move 0x01FE
    Write-Word ($move+2) 0
    $move += 4
}
Write-Word $move 0x0096
Write-Word ($move+2) 0x800F
Write-Word ($move+4) 0xFFFF
Write-Word ($move+6) 0xFFFE
Write-Word 0xDFF080 6
Write-Word 0xDFF082 0
Write-Word 0xDFF096 0x8200
Write-Word 0x70000 0x4147
Write-Word 0x70002 $waits.Count
Write-Word 0x70004 0
Write-Word 0x70006 18 # record size, bytes
Emit-Words @(0x41FA) # LEA waits(PC),A0
$tableRef = $code.Count
Emit-Words @(0, 0x227C,7,8, (0x7E00+$waits.Count-1)) # A1 = records, D7 = trials - 1
$trial = $code.Count
Wait-Raster 64
Emit-Words @(0x3418, 0x33C2,6,0, 0x32C2) # (A0)+ -> D2 -> Copper WAIT and record
Write-Word 0xDFF09C 0x0780
Write-Word 0xDFF09C 0x0780
Emit-Words @(0x32F9,0xDF,0xF01E) # pre-enable INTREQR
Write-Word 0xDFF096 0x8080
Write-Word 0xDFF088 0
foreach ($raster in $Line,($Line+1)) {
    Wait-Raster $raster
    Emit-Words @(0x32C0, 0x32F9,0xDF,0xF01E, 0x32F9,0xDF,0xF006) # beam, requests, beam
}
Emit-Words @(0x32F9,0xDF,0xF004) # VPOSR on the following line, including LOL
Write-Word 0xDFF096 0x008F
# Skip one field so an alternating NTSC long-line latch has the same phase.
Wait-Raster 64
Wait-Raster 80
Repeat-Block 7 $trial
Write-Word 0x70004 0x600D

# Draw a static 320 x 160 one-plane chart after acquisition. Each cell has
# a solid, striped or empty interior and a visible left edge even on failure.
Emit-Words @(0x227C,7,8, 0x247C,6,0x2000, (0x7E00+$waits.Count-1))
$row = $code.Count
Emit-Words @(0x3029,6, 0x3229,12, 0x3429,2, 0x4DE9,18) # D0/D1/D2, A6 = next record
Emit-Words @(0x7C07) # eight scanlines
$scan = $code.Count
Emit-Words @(0x429A) # left margin
foreach ($bit in 7..10) {
    # D3 is empty for stale or missing requests. Test the second sample first.
    Emit-Words @(0x7600, 0x0802,$bit,0x6612, 0x0801,$bit,0x670C,
                 0x363C,0xAAAA, 0x0800,$bit,0x6702, 0x76FF)
    Emit-Words @(0x4A46,0x6602,0x7600, 0x34FC,0x8000, 0x34C3,0x34C3,0x34C3)
}
Emit-Words @(0x429A)
Repeat-Block 6 $scan
Emit-Words @(0x224E) # MOVEA.L A6,A1
Repeat-Block 7 $row

# Reset the bitplane pointer at every field, including after the CPU stops.
foreach ($i in 0..5) {
    Write-Word (0x60000+2*$i) (@(0xE0,6,0xE2,0x2000,0xFFFF,0xFFFE)[$i])
}
Write-Word 0xDFF08E 0x4081
Write-Word 0xDFF090 0xE0C1
Write-Word 0xDFF1E4 0x2000
Write-Word 0xDFF092 0x38
Write-Word 0xDFF094 0xD0
Write-Word 0xDFF1FC 0
Write-Word 0xDFF102 0
Write-Word 0xDFF10C 0x0011
Write-Word 0xDFF108 0
Write-Word 0xDFF182 0x0FFF
Write-Word 0xDFF100 0x1200
Write-Word 0xDFF096 0x8380
Write-Word 0xDFF088 0
Emit-Words @(0x4E72,0x2700,0x60FE)
$code[$tableRef] = 2*($code.Count-$tableRef)
Emit-Words $waits

$disk = [byte[]]::new(901120)
[Text.Encoding]::ASCII.GetBytes('DOS').CopyTo($disk, 0)
$disk[10] = 3
$disk[11] = 112
if (12 + 2 * $code.Count -gt 1024) { throw 'Probe exceeds the boot block' }
for ($index = 0; $index -lt $code.Count; $index++) {
    $disk[12 + 2 * $index] = [byte]($code[$index] -shr 8)
    $disk[13 + 2 * $index] = [byte]($code[$index] -band 0xFF)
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
