param(
    [Parameter(Mandatory)][string]$Path,
    [switch]$Uncached,
    [switch]$CiaPaced,
    [switch]$BlitterPriority
)

$ErrorActionPreference = 'Stop'
$asm = [Collections.Generic.List[uint16]]::new()
function Word([uint16]$Value) { $asm.Add($Value) }
function WriteWord([uint16]$Value, [uint32]$Address) {
    Word 0x33FC; Word $Value; Word ($Address -shr 16); Word ($Address -band 0xFFFF)
}
function CopyWord([uint32]$Source, [uint32]$Destination) {
    Word 0x33F9; Word ($Source -shr 16); Word ($Source -band 0xFFFF)
    Word ($Destination -shr 16); Word ($Destination -band 0xFFFF)
}
function BranchNotEqual([int]$Target) {
    $offset = 2 * ($Target - $asm.Count - 1)
    if ($offset -notin (-128..-1)) { throw "Invalid backward branch offset $offset" }
    Word (0x6600 -bor ($offset -band 0xFF))
}

Word 0x2C78; Word 0x0004          # MOVEA.L $4.W,A6
Word 0x4BFA; Word 0x0006          # LEA supervisorCode(PC),A5
Word 0x4EAE; Word 0xFFE2          # JSR Supervisor(A6)
Word 0x46FC; Word 0x2700          # Disable CPU interrupts
Word $(if($Uncached){0x7000}else{0x7001})
Word 0x4E7B; Word 0x0002          # MOVEC D0,CACR

WriteWord 0x7FFF 0xDFF09A
WriteWord 0x7FFF 0xDFF09C
WriteWord 0x7FFF 0xDFF096
WriteWord 0x0000 0xDFF100
WriteWord 0x09F0 0xDFF040
WriteWord 0x0000 0xDFF042
WriteWord 0xFFFF 0xDFF044
WriteWord 0xFFFF 0xDFF046
WriteWord 0x0000 0xDFF064
WriteWord 0x002E 0xDFF066
WriteWord 2 0xDFF050
WriteWord 0 0xDFF052
WriteWord 2 0xDFF054
WriteWord 0x4000 0xDFF056

Word 0x207C; Word 2; Word 0       # MOVEA.L #$20000,A0
Word 0x303C; Word 511
Word 0x30FC; Word 0xA55A         # MOVE.W #$A55A,(A0)+
Word 0x51C8; Word 0xFFFA

WriteWord $(if($BlitterPriority){0x8640}else{0x8240}) 0xDFF096

$wait = $asm.Count
Word 0x2039; Word 0x00DF; Word 0xF004 # MOVE.L VPOSR/VHPOSR,D0
Word 0x0280; Word 0x0001; Word 0xFF00
Word 0x0C80; Word 0x0000; Word 0x2000
BranchNotEqual $wait

for($blit=0; $blit -lt 8; $blit++) {
    $table = 0x40000 + $blit * 6
    CopyWord 0xDFF006 $table
    WriteWord 0x1001 0xDFF058
    Word 0x7400                  # MOVEQ #0,D2
    $poll = $asm.Count
    Word 0x5242                  # ADDQ.W #1,D2
    if ($CiaPaced) {
        Word 0x4E71; Word 0x4E71; Word 0x4E71
        Word 0x4A39; Word 0x00BF; Word 0xE001
        Word 0x4A39; Word 0x00BF; Word 0xE001
    }
    Word 0x0839; Word 6; Word 0x00DF; Word 0xF002
    BranchNotEqual $poll
    Word 0x33C2; Word 4; Word (($table+2) -band 0xFFFF)
    CopyWord 0xDFF006 ($table+4)
}
WriteWord 0xBEEF 0x0401FE
Word 0x4E72; Word 0x2700

if ($asm.Count -gt 506) { throw "Boot code is $($asm.Count * 2) bytes" }
$disk = [byte[]]::new(901120)
[Text.Encoding]::ASCII.GetBytes('DOS').CopyTo($disk, 0)
$disk[10] = 3
$disk[11] = 112
for ($index=0; $index -lt $asm.Count; $index++) {
    $disk[12+2*$index] = [byte]($asm[$index] -shr 8)
    $disk[13+2*$index] = [byte]($asm[$index] -band 0xFF)
}
$checksum = [uint64]0
for ($index=0; $index -lt 1024; $index+=4) {
    $word = ([uint64]$disk[$index] -shl 24) -bor ([uint64]$disk[$index+1] -shl 16) -bor ([uint64]$disk[$index+2] -shl 8) -bor $disk[$index+3]
    $checksum += $word
    $checksum = ($checksum -band 0xFFFFFFFFL) + ($checksum -shr 32)
}
$checksum = 0xFFFFFFFFL - $checksum
for ($index=0; $index -lt 4; $index++) {
    $disk[4+$index] = [byte](($checksum -shr (24-8*$index)) -band 0xFF)
}
[IO.File]::WriteAllBytes([IO.Path]::GetFullPath($Path), $disk)
