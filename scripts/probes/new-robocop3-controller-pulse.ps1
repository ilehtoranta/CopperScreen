[CmdletBinding()]
param([Parameter(Mandatory)][string]$Path)

$ErrorActionPreference = 'Stop'
$program = [Collections.Generic.List[uint16]]::new()
function Word([uint16]$Value) { $program.Add($Value) }
function LoadAddress([uint16]$Opcode, [uint32]$Address) {
    Word $Opcode
    Word ($Address -shr 16)
    Word ($Address -band 0xFFFF)
}
function RecordCounters {
    Word 0x38D2                  # MOVE.W (A2),(A4)+, port 2
    Word 0x38D3                  # MOVE.W (A3),(A4)+, port 1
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
Word 0x38FC; Word 0xACED         # Result complete.
Word 0x4E72; Word 0x2700         # STOP #$2700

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
