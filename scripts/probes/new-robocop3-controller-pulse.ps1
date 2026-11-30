[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Path,
    [switch]$Display,
    [switch]$DirectionRelease
)

$ErrorActionPreference = 'Stop'
$program = [Collections.Generic.List[uint16]]::new()
function Word([uint16]$Value) { $program.Add($Value) }
function LoadAddress([uint16]$Opcode, [uint32]$Address) {
    Word $Opcode
    Word ($Address -shr 16)
    Word ($Address -band 0xFFFF)
}
function RecordCounters {
    if ($DirectionRelease) {
        for ($instruction = 0; $instruction -lt 16; $instruction++) { Word 0x4E71 }
    }
    Word 0x38D2                  # MOVE.W (A2),(A4)+, port 2
    Word 0x38D3                  # MOVE.W (A3),(A4)+, port 1
    if ($DirectionRelease) {
        Word 0x7000              # MOVEQ #0,D0
        Word 0x1010              # MOVE.B (A0),D0, sample the PA7 readback
        Word 0x38C0              # MOVE.W D0,(A4)+
    }
}
function WriteCustomWord([uint16]$Offset, [uint16]$Value) {
    Word 0x33FC                  # MOVE.W #value,$DFF000+offset
    Word $Value
    Word 0x00DF
    Word (0xF000 + $Offset)
}
function WriteCopperWord([uint16]$Value) {
    Word 0x3AFC                  # MOVE.W #value,(A5)+
    Word $Value
}
function WriteColorBand([int]$Line) {
    WriteCopperWord (($Line -shl 8) -bor 0x11)
    WriteCopperWord 0xFFFE
    WriteCopperWord 0x0180       # COLOR00
}

Word 0x2C78; Word 4              # MOVEA.L $4.W,A6
Word 0x4BFA; Word 6              # LEA supervisorCode(PC),A5
Word 0x4EAE; Word 0xFFE2         # JSR Supervisor(A6)
Word 0x46FC; Word 0x2700         # MOVE.W #$2700,SR
LoadAddress 0x207C 0xBFE001      # A0 = CIA-A PRA
LoadAddress 0x227C 0xBFE201      # A1 = CIA-A DDRA
LoadAddress 0x247C 0xDFF00C      # A2 = JOY1DAT
LoadAddress 0x267C 0xDFF00A      # A3 = JOY0DAT
LoadAddress 0x287C 0x25300       # A4 = result buffer

Word 0x1211                      # MOVE.B (A1),D1
Word 0x1410                      # MOVE.B (A0),D2
Word 0x0201; Word 0x007F         # ANDI.B #$7F,D1
Word 0x0202; Word 0x007F         # ANDI.B #$7F,D2
Word 0x1601                      # MOVE.B D1,D3
Word 0x1802                      # MOVE.B D2,D4
Word 0x0003; Word 0x0080         # ORI.B #$80,D3
Word 0x0004; Word 0x0080         # ORI.B #$80,D4

Word 0x38FC; Word 0xCAFE         # Result header.
if ($DirectionRelease) {
    Word 0x1082                  # Start with the PRA latch low.
    Word 0x1283                  # Drive PA7 low.
    RecordCounters
    Word 0x1281                  # Release the low output to input mode.
    RecordCounters
    Word 0x1084                  # Raise only the PRA latch in input mode.
    RecordCounters
    Word 0x1082                  # Lower only the PRA latch in input mode.
    RecordCounters
    Word 0x1283                  # Return to low output.
    RecordCounters
    Word 0x1084                  # Positive control: drive a rising edge.
    RecordCounters
    Word 0x1281                  # Release the high output to input mode.
    RecordCounters
    Word 0x1283                  # Return to high output.
    RecordCounters
    Word 0x1082                  # Drive a falling edge.
    RecordCounters
} else {
    Word 0x1281                      # MOVE.B D1,(A1), PA7 input.
    Word 0x1082                      # MOVE.B D2,(A0), low latch.
    RecordCounters
    Word 0x1084                      # MOVE.B D4,(A0), high latch while input.
    RecordCounters
    Word 0x1082                      # Return the latch low.
    RecordCounters
    Word 0x1283                      # MOVE.B D3,(A1), PA7 output with low latch.
    RecordCounters
    Word 0x1084                      # First driven rising transition.
    RecordCounters
    Word 0x1084                      # Repeated high write.
    RecordCounters
    Word 0x1082                      # Driven falling transition.
    RecordCounters
    Word 0x1084                      # Second driven rising transition.
    RecordCounters
    Word 0x1082                      # Return the output low.
    RecordCounters
}
Word 0x38FC; Word 0xACED         # Result complete.

if ($Display) {
    $sampleSize = if ($DirectionRelease) { 6 } else { 4 }
    WriteCustomWord 0x096 0x7FFF # Switch off DMA while installing the list.
    WriteCustomWord 0x100 0x0200 # No bitplanes, color enabled.
    WriteCustomWord 0x180 0
    LoadAddress 0x2A7C 0x25400   # A5 = Copper list
    LoadAddress 0x3A39 0x25302   # MOVE.W $25302.L,D5, first JOY1DAT value

    WriteCopperWord 0x0180
    WriteCopperWord 0
    WriteColorBand 0x48
    WriteCopperWord 0x00FF       # Cyan start marker.
    for ($sample = 0; $sample -lt 9; $sample++) {
        WriteColorBand (0x58 + 16 * $sample)
        Word 0x3E3C; Word 0x0F00 # MOVE.W #$F00,D7, red marks no change.
        LoadAddress 0x3039 (0x25302 + $sampleSize * $sample) # MOVE.W sample.L,D0
        Word 0xBB40              # EOR.W D5,D0
        Word 0x0240; Word 0x0100 # ANDI.W #$100,D0
        Word 0x6704              # BEQ.S skipGreen
        Word 0x3E3C; Word 0x00F0 # MOVE.W #$0F0,D7, green marks a change.
        Word 0x3AC7              # MOVE.W D7,(A5)+
    }
    WriteColorBand 0xE8
    WriteCopperWord 0x0F0F       # Magenta end marker.
    WriteColorBand 0xF8
    WriteCopperWord 0
    WriteCopperWord 0xFFFF
    WriteCopperWord 0xFFFE

    WriteCustomWord 0x080 0x0002 # COP1LC = $25400
    WriteCustomWord 0x082 0x5400
    WriteCustomWord 0x088 0      # COPJMP1
    WriteCustomWord 0x096 0x8280 # Master and Copper DMA.
}
Word 0x4E72; Word 0x2700         # STOP #$2700

if (12 + 2 * $program.Count -gt 1024) {
    throw 'The program exceeds the boot block.'
}

$disk = [byte[]]::new(901120)
[Text.Encoding]::ASCII.GetBytes('DOS').CopyTo($disk, 0)
$disk[10] = 3
$disk[11] = 112
for ($i = 0; $i -lt $program.Count; $i++) {
    $disk[12 + 2 * $i] = [byte]($program[$i] -shr 8)
    $disk[13 + 2 * $i] = [byte]($program[$i] -band 0xFF)
}
$checksum = [uint64]0
for ($i = 0; $i -lt 1024; $i += 4) {
    $word = ([uint64]$disk[$i] -shl 24) -bor ([uint64]$disk[$i + 1] -shl 16) -bor
        ([uint64]$disk[$i + 2] -shl 8) -bor $disk[$i + 3]
    $checksum += $word
    $checksum = ($checksum -band 0xFFFFFFFFL) + ($checksum -shr 32)
}
$checksum = 0xFFFFFFFFL - $checksum
for ($i = 0; $i -lt 4; $i++) {
    $disk[4 + $i] = [byte](($checksum -shr (24 - 8 * $i)) -band 0xFF)
}

$output = [IO.Path]::GetFullPath($Path)
[IO.File]::WriteAllBytes($output, $disk)
Get-FileHash -LiteralPath $output
