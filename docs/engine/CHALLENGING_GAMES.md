# Challenging Amiga games

The replays use original disk images identified by Software Preservation Society
release number and archive SHA-256. Local archives and disk images stay outside
the repository.

| Target | Release | Disks | Archive SHA-256 |
| --- | --- | ---: | --- |
| Banshee | Core Design, 1994, AGA, multilingual, SPS 0633 | 4 | `CCAF21C6A9A27086D368FF760B7A248531FA2A98EBE168DB8A13E383E8996286` |
| Zool 2 | Gremlin, 1993, AGA, SPS 0415 | 2 | `34CBCACFB989589B415432DB57CE96EAD8D9A147458F20A8A192EE2DCB7B44C7` |
| P.P. Hammer and His Pneumatic Weapon | Demonware, 1991, SPS 2809 | 1 | `DA084D1AC4D85991B97C8B8FA265AE6DA73533D2F9AFE272EC6374F621F9C7ED` |
| All New World of Lemmings | Psygnosis, European AGA release, SPS 0625 | 4 | `A4E64063AFAB2437DF10D068E7F31A24E0A1D8B26DB5C230451549250BF93D51` |
| RoboCop 3 | Ocean, European dongle edition, SPS 0805 | 3 | `B67CCF3AE5DF8282597676A6175296E25D337A9B5C2C212A3B16BB0DB1C4E41B` |

Sources are the [SPS archive mirror](https://archive.org/details/commodore-amiga-games-sps)
and the [Lemmings Archive](https://www.camanis.net/lemmings/lemmings3.php).

The AGA baseline uses a PAL A1200 with an EC020, 2 MiB Chip RAM, no expansion
RAM and Kickstart 3.0 revision 39.106. The ROM SHA-256 is
`293BEEA59D7DE4CAAB3E07223D66E844AD5268EB06A04F405B523A0A1543D64C`.
The OCS baseline uses a PAL A500 with a 68000, 512 KiB Chip RAM, 512 KiB
slow RAM and Kickstart 1.3. The ROM SHA-256 is
`EE05862D8102A08436AC4056DA7D549DB31625C7D47B24DFB7B3C9A5C113CA53`.
Disks are mounted in release order, starting at DF0. WinUAE 6.0.3 uses equivalent
PAL hardware and cycle-exact emulation. CAPSImg 5.1 decodes the IPF tracks.

## Banshee

WinUAE's historical changelog identifies border sprites as the reason the
scoreboard was missing. It also records separate fixes for horizontal subpixel
scrolling and sprite alignment. The current Lisa model enables border sprites
with BPLCON0.ECSENA and BPLCON3.BRDRSPRT when border blanking is off. It drops both
the display-window and first-BPL1DAT gates for that mode. [WinUAE changelog](https://github.com/tonioni/WinUAE/blob/6ae6fb6b84bb9517e0245a80fc9bdca1a8580dde/od-win32/winuaechangelog.txt#L19225-L19227)
· [WinUAE 6.0.3 Lisa display logic](https://github.com/tonioni/WinUAE/blob/857f48fcb09399d4d95527e29a2fdeaedb41f827/drawing.cpp)

CopperScreen had applied the first-BPL1DAT gate even with border sprites enabled.
A focused DMA test puts a red sprite before the first bitplane fetch and repeats
the case on a line above the playfield. Both cases rendered only the background
before the fix. The third case keeps BRDRSPRT clear and checks that the background
remains visible. The correction uses the existing Lisa compositor and sprite DMA.

The native Banshee replay on `e086a46` reached the first mission's “Get Ready”
screen but drew only the right half of the scoreboard. Frame 8,400 has the
scoreboard at x=512–767, with two CopperScreen samples per WinUAE pixel.
The comparison sampled even x values on rows 48–292 and used the corresponding
WinUAE rows and columns in the cycle-exact “Get Ready” capture. All 31,360 RGB
samples matched WinUAE after the correction. The baseline matched 17,740.
The remaining 13,620 samples were black in the baseline and matched the missing
left panel in WinUAE. The playfield and “Get Ready” legend are visible in both
the corrected frame and the reference.

| Capture | SHA-256 |
| --- | --- |
| CopperScreen baseline, frame 8,400 | `BADB036D56741C1122DC18BDACED77E483894040B0BBE36A379E5B9F122CC1BC` |
| CopperScreen with the Lisa correction, frame 8,400 | `A3F3CA97EC9AD4E1736187506C3A3F817F69BE34376E9A4F73724875D8EDC7DE` |
| WinUAE 6.0.3, “Get Ready” | `077BB19126E3FA7BFF70303232FD9F6E9EEC35431E99ABCA8015DD9D44925BCC` |

The replay pressed joystick port 2 fire for ten fields starting at input
fields 3,900, 4,700, 5,500, 6,300 and 7,100. Use the runner's
`--input-script` with `joystickPort1: 16` on each press and an entry ten
fields later to release it. Start with the four disk images fitted and use
`--agnus alice --denise lisa --cpu 68ec020 --chip-ram-kib 2048 --slow-ram-kib 0`.

The interactive replay then applied port 2 states 16 at field 8,550,
24 at 8,650, 20 at 8,800, 17 at 8,950, 18 at 9,150 and 16 at 9,350.
The corresponding releases were at 8,565, 8,700, 8,850, 8,985, 9,185 and
9,370. The replay completed 10,500 fields with no unsupported feature reported.
Opening mission captures show horizontal and vertical player movement, enemy
aircraft, bullets, explosions, scrolling water and updates to the restored
scoreboard. WinUAE also reached the opening mission with the same disk set.
This verifies opening combat and exact scoreboard output at the measured
checkpoint.

The Release solution build passed with zero warnings. The engine diagnostics
passed 1,417 tests and skipped seven optional native cases. An isolated build
of the sprite correction passed all 88 AGA sprite tests.

### All four mission openings

The [19,700-field input replay](../../CopperMod.Amiga.Lightweight.Runner/Workloads/banshee-sps0633-missions-v1.json)
enters combat in all four missions on the PAL A1200 with the original SPS
0633 disks and the engine from `75306dc`. It types the game's published
`FLEV17` code at the title, then presses F2, F3 and F4 during gameplay
to start the later missions. Pass the replay to `--input-script` with
`--frames 19700`, `--drives 4`, the four disks in release order, and
`--boot-probe <directory> --boot-probe-interval 50`. The independent
cycle-exact WinUAE 6.1 beta 23 replay used the same guest controls and
inserted disks 3 and 4 in DF0 when prompted.
[Published AGA level selector](https://computerandvideogaming.co.uk/wp-content/uploads/CU/CU88.pdf)

Each mission's “Get Ready” frame matches all 32,768 scoreboard samples
and all 131,584 playfield samples in WinUAE. The comparison uses
WinUAE x=56–697 and even y=34–544, with the scoreboard at x=56–183.
CopperScreen coordinates are `2 * x + 400` and `y / 2 + 27`.

| Mission | CopperScreen Get Ready field | CopperScreen combat field | WinUAE Get Ready capture |
| --- | ---: | ---: | --- |
| 1 | 8,850 | 9,450 | `Banshee_Disk1_018.png` |
| 2 | 11,850 | 13,950 | `Banshee_Disk3_011.png` |
| 3 | 15,750 | 16,750 | `Banshee_Disk4_007.png` |
| 4 | 19,050 | 19,700 | `Banshee_Disk4_020.png` |

Both engines show the player, enemies, projectiles, and live scoreboard
during each mission's opening combat. The native replay reports no
unsupported features. Its final fingerprints are CPU
`0xF62E87BF828CA1A1`, hardware `0x1DEDD78A815D1BBC`, and output
`0x589893C4B4E7A07D`.

The same inputs on the unmodified Release runner from `e2b8789` retain
the four Get Ready BMPs at fields 8,850, 11,850, 15,750 and 19,050, and
the combat BMPs at 9,450, 13,950 and 19,700. This replay used a capture
interval of 150 fields and completed all 19,700 fields after the CIA
timer reload change. The CPU, hardware and output fingerprints were
`0xC7E2550554BAE4A1`, `0xBC7EEFA92F502725` and `0xC737AB9518D5E14D`,
respectively. The runner reported no unsupported feature.

The unmodified Release runner from `0ed4c47` with Copper68k 1.5.18
replayed the same 19,700 fields. All seven Get Ready and combat BMPs above
match the `e2b8789` captures byte for byte. The runner reported no
unsupported feature. Its final fingerprints were CPU
`0xF73AE720BCF37298`, hardware `0xE2A82E09EE87EB4F`, and output
`0x3624FA01C35BAFE1`.

The unmodified `7a3ebe9` Release runner with Copper68k 1.5.19
reproduced all 133 captured bitmaps and Chip RAM snapshots from that
replay. The final CPU, hardware and output fingerprints also match.

The same four-mission input on the `667fdb9` floppy timing revision
matches all six sampled bitmaps at fields 1, 4,500, 9,000, 13,500,
18,000 and 19,700. The final CPU and hardware fingerprints match.
The output fingerprint is `0xDFC65A4576914863`, and the runner
reports no unsupported feature.

The unmodified `443e570` Release runner with Copper68k 1.5.20 replayed
the first 9,450 fields from power-on with the same PAL A1200 and disks.
Use `--frames 9450 --boot-probe-interval 8850` with the same input file.
The Get Ready and combat BMPs at fields 8,850 and 9,450 match `7a3ebe9`
byte for byte. Chip RAM differs at 25,118 and 25,117 byte offsets,
respectively. The run ended at board cycle 1,342,769,331 with nonzero PCM
and no unsupported feature. The CPU, hardware and output fingerprints
are `0xE523625ADE893814`, `0x223D53E1230C3C69` and `0xABA94B4B11CD6601`.

The same Release runner replayed all 19,700 fields from power-on with
`--boot-probe-interval 19050`. Mission 4's Get Ready and opening combat
BMPs at fields 19,050 and 19,700 match `7a3ebe9` byte for byte. The
run ended at board cycle 2,799,314,831 with nonzero PCM and no
unsupported feature. Its CPU, hardware and output fingerprints are
`0xF73AE720BCF37298`, `0xE2A82E09EE87EB4F` and `0xDFC65A4576914863`.

With the Paula DMA pointer reload change, the `b9cd777` Release runner
retained both Mission 1 bitmaps from the `443e570` replay. Chip RAM
matched at field 8,850 and differed in 16 bytes between `$1FFFA1`
and `$1FFFFD` at field 9,450. The final cycle, CPU and hardware
fingerprints matched. The combined video and audio fingerprint was
`0x845EA011A4F0F195`.

A diagnostic runner hashed the full framebuffer and PCM separately at
every field through 9,450. All 9,450 framebuffers match. PCM differs
in 86 fields, starting at field 8,976. The field-end cycle differs in
25 fields. Both diagnostic runs reproduce their unmodified Release
fingerprints with the same recorded inputs and media.

### Mission 1 twin bombers, carrier deck and storm

CopperScreen `1c47340` and cycle-exact WinUAE 6.1 beta 24 both destroyed the
twin bombers and continued through the carrier deck to the submarine fight.
Both used the original SPS 0633 disks and the PAL A1200 baseline. The runs
used the game's published `FLEV17` unlimited-lives mode and played through
Mission 1 from its opening. [Published code](https://computerandvideogaming.co.uk/wp-content/uploads/CU/CU88.pdf)

The loss of the first bomber leaves the boss meter half full. Hits on the
second bomber empty it, and the player-number panel returns after the
explosion. After the twin bombers, the game scrolls from open water onto
the carrier and draws the deck turrets, aircraft and projectiles.

| Capture | CopperScreen field | WinUAE frame | RGB samples matched |
| --- | ---: | ---: | ---: |
| Half-full boss meter | 19,800 | 17,948 | 3,840 / 3,840 |
| Second bomber, both wings and tail | 20,350 | 18,326 | 692 / 692 |
| Second bomber, fuselage | 20,350 | 18,326 | 209 / 240 |
| Player-number panel after the boss | 22,060 | 19,725 | 3,840 / 3,840 |
| Carrier deck turret | 23,140 | 20,576 | 5,886 / 5,886 |
| Full boss meter in the rain | 26,668 | 23,117 | 3,840 / 3,840 |
| Submarine hull in the rain | 27,478 | 23,575 | 878 / 1,008 |

The rows and columns use the mission-opening coordinate transform above.
Both panel checks sample WinUAE x=56–183 and even y=262–320. For the bomber
samples, add offsets of -11 and +28 to WinUAE x and y before applying the
transform. The wing rectangles are x=396–430 and x=646–678, both at
y=52–64. The tail is x=488–514, y=222–236, and the fuselage is x=528–537,
y=156–202. All 31 fuselage differences are from an orange projectile over
the CopperScreen fuselage at x=528–532, y=190–202 in the aligned view.
The carrier turret samples WinUAE x=244–352 and even y=90–196, with
offsets of +57 and +88.
The submarine hull sample uses x=536–551 and even y=112–236, with offsets
of +20 and -44. Each of the 130 differing sample pairs contains one of
the rain overlay colors, which also appear over open water in the same
captures. The independent runs captured different phases of the rain.

To reproduce the twin-bomber route, run the following from the repository
root in PowerShell and pass the generated file to the runner. The script
keeps the existing inputs through field 9,370 and steers into the second
bomber's lane at field 19,800.

```powershell
$opening = Get-Content -Raw CopperMod.Amiga.Lightweight.Runner/Workloads/banshee-sps0633-missions-v1.json | ConvertFrom-Json
$route = @(
    $opening | Where-Object frame -le 9370
    for ($field = 9450; $field -lt 19800; $field += 18) {
        @{ frame = $field; joystickPort1 = 16 }
        @{ frame = $field + 15 }
    }
    @{ frame = 19800; joystickPort1 = 24 }
    for ($field = 19900; $field -lt 22060; $field += 18) {
        @{ frame = $field; joystickPort1 = 16 }
        @{ frame = $field + 15 }
    }
)
ConvertTo-Json -InputObject $route -Depth 4 | Set-Content -Encoding utf8 banshee-twin-bombers.json
```

Use `--input-script banshee-twin-bombers.json --frames 22060` and
`--boot-probe <directory> --boot-probe-interval 600` with the four original
disks. The unmodified Release runner completed all 22,060 fields with no
unsupported feature reported. The end-of-replay bitmap shows the first
helicopter wave with the player-number panel restored and matches the
interactive capture byte for byte. Its SHA-256 is
`271535F0E9CA80CBCF061AC784D80DAD6E5FF0966B3DE414B731DC1BC2DEBFE8`.
The CPU, hardware and output fingerprints are `0xABDDE46C30AB15AC`,
`0xAD007B2C77410BE0` and `0xC31D273C124CC208`, respectively.
The carrier and storm samples are from continued interactive play.

### Railway crane and the transition to Styx City

CopperScreen `1c47340` and cycle-exact WinUAE 6.1 beta 24 destroyed the
railway crane and continued into Mission 2 combat on the original
SPS 0633 release. Both runs used the PAL A1200 baseline and FLEV17
unlimited lives. The transition followed the boss fight in both runs.

| Capture | CopperScreen field | WinUAE frame | RGB samples matched |
| --- | ---: | ---: | ---: |
| Railway approach, barrier and gravel | 59,866 | 54,772 | 7,993 / 7,993 |
| Crane beam | 62,039 | 58,897 | 7,224 / 7,224 |
| Crane starboard support | 62,039 | 58,897 | 3,250 / 3,250 |
| Crane port support | 62,039 | 58,897 | 3,487 / 3,575 |
| Styx City briefing | 64,005 | 65,232 | 163,840 / 163,840 |

Apply the mission-opening coordinate transform above, with offsets of
+55 x and +66 y for the railway approach, and 0 x and -8 y for the
three crane regions. The 88 port support differences overlap an orange
effect. A separate alignment of the right rail at 0 x and -4 y matched
2,023 of 2,511 samples. The rail comparison retains differences between
the independent captures. The briefing uses x=58–697 and even
y=34–544 with zero offsets.

CopperScreen read Disk 3 in DF2 during the transition. The original
WinUAE session had two enabled drives despite listing four disk paths
and prompted for Disk 3. Inserting it into DF0 advanced the game. A
separate WinUAE control boot with DF0–DF3 enabled used the built-in F2
selector from Mission 1 combat. It reached the same briefing and then
Mission 2 combat with Disk 1 in DF0 and Disk 3 in DF2. The two WinUAE
briefing captures also match all 163,840 sampled pixels.

Use the [Mission 1 replay](../../CopperMod.Amiga.Lightweight.Runner/Workloads/banshee-sps0633-mission1-complete-v1.json)
with the four original disks enabled, `--frames 64005`,
`--boot-probe <directory>` and `--boot-probe-interval 3600`.
The script contains 6,009 input events. The unmodified Release runner
at `1c47340` completed the replay with no unsupported feature
reported. The final briefing BMP matched the interactive capture
byte for byte. Its SHA-256 is
`623340A6A289B509C20D1FD0AA4D492EB1502261C9F8AD91D18E275DF8762379`.
The CPU, hardware and output fingerprints are `0xB0AE0214A10C4399`,
`0x9AEA7D93D60C2D34` and `0x73F8C9B40058B618`, respectively.

The same 64,005-field Release replay on `6f60ced` retained the final
BMP and the CPU and hardware fingerprints. It matched 18 of 19
captured BMPs. At field 3,600, the display memory range
`$0FB000–$100FFF` matches. The same story image uses different color
values in 72 guest Copper moves at addresses `$0A15FE–$0A17DA`. The cumulative
output fingerprint is `0x2E03D1B3B9E1FFE4`.

In the first Styx City battle, all 22,944 sampled road, wall and
tree pixels match CopperScreen field 66,575 and the four-drive
WinUAE control. Use the mission-opening transform with +122
added to WinUAE y. The road sample is x=200–275 and even y=116–190,
the wall is x=198–273 and even y=240–314, and the tree grove is
x=434–665 and even y=242–388.

### Styx City Guardian and the transition to Mission 3

CopperScreen and cycle-exact WinUAE 6.1 beta 24 independently defeated
the tracked Guardian on the original SPS 0633 disks. Both playthroughs
used the PAL A1200 baseline with four enabled drives and FLEV17
unlimited lives. Each reached the Mission 3 briefing through the boss
fight. The game read Disk 3 in DF2 during the CopperScreen transition.
Normal port 2 fire started Mission 3 combat in both emulators.

| Capture | CopperScreen field | RGB samples matched |
| --- | ---: | ---: |
| Tracked Guardian center | 106,432 | 5,394 / 5,412 |
| Mission 3 briefing | 120,914 | 163,840 / 163,840 |
| Mission 3 Get Ready scoreboard | 122,214 | 32,768 / 32,768 |
| Mission 3 Get Ready playfield | 122,214 | 131,584 / 131,584 |

The Guardian differences cluster on the two shoulder edges. The
briefing and Get Ready comparisons use the same coordinates as the
mission-opening transform above. The briefing uses x=58–697 and even
y=34–544. Get Ready separates the scoreboard at x=58–185 and the
playfield at x=186–697, with the playfield sampled through y=546.
Later combat shows the player aircraft, moving terrain, snow,
projectiles and enemy sprites in both emulators.

Use the [Mission 2 replay](../../CopperMod.Amiga.Lightweight.Runner/Workloads/banshee-sps0633-mission2-complete-v1.json)
with the four original disks enabled, `--frames 120914`,
`--boot-probe <directory>` and `--boot-probe-interval 3600`.
The unmodified Release runner from `10a7e05` completed the 11,865-input
replay with no unsupported features. The final briefing BMP reproduced
the interactive capture byte for byte. Its SHA-256 is
`044CEF009F029A76455F4775FA4DAC48BFFA92AA6DE74DCD248C12931F0B5575`.
The CPU, hardware and output fingerprints were `0x1DF4042042ED63D8`,
`0x40464BE14A093EEC` and `0x07C13DF7E7E9B3AF`, respectively.

The same Release runner reproduced the Guardian-entry BMP at field
106,432 using the first 10,491 inputs and `--frames 106432`. Its SHA-256
is `B484834FB6F33E6CB64ED8C303D57CF2064287591C49AC8A23DC86F61F85AEDB`.
The CPU, hardware and output fingerprints were `0x71FCEB556034DF24`,
`0x98AEB361DA4174B8` and `0x4120F60E0BDFBF3A`, respectively.

The unmodified `2fa175b` Release runner completed the same 120,914-field
workload after the CIA reload and OCS timing changes. The Mission 3
briefing matches the earlier result bitmap at field 120,914. The
captures at fields 36,000, 72,000 and 108,000 also match byte for
byte. The
CPU, hardware and output fingerprints were `0x9B71C41DD7F432D8`,
`0x40464BE14A093EEC` and `0x74DEDCD59B29E46D`, respectively.
The runner reported no unsupported features.

### Mission 3 fortress

The [Mission 3 fortress replay](../../CopperMod.Amiga.Lightweight.Runner/Workloads/banshee-sps0633-mission3-fortress-v1.json)
boots the four original SPS 0633 disks on the same PAL A1200 and continues
through the first two missions with FLEV17 unlimited lives. It uses
the game's regular flight controls to reach the fortress and make two
passes. The stepped run shows the fortress appearing at field 149,984
and the first pass at field 156,140.

Use the 16,451-input replay with `--frames 163538`,
`--boot-probe <directory>`, and `--boot-probe-interval 27500`.
The unmodified Release runner from `2fa175b` reproduced the second
fortress pass at field 163,538 byte for byte. Its BMP SHA-256 is
`0109C8322D9999EF3D8E86F8001F7A4879D8A506613F8B11BA43355455118D79`.
The CPU, hardware and output fingerprints are `0xAFB7FA2841B09EEE`,
`0x9D52F6A4A043AF28` and `0xCB5D21B591A4DF6D`. The final field had
nonzero audio and reported no unsupported feature.

The unmodified `30bca13` Release runner with Copper68k 1.5.19 replayed
the same inputs after the floppy READY change. With
`--boot-probe-interval 163538`, field 1 matches the previous bitmap
and Chip RAM. The fortress bitmap matches byte for byte at field
163,538. The final 2 MiB of Chip RAM differ at 50,804 byte offsets,
and the capture is 99 board cycles earlier. The final Chip RAM
SHA-256 is
`C42C229D29AD3B9E87A7798C4DC9331F5FCDF0793DF2AF772680F6C02D99F605`.
The CPU, hardware and output fingerprints are `0x85D3419BF7505D71`,
`0x7CB5BD6119AD0E6F` and `0x387EAA2C1662EC6E`. The run had nonzero
audio and reported no unsupported feature.

An opening replay with the same inputs compared `7a3ebe9`, `667fdb9`,
and a `667fdb9` diagnostic build that restores the earlier half-second
motor-to-READY delay. Capture field 1 and every 1,350 fields through
9,450 with `--boot-probe-interval 1350`. The default `667fdb9` run first
differs in both the bitmap and Chip RAM at field 1,350. At field 9,450,
the opening combat bitmap matches again, though Chip RAM and the aggregate
output fingerprint differ. Restoring the previous delay matches all eight
bitmap and Chip RAM pairs, all eight sampled board cycles, and all three
terminal fingerprints. This isolates the opening divergence to the READY
delay in this configuration.

The two earlier-READY configurations also completed the full
16,451-event replay from boot through field 163,538. The stock
`7a3ebe9` build and the `667fdb9` build with the earlier
motor-to-READY delay match the field 1 and fortress bitmaps and
Chip RAM byte for byte. They finish at board cycle 23,238,983,611
with the same CPU, hardware and output fingerprints
`0x85D3419BF7505D71`, `0x7CB5BD6119AD0E6F` and
`0x1C2D5D87D1A08C03`. The fortress Chip RAM SHA-256 is
`3BB2300D7BEA4623620A571B8DC4023734014379BA8B69E6F68A3C2D9D36A39B`.
Both runs had nonzero audio and reported no unsupported feature.
The stock `30bca13` replay reaches the same fortress bitmap and
board cycle with 50,038 Chip RAM bytes different from this pair.
The older `2fa175b` run differs from this pair at 26,398 Chip RAM
bytes and ends 99 board cycles later.

An independent cycle-exact WinUAE 6.1 beta 24 run restored its
four-drive Mission 2 checkpoint and entered Mission 3 with the
game's FLEV17 selector. The original SPS 0633 disk set reached
the fortress through normal flight controls. A fortress capture
with the boss meter active shares the same wall, gun mounts and
trench as stepped CopperScreen field 171,782 with Copper68k 1.5.16.
The player position, enemy activity and damage differ between captures.

Sample every second pixel in the following WinUAE regions. For the
playfield, the corresponding raw CopperScreen coordinates are
`2*x + 412` and `floor(y/2) + 59`. For the HUD they are
`2*x + 400` and `floor(y/2) + 27`.

| Region | WinUAE bounds | Matching RGB samples |
| --- | --- | ---: |
| Shared playfield | x=188–689, y=36–480 | 54,347 of 55,973 |
| Fortress wall and fixtures | x=220–665, y=42–216 | 19,039 of 19,624 |
| Trench and ground below the fortress | x=210–675, y=250–413 | 18,637 of 19,106 |
| Player 1 lives and loops artwork | x=60–137, y=94–164 | 1,404 of 1,404 |
| Boss label | x=59–101, y=277–308 | 352 of 352 |
| Player 2 HUD including the left edge | x=56–183, y=326–543 | 6,976 of 6,976 |

The differing playfield samples include open and closed hatches,
weapon effects and aircraft. The WinUAE PNG SHA-256 is
`63C1656BA8342612249577F9B378D298770F96994643FBC553772213BC5A7951`.
The CopperScreen raw BMP SHA-256 is
`B584692F1E4FCE68A48E45286CCF154BFC7CF2CD8FBB6594D27B1040D94079A7`.

A second cycle-exact WinUAE 6.1 beta 24 capture compared the green bunker
and Player 2 scoreboard against stepped CopperScreen field 210,128
with Copper68k 1.5.16. The bunker housing matched all 4,189 RGB samples
and the scoreboard matched all 6,552 samples. The conduit and junction
matched 4,758 of 4,914 samples. The two captures show different boss
damage and flying objects. These samples cover the listed regions at
one point in each run. A fortress victory remains unverified.

Normalize the CopperScreen image by mapping the raw rectangle
`(516, 43, 1280, 256)` to `(58, 32, 640, 512)` with nearest-neighbor
sampling. Sample every second pixel within the inclusive WinUAE bounds
and add the given offset to obtain normalized CopperScreen coordinates.

| Region | WinUAE bounds | CopperScreen offset | Matching RGB samples |
| --- | --- | --- | ---: |
| Green bunker housing | x=250–391, y=197–314 | (+104, +87) | 4,189 of 4,189 |
| Conduit and junction | x=433–587, y=335–459 | (+103, +87) | 4,758 of 4,914 |
| Player 2 scoreboard | x=59–183, y=331–537 | (0, −1) | 6,552 of 6,552 |

The SHA-256 of WinUAE `restored-fortress.png` is
`157C2DCADB5FEBECBF463C790A4CD5FE124409773A08EC58409D5360DF809E26`.
The normalized CopperScreen `frame-210128.png` SHA-256 is
`16ACF494123C46261175AB8429D026741BC24989842AA5DC428991CD38478101`.

A cold Release replay on `d26bcb0` reached the same fortress section
with the boss meter active at field 171,782, with nonzero PCM and no
unsupported feature report. It matched all 568,408 framebuffer pixels
at field 137,802, with 51,946 Chip RAM bytes differing from the
Copper68k 1.5.16 stepped run. At field 171,782 it matched 500,424
pixels. Chip RAM differed at 82,599 bytes, and the capture was three
board cycles earlier. The final BMP SHA-256 is
`3EA78E428B844163BC74D07775C63DAF77015BA9C925F0F8F2125C46F260335B`.

The cold `443e570` Release replay with Copper68k 1.5.20 matches the
`d26bcb0` replay at field 137,802 and at the final fortress checkpoint,
field 171,782. The complete bitmap, Chip RAM, machine snapshot and AGA
display registers match byte for byte at both checkpoints. Both runs
finish at board cycle 24,410,471,171 with CPU, hardware and output
fingerprints `0x736BC682981A98B1`, `0x2DCFC355DAE12E9B` and
`0x3416890D2A4235B3`. Both report nonzero PCM and no unsupported feature.
The evidence is in
`artifacts/challenging-games/banshee/mission1-extended-b24/release-443e570-banshee-official-1520-fortress/`.

Append the [916-event continuation](../../CopperMod.Amiga.Lightweight.Runner/Workloads/banshee-sps0633-mission3-fortress-continuation.json)
to the original 16,451 inputs in order. The continuation starts at
field 163,538. Use the original PAL A1200 setup and
`--frames 171782 --boot-probe-interval 137802` to capture both checkpoints.

A shorter cold replay of these inputs sampled field 1 and every 100
fields through 1,600. The stock `7a3ebe9` build and the `667fdb9`
control with the earlier READY delay matched all 17 bitmap, Chip RAM,
CPU and drive captures. With the same Copper68k 1.5.19 dependency,
`d26bcb0` first differed from these controls in Chip RAM and drive
state at field 200, and in the bitmap at field 1,100. The older
`1c47340` stepped-run build already differed from both earlier-READY
controls in Chip RAM at field 100 when run without stepping. This
bounds the differences to early boot.

The Mission 3 boss victory and physical A1200 output remain unverified.

### Mission 4 approach to Veenix

The cycle-exact WinUAE 6.1 beta 24 run restored a single-player Mission 3
opening with `FLEV17` enabled and pressed F4. The Veenix briefing was
visible at reference field 110. At reference field 2,204, Mission 4's Get
Ready screen matched all 32,768 scoreboard and 131,584 playfield samples
from the `443e570` CopperScreen capture at field 19,050. Compare WinUAE
debugger x=72–713 and even y=36–546 with CopperScreen x=`2 * (x - 16) + 400`
and y=`(y - 2) / 2 + 27`. The reference PNG SHA-256 is
`3B446DFC363F1ACEDBF02F466D78BD05476908D50A0238699B17A91DD38EE60D`.

Repeated joystick Fire presses carried the WinUAE run past the armed
platform at field 7,985 and the metal gantries at field 12,315. The clawed
boss and its health meter were visible at field 15,207. Each Fire pulse
held the button for five fields and released it for seven within each
batch. An input-queue rejection ended the debugger session and
WinUAE ran forward before reconnection. Resume the aimed
passes from `mission4-boss-after-pulses.uss` at field 20,122. A 36-field
Right press moved the player nearer the center. At field 22,322 the boss
was exploding with an empty health meter. The terrain resumed scrolling
and brought the large silver robot into view at field 23,228. The captures
and input batches are under
`artifacts/challenging-games/banshee/mission1-extended-b24/reference-mission4-b24-checkpoint/`.

The cold `b9cd777` Release runner with Copper68k 1.5.20 reached the same
Mission 4 opening at native field 19,700. Its BMP matched the `443e570`
capture byte for byte with SHA-256
`8BEDB9B1EAD22F8FDBBBF911F42451AAEF365BB03545CB7A4BE9311C7A22E784`.
The `41a11f8` Release runner reproduced that bitmap from the
original SPS 0633 disks. It also reproduced the published
earlier latch trial's Styx City briefing bitmap and PCM at
field 9,850. The 19,700-field replay completed with real PCM
and no unsupported feature report.

The native continuation appends 1,015 Fire presses on port 1 to the
four-mission tape. The first press is at field 19,720 and they recur
every 12 fields through field 31,888. Each release is five fields after
its press. Use `--frames 31900 --boot-probe-interval 19700`.

CopperScreen reached the clawed boss at field 31,900 with both claws
and the boss health meter visible. After aligning the boss body against
WinUAE field 16,576, 15,140 of 15,256 sampled pixels matched. This sample
uses the orange and brown pixels in x=304–571 and y=54–140 of the
642-by-256 normalized CopperScreen capture (`R > G + 12` and
`R > B + 16`). The WinUAE body is 16 pixels left and 31 rows higher in
that sample grid. The 74 differences at the lower-left edge fall on
the moving claw, and the 42 at the right edge fall on the vehicle next
to the boss. Within x=320–551, all 14,382 selected body pixels match.
The captures have different scores, claw positions and health meter
levels.

The native run ended at board cycle 4,532,959,208 with nonzero PCM and
no unsupported feature. Its final CPU, hardware and output fingerprints
are `0x723E8B2B1DE3159A`, `0x3F513123C202E8CF` and `0xEEE0140398B895C8`.
The final BMP SHA-256 is
`2AF8B5A1CF9A40309AC67C166C215E2DE52305C67DD6E746A1FE9EEEE7623197`.
The native evidence is under
`artifacts/challenging-games/banshee/mission1-extended-b24/release-b9cd777-mission4-pulsed/`.

### CopperScreen flight beyond the clawed boss

The `b9cd777` Release runner repeated the input from power-on and
continued the same Fire pulses through field 45,988. Right was held
from field 36,968 through 37,003 while firing. Use `--frames 46000`
with `--boot-probe-interval 6380`. The replay reproduced the field
31,900 bitmap, Chip RAM and machine-state snapshot byte for byte.

The continued replay defeated the clawed boss and showed the silver
robot at field 38,280, with `BPLCON0` at `$7201`. WinUAE reached the
same section at local field 563 after restoring
`mission4-boss-final-pulses.uss`. In the normalized 642-by-256 grids,
the WinUAE playfield is offset by 76 pixels right and four rows down.
All 11,926 RGB samples in the rectangle around the visible robot
(x=214–391, y=0–66) and all 9,270 samples in a floor rectangle
(x=352–557, y=75–119) match. Across the shared playfield at x=130–565
and y=0–251, 106,001 of 109,872 samples match. The remaining differences
follow the player and projectile positions. The WinUAE comparison
capture `frame-076.png` has SHA-256
`68FF878C42825ACE63C43104357434A1D6F2974EFCE5690763E13C8101EE5FAE`.

CopperScreen continued through the electrical barriers at field 44,660.
`frame-090.png`, at WinUAE local field 125 after restoring
`mission4-late-05.uss`, matches all 16,470 RGB samples around the
blue laser (x=180–301, y=35–169). Align WinUAE 99 pixels right.
At native field 46,000 the replay reached the circular installation on
the base approach. Compare WinUAE `frame-082.png` at local field 491
after restoring `mission4-late-06.uss`. Align it 157 pixels right and
four rows down. The installation rectangle (x=194–317, y=8–79)
matches all 8,928 RGB samples. The shared playfield matches 87,240
of 89,460 samples.

The native replay reported nonzero PCM and no unsupported feature
at the last capture. The final CPU, hardware and
output fingerprints are `0x0364EDBE50D42BE5`, `0xDBE5117F6731E0D1` and
`0xAEF921E6ACA725A3`. The native captures and input tape are under
`artifacts/challenging-games/banshee/mission1-extended-b24/release-b9cd777-mission4-aimed/`.

The unmodified `7961cd1` runner replayed this same tape after the CIA
one-shot startup correction `edd5d17`. All nine captured bitmaps and
program counters match. Field 1 has the same board cycle and Chip RAM.
The other eight captures are 40 board cycles later. Chip RAM differs
at 201 bytes at field 6,380 and 12,676 bytes at field 46,000. The last
capture has nonzero PCM, with CPU, hardware and output fingerprints
`0x9989C35DE4F12F2D`, `0x87F505AB668D7D61` and `0xC85821D3F5374DE7`.
The paired run is under
`artifacts/challenging-games/banshee/mission1-extended-b24/release-7961cd1-mission4-aimed/`.

### Forward Command Base and timed pursuit

The WinUAE continuation restored `mission4-late-11.uss`, saved at field
35,035. At local field 8,812 (`frame-043.png`), the player reached the
Forward Command Base, with its lit barrier, rising spikes and full boss
health meter. Holding Left for 24 fields and Down for eight from
`mission4-command-above-barrier.uss` moved the player to x=476, y=366
in the debugger capture. Repeated Fire from there depleted the meter.
At local field 7,592 after this restore (`frame-059.png`), the orange ship
was visible over the craters and the countdown read 24 seconds.

An initial pursuit reached the loss ending after the timer expired
(`frame-066.png`). The successful pursuit restored
`mission4-command-orb-fire-07.uss` and used batches 068–070. The player
moved closer to the escaping ship, fired with two fields pressed and
two released, and sent three Space presses 150 fields apart while firing.
At local field 1,199 (`frame-070.png`), the countdown read zero and the
boss meter was empty. After restoring `mission4-command-chase-endline.uss`
and advancing 1,957 fields, the ending text confirmed Blardax's defeat.
The victory PNG `frame-074.png` has SHA-256
`44827E0369321020D20F0E4F4DC04F7F2113E2CE353D5EACEAFA3AC079FE4B7D`.
The captures, checkpoints and control batches are in the same WinUAE
reference directory.

### CopperScreen Mission 4 victory

The local stepped runner from `c33f5c1` used Copper68k 1.5.20 and
reproduced the unmodified `7961cd1` bitmap, Chip RAM and machine-state
snapshot at field 46,000 byte for byte. The stepping patch pauses
the runner between completed fields to accept the next input batch.
It leaves the engine and package dependencies unchanged.

The stepped run reached the Forward Command Base at field 58,358.
Its orb and central tower match all 12,065 RGB samples in x=321–447
and y=23–117 of the normalized grid against WinUAE `frame-046.png`.
Repeated Fire from beside the tower depleted the core's health meter
by field 64,858. The escaping ship appeared next, with 30 seconds on
the countdown at field 65,476. The player closed the gap, fired with
two fields pressed and two released, and used a loop-the-loop. At
field 66,730 the escaping ship was breaking apart, the meter was
empty and the countdown still showed seven seconds.

The ending at field 68,495 confirms Blardax's defeat. All 164,352
normalized RGB samples match the WinUAE victory capture `frame-074.png`.
For this WinUAE window, sample `(72 + x, 36 + 2 * y)` and
CopperScreen `(512 + 2 * x, 44 + y)` over 642 columns and 256 rows.
The native BMP SHA-256 is
`E3822A0AFCC8EEA151C84BCF04C5E8EB2800112432F3AD88BCDCA68258E29E38`.
The machine reached board cycle 9,733,181,940 with nonzero PCM and no
unsupported feature. The final CPU, hardware and output fingerprints
are `0x8DF8889819331AEE`, `0x612B437E02E24A88` and `0x365DA1B22FF16DA1`.

The [8,433-input victory tape](../../CopperMod.Amiga.Lightweight.Runner/Workloads/banshee-sps0633-mission4-victory-v1.json)
combines the cold prefix and the recorded input batches. Use the same
PAL A1200, Kickstart and original SPS 0633 disks with `--frames 68495`
and `--boot-probe-interval 46000`. With LF line endings, the tape's
SHA-256 is `012AE3FCADF79B93DAF95B0A874A32D4708621530EAF7C6D9E020DFE9998CBED`.
The stepping patch, controls and raw captures are retained with the
local Mission 4 evidence under `step-c33f5c1-mission4-aimed/`.
The unmodified `7961cd1` Release runner replayed all 8,433 inputs
from cold boot and reached the same ending. Its bitmap, Chip RAM and
machine-state snapshot match the stepped runner byte for byte at
fields 46,000 and 68,495. The final Chip RAM SHA-256 is
`A4377B499C46C1FAE7E57824F16FD63C049ED34E49774AA06C4B2B82D8C53FE0`.

The unmodified `41a11f8` Release runner replayed the same tape from
reset and reached the victory at field 68,495. Its final bitmap
matches the earlier Release run byte for byte and matches all
164,352 samples of the WinUAE victory using the coordinates above.
At the Forward Command Base at field 59,100, only 52 pixels in the
score digits differ from the latch-only trial. The terminal RAM and
audio differ from that trial. The run produced real PCM and reported
no unsupported feature. It ended with CPU, hardware and output
fingerprints `0x0A30847216A2B379`, `0x386B2A11E5FA7E05` and
`0x45A14F4AB36041CA`.

## Zool 2

The SPS 0415 release accepts the original code-wheel response and proceeds
through the options and character-select screens into Swan Lake Stage 1 on
CopperScreen, WinUAE 6.0.3 and WinUAE 6.1 beta 23. The Commodore Combat
pressing, SPS 2427, also requires the wheel. The interactive wheel supplied
the response for each engine's challenge. [Zool 2 code wheel](https://steveleonardweb.co.uk/?page_id=7116)

CopperScreen `bdb72d5` completed 11,250 fields with no unsupported feature
reported. The first-stage captures consistently show missing HUD counters.
Both engines show the player and foreground objects across the gameplay
sequence. The independent reference captures show different player positions
and score values.
At the CopperScreen checkpoint, BPLCON0 was `$7401` and DMACON was `$03DF`.

The stage Copper list writes SPRxPOS, SPRxDATA and SPRxDATB repeatedly on
the same scanline to draw the HUD. The WinUAE 6.1 beta 23 register dump
shows that seven of the eight channels have zero SPRxCTL in this scene.
Lisa arms on a data write independently of Alice's vertical DMA comparator.
It can also perform another horizontal match without the position write
replacing data already in the shifter. Two focused tests reproduce the missing
pixels in those cases and pass with the Lisa correction. [WinUAE sprite-write logic](https://github.com/tonioni/WinUAE/blob/6ae6fb6b84bb9517e0245a80fc9bdca1a8580dde/drawing.cpp#L2711-L2763)

The corrected 11,250-field replay shows player movement, jumping, pickups,
scrolling and live score, time and lives counters in Swan Lake Stage 1.
Of 76 captured fields, 62 were byte-identical to the baseline. The 14 captures
from field 9,300 through 11,250 changed only within HUD rows 45–56.
At field 9,600 the baseline and corrected BMP SHA-256 hashes were
`D942F2BDABE35A490A233B9FAC5DFAB7EA798EFDBB5D3D39A11249F56F94C72E` and
`055FB17D4DD56BC37598FD056F7D925660543F22D3128D9AF649D23E03D16E2F`.
Both replays ended with CPU fingerprint `0xC0583D2D81EAE174` and hardware
fingerprint `0xCDC80A370169C5D7`. The final output fingerprint changed from
`0x429056CF8B5D00FB` to `0x1C203DFD633C79C4`.

The Banshee replay matched all 71 captured frames and all three final
fingerprints from its 10,500-field verification. The Release solution build
passed with zero warnings. Engine diagnostics passed 1,419 tests and skipped
seven optional native cases.

The WinUAE 6.1 beta 5 changelog identifies an Alice mainboard busy-signal
correction for Zool 2 AGA. In FMODE 0 with seven lores planes and blitter
priority off, CPU activity can postpone the final D write after the blitter
reports completion. The changelog also records an earlier, separate bitplane
DMA overrun fix for the title. [WinUAE changelog](https://github.com/tonioni/WinUAE/blob/6ae6fb6b84bb9517e0245a80fc9bdca1a8580dde/od-win32/winuaechangelog.txt#L92-L98)

### Area blitter pipeline

The [probe generator](../../scripts/generate-blitter-area-probe.ps1) creates
a bootable ADF with known channel selections and Copper starts. With
`-Overlap`, matching PAL A1200 replays copy three words one word forward in
Chip RAM using A+D and A+B+C+D. The unmodified input has words `$1111`,
`$2222`, `$3333` and `$4444`. WinUAE leaves `$1111 $1111 $2222 $3333` in
memory. CopperScreen `18e5a39` left `$1111` in all four words because it
wrote D before fetching the second source. The destination latch now writes
the preceding result while the current sources advance. The source pointers
apply their modulo with the last read of each row. The destination pointer
applies its modulo with the last write. Both overlapping-copy regressions
fail on the old engine and pass with the pipeline. [Commodore Amiga Hardware Reference Manual, §6 Pipeline Register](https://www.ikod.se/wp-content/uploads/2020/08/Amiga_Hardware_Reference_Manual_3rd_Edition.pdf)

With `-Width 1`, the A1200 A+D probe in WinUAE 6.1 beta 23 fetches A six
CCKs after the Copper writes BLTSIZE, reports IRQ two CCKs after A and writes
D three CCKs after A. A+B+C+D fetches A, B and C six, seven and eight CCKs
after BLTSIZE, reports IRQ at ten and writes D at eleven. CopperScreen
reproduces those relative events in both cases. The OCS probe has the same
transfer ordering and reports the IRQ two CCKs sooner than AGA. The engine
retains the final D separately after BUSY clears. [WinUAE area blitter completion](https://github.com/tonioni/WinUAE/blob/6ae6fb6b84bb9517e0245a80fc9bdca1a8580dde/blitter.cpp#L408-L461)

Using `-Width 1 -SevenPlanes -CpuPressure -WaitPosition 0x2F` places the
drain in the seven-plane fetch window. For A+D at raster line `$76`, WinUAE
shows IRQ at horizontal slot `$3C`, the final D at `$44`, then the next CPU
transfer at `$4C`. CopperScreen's focused test sets up the same arbitration
condition with an all-channel blit. It observes the old destination after
IRQ and obtains the new value from the subsequent CPU read. Disabling the
interrupt's arbitration effect in a diagnostic probe lets that read see the
old value. The engine counts all blocked CPU chip slots toward a nice-mode
yield, including bitplane DMA, and suppresses the yield for the CPU request
that observes Alice's completion pulse. [WinUAE AGA CPU arbitration](https://github.com/tonioni/WinUAE/blob/6ae6fb6b84bb9517e0245a80fc9bdca1a8580dde/custom.cpp#L12344-L12362)

The 11,250-field Zool 2 replay passed the original code wheel and reached
Swan Lake Stage 1 with scrolling, movement, jumping, pickups and live HUD
counters. Of 39 comparable captures, 31 matched the earlier sprite-fixed
build byte for byte. The eight changes start after entering gameplay and
the runs show different positions, scores and animation states. The replay
ended with CPU `0x6A1322DAF11C0F43`, hardware `0xAA48D0AC246FFD9D` and
output `0x90011C90E526E705`.

The same build also replayed Banshee through the opening mission, P.P.
Hammer through the first room, Lemmings through the first Classic level and
RoboCop 3 through the driving sequence. Banshee matched all 36 sampled
frames from the earlier replay, P.P. Hammer matched all 25 and Lemmings
matched all nine. RoboCop 3 matched 34 of 40 captures and continued driving
with different positions in the later captures. Per-field and final
fingerprints can change with the new bus ordering. All five replays ran
without unsupported feature reports. The Release build passed with zero
warnings. Engine diagnostics passed 1,432 tests with seven optional native
tests skipped.

The production build and diagnostics were repeated on pushed revision
`4169eac` with Copper68k 1.5.10. The same Zool 2 replay matched all 39
captures and all three final fingerprints from the run with Copper68k 1.5.7.

### Active area blitter modulo writes

The area blitter held BLTAMOD, BLTBMOD, BLTCMOD and BLTDMOD from BLTSIZE
until the blit finished. The original [area probe generator](../../scripts/generate-blitter-area-probe.ps1)
with `-LiveModulo AD` runs four-row A-to-D copies and sweeps Copper modulo
writes through the first row boundary. The second row starts at
`$00016018` for source A on line 64 in WinUAE 6.1 beta 23. CopperScreen
used `$0001600A`, its original two-byte modulo. A write after the first
boundary on line 76 leaves the second row at `$0001640A` and advances
the third row to `$00016422`. The reference shows the same distinction for
destination writes. The correction matches all 384 transferred addresses
in order. The earlier build differed at 104. The `-LiveModulo BC` sweep
writes BLTBMOD and BLTCMOD with all four DMA channels enabled. It matches
all 768 transfer addresses in order.

The sequencer accepts new CPU modulos for subsequent address requests.
Copper writes pass through a two-CCK delay that can retire early when the
blitter loses a slot. Each accepted transfer keeps its modulo through RAM
output. Four regressions verify a live update for every area channel.
[WinUAE register writes](https://github.com/tonioni/WinUAE/blob/6ae6fb6b84bb9517e0245a80fc9bdca1a8580dde/custom.cpp#L3737-L3776)
[WinUAE blitter modulo processing](https://github.com/tonioni/WinUAE/blob/6ae6fb6b84bb9517e0245a80fc9bdca1a8580dde/blitter.cpp#L1492-L1528)

The Release build completed with zero warnings and engine diagnostics
passed 1,444 tests with seven optional tests skipped. P.P. Hammer matched
all 25 captures and all three final fingerprints on the PAL OCS profile.
The 11,250-field Zool 2 replay passed the original code wheel, reached
Swan Lake Stage 1 and matched all 39 captures and all three final
fingerprints from the previous build. It reported no unsupported feature.

### Live area minterms and fill carry

An A-to-D probe starts with BLTCON0 `$09FF` and moves `$0900` into it
during a blit. On line 82 in WinUAE, the Copper writes at `$3A`. D writes
the already calculated `$FFFF` at `$3B` and changes to `$0000` at `$3F`.
CopperScreen previously kept writing `$FFFF` through the last word. The
area calculation now reads the new minterm on its next calculation and
preserves the word already waiting for the D transfer.
[WinUAE control writes](https://github.com/tonioni/WinUAE/blob/6ae6fb6b84bb9517e0245a80fc9bdca1a8580dde/custom.cpp#L3778-L3794)

The expanded area probe tests shifted ABCD and descending fill as well
as A+D. Exclusive fill XORs each input bit with the incoming fill carry
before the input bit toggles the carry. With carry clear, an exclusive
fill of `$5000` therefore produces `$3000`. The previous CopperScreen
implementation produced `$6000`, removing the leading edge of the fill.
An active full BLTCON0 write also reloads carry from FCI. BLTCON0L retains
the current carry. At line 130, full and low writes leave the fifth D word
at `$FFF2` and produce `$7555` and `$8AAA`, respectively, for the sixth.
[Commodore Hardware Reference Manual, Blitter Hardware](https://www.ikod.se/wp-content/uploads/2020/08/Amiga_Hardware_Reference_Manual_1986.pdf)
[WinUAE fill table and carry setup](https://github.com/tonioni/WinUAE/blob/6ae6fb6b84bb9517e0245a80fc9bdca1a8580dde/blitter.cpp#L1115-L1137)

The generator's `-LiveMinterm Alternate` mode alternates full and low
writes on PAL AGA. `-LiveMinterm Full` selects full writes and can be
combined with `-Ocs` for a PAL OCS boot. The AGA alternate, AGA full and
OCS full replays matched all 576 destination addresses and values in order
against WinUAE 6.1 beta 23. The ordinary area writes have a consistent
three-CCK beam offset between the traces. Before the fill slot correction
below, the offset in the fill cases ranged from one to three CCKs.

Both the candidate and its upstream control, `e573375`, reached Swan Lake
Stage 1 on the original disks. The 11,250-field replays matched all 39
captures and all three final fingerprints and reported no unsupported
feature. Compared with the earlier modulo-only build, the upstream
control already differed by one pixel column at the right display edge.
The PAL OCS P.P. Hammer replay matched its 25 captures and all fingerprints.
The Release build passed with zero warnings and 1,458 engine diagnostics
passed with seven optional tests skipped. An exploratory 14,400-field
Zool 2 replay reached a wall farther into the stage with a score of 670.

### Descending fill destination slots

With D enabled and C disabled, fill inserts an idle slot after the
ordinary D output. CopperScreen previously waited through that slot
before writing D. In the width-three A+D probe, WinUAE reads the last A
word at `$34` and writes the preceding D word at `$35`. It raises the
interrupt at `$35` on OCS and `$37` on AGA and writes the final D word at
`$38` on both profiles. After aligning the BLTSIZE writes, only the
ordinary D writes were one CCK late in CopperScreen.

The sequencer now places the idle phase after the ordinary D write and
keeps completion tied to the last phase. The area generator's `-Fill`
probe with widths one and three matched 124 DMA address and interrupt
events relative to BLTSIZE on PAL OCS and AGA. The five cases exercise D,
A+D, A+C+D, A+B+D and A+B+C+D. The 576 live-control probe writes also
matched in data, address and relative timing after this change.
[WinUAE fill idle phase selection](https://github.com/tonioni/WinUAE/blob/6ae6fb6b84bb9517e0245a80fc9bdca1a8580dde/blitter.cpp#L1145-L1155)

The 12,850-field Zool 2 replay reached the same wall in Swan Lake Stage
1 and matched all 66 captures and all three final fingerprints from the
preceding minterm build. The 7,200-field P.P. Hammer replay matched its
25 captures and all three fingerprints. Both runs completed with zero
unsupported features reported. The Release build completed with zero warnings
and 1,460 engine diagnostics passed with seven optional tests skipped.
The build, diagnostics, 124 timing events and both game replays were
repeated after rebasing onto the Copper68k 1.5.11 package update. All game
captures and fingerprints matched the run with the earlier package.

### Manual area data writes

The D-only `-LiveData` probe changes BLTADAT, BLTBDAT and BLTCDAT
during a blit with source DMA disabled. Before the correction,
CopperScreen differed from WinUAE in 163 of 192 destination words
on AGA. In the first shifted A case, the third D word was `$9579`
in WinUAE and `$8246` in CopperScreen. The A and C writes now feed
subsequent area calculations. A B write or DMA read shifts the data
at load time, and the area calculator reuses the held, shifted B
word until another load. The destination pipeline keeps results
already calculated before the register write.
[WinUAE data register writes](https://github.com/tonioni/WinUAE/blob/6ae6fb6b84bb9517e0245a80fc9bdca1a8580dde/custom.cpp#L3715-L3736)
[WinUAE area B shifter and data path](https://github.com/tonioni/WinUAE/blob/6ae6fb6b84bb9517e0245a80fc9bdca1a8580dde/blitter.cpp#L1411-L1466)

The corrected probe matches WinUAE 6.1.0 beta 23 in all 192 AGA and
192 OCS destination writes, including address, data and relative CCK.
The original ZooL 2 wall replay (12,850 fields, 66 captures), P.P.
Hammer opening replay (7,200 fields, 25 captures) and Banshee first
mission replay (10,500 fields, 36 captures) each match the preceding
mainline in every capture and in the final CPU, hardware and output
fingerprints. Both builds use Copper68k 1.5.11. The Release solution
build succeeds and the diagnostic engine suite passes 1,463 tests
with seven optional tests skipped.

### Live area shifts and fill carry

The `-LiveShift` probe changes A's shift count on A+D blits and B's on
ascending and descending B+D blits. A uses the new count at the next
calculation. B uses it on the next data load and retains the previous
shifted word until that load. Results already calculated remain in the
D pipeline. The `-LiveShift -Fill` variant also changes the initial fill
carry while the descending B+D blit is active. Full BLTCON1 writes
reload the carry from the new FCI bit for subsequent calculations and
row boundaries.

Generate the disk with the [area probe script](../../scripts/generate-blitter-area-probe.ps1).
Use `-Ocs` for a PAL A500. In WinUAE, enable the DMA trace with
`DBG v -4` and capture lines 64 through 130 in six-line steps with
`DBG vl <line> 30 7`.

Before the correction, the AGA probe differed from WinUAE in 148 of 192
writes. The corrected engine matches WinUAE 6.1.0 beta 23 on 192 AGA
and 192 OCS shift-probe writes and all 192 writes in the AGA fill
variant, including destination addresses, data and relative CCK. The
576 preceding live minterm probe writes and 384 live data probe
writes also retain their reference results.
[WinUAE control update](https://github.com/tonioni/WinUAE/blob/6ae6fb6b84bb9517e0245a80fc9bdca1a8580dde/blitter.cpp#L1045-L1144)
· [WinUAE area data path](https://github.com/tonioni/WinUAE/blob/6ae6fb6b84bb9517e0245a80fc9bdca1a8580dde/blitter.cpp#L1411-L1466)

The 12,850-field ZooL 2 wall replay, 7,200-field P.P. Hammer opening
replay and 10,500-field Banshee first mission replay matched every
capture and the final CPU, hardware and output fingerprints from the
source-data correction. The Release build passed with zero warnings.
Engine diagnostics passed 1,467 tests with seven optional tests skipped.
The live-shift build also matched all 48 captures and final fingerprints
from the verified 14,000-field Lemmings 3 Shadow replay and all 40
captures and final fingerprints from the preceding 11,600-field
RoboCop 3 driving replay with the dongle enabled.

### Active area direction changes

The direction bit in BLTCON1 changes live area pointer stepping and the
sign of the row modulo. CopperScreen previously kept the starting direction
for the entire blit. The accepted transfer now retires with its old
direction, and the new direction is visible when the following transfer
is accepted. The change preserves the existing result and destination
pipeline. [WinUAE direction and modulo update](https://github.com/tonioni/WinUAE/blob/6ae6fb6b84bb9517e0245a80fc9bdca1a8580dde/blitter.cpp#L1409-L1452)

Generate the diagnostic disk with
`scripts/generate-blitter-area-probe.ps1 -Path <adf> -LiveDirection`.
Use `-Ocs` for the PAL A500 variant. Both versions copy three rows of
four words with nonzero source and destination modulos. The matrix has
two steady controls and three Copper write positions in each direction.
On both OCS and Alice the earlier engine matched 114 of 192 sampled
DMA transfers in cycle-exact WinUAE 6.1 beta 24. The corrected engine
matches all 192 addresses, values and relative slots on each chipset.
The steady controls establish the three-CCK offset between trace clocks.
Regression tests also check the ordered destination writes when changing
from ascending to descending and from descending to ascending.

A separate guest polls BLTBUSY and writes BLTCON1 from the CPU. For
Alice, the earlier build matches 72 of 96 destination and guard words
sampled at `$160C0–$1617E`. The corrected build matches all 96. Both
builds match all 96 words in the OCS CPU-written control.

P.P. Hammer SPS 2809 reached Trap Dance Part Two at field 7,500 with both
Release builds. The 16 sampled bitmaps and the final CPU, hardware and
output fingerprints match. The diagnostic suite passed 1,621 tests and
skipped seven optional tests.

For the ZooL 2 SPS 0415 retention replays the original wheel showed 17
for the white helmet and yellow pack in window 25. Both Release builds
used that response with the published movement inputs. The Swan Lake
wall climb matched all 23 sampled bitmaps through field 12,850. The
Bulberry Hill replay matched all 17 through field 9,400. Both pairs
matched their final CPU, hardware and output fingerprints. The three
gameplay replays completed without unsupported features.

### Register writes in the original game

A separate diagnostic build traced writes to `$DFF040` through `$DFF074`
while the blitter was active during the 12,850-field original ZooL 2
wall replay. It recorded 30 CPU writes to BLTAPTH and 30 to BLTAPTL
while BUSY was set. Those were the only writes in the traced range
during active blits. The first pair appeared at field 1,300, raster
line 29, at CCKs 165 and 170. The traced replay reproduced the Release
build's CPU, hardware and output fingerprints.

The original code at `$0003ADF0` writes the longword `$000532B6` to
BLTAPTH and BLTAPTL after writing `$8818` to BLTSIZE. The code bytes
at that address also match the WinUAE memory dump from the original
disks.

### Pointer writeback during an accepted area transfer

A WinUAE 6.1 beta 23 watchpoint stopped on the `$32B6` write to
BLTAPTL. The CPU write overlaps the address phase of an A transfer
from `$000532C0`. WinUAE then reads `$000532C2` and `$000532C4`.
CopperScreen also read `$000532C0` first, but then read `$000532B8`
and `$000532BA` because it added the increment to the new pointer
value from the CPU. The DMA output phase now calculates pointer
writeback from the address accepted for the transfer, including the
latched row modulo. The same rule applies to A, B, C and D.

After aligning the two original-game traces to the low-word write,
the corrected engine matches the 21 shared A/D transfer addresses
and destination words. The first 12 transfers also match relative
CCK. Later transfers in that window still have offsets of one CCK
at some positions. The CPU traces show a fetch-order difference
around the write. WinUAE fetches `$0003ADF8` and `$0003ADFC`
before the low half of the write. CopperScreen fetches them 5 and
10 CCK after it. Four diagnostic cases cover writes between the
address and output phases for the four area channels.
[WinUAE area DMA pointer writeback](https://github.com/tonioni/WinUAE/blob/6ae6fb6b84bb9517e0245a80fc9bdca1a8580dde/blitter.cpp#L1669-L1684)

The Release build completed with zero warnings. Engine diagnostics
passed 1,473 tests with seven optional tests skipped. The original
ZooL 2, Banshee, P.P. Hammer, Lemmings 3 and RoboCop 3 replays
matched all final CPU, hardware and output fingerprints from the
preceding build. The five ZooL 2 captures through field 12,850
also matched byte for byte.

### EC020 fetch order around the pointer write

A standalone A1200 boot probe repeats the `MOVE.L` and the following
`ADDA.L` with custom DMA disabled. WinUAE fetches both successor instruction
longwords before writing the custom-register halves, with CACR enabled and
disabled. A direct trace of the pinned Copper68k 1.5.11 A1200 core on a
logging bus placed the operand write before either successor fetch.

The shared core now fetches aligned instruction longwords in RAM and ROM
for the A1200 profile and holds both words even with CACR disabled.
Immediate moves to memory advance the existing instruction queue before
writing the operand.
A second WinUAE boot probe uses `MOVE.L #$000532B6,([$100,A5])` with the
cache off. The base-displacement longword is fetched at CCK `$08`, the two
successor instruction longwords at `$0A` and `$0C`, the pointer at `$0E`,
and the two custom-register halves at `$10` and `$12`. The correction
preserves that order by advancing the queue after decoding the full
extension and before dereferencing the pointer. Six regression cases
cover aligned fetches, cache control, all three operand sizes, and this
memory-indirect ordering. All 3,125 tests in the focused EC020 suite passed.
The complete shared-core suite subsequently passed 5,528 tests and skipped
109 optional cases.
[WinUAE displaced MOVE handler](https://github.com/tonioni/WinUAE/blob/6ae6fb6b84bb9517e0245a80fc9bdca1a8580dde/cpuemu_21.cpp#L11620-L11643)
· [WinUAE indexed MOVE handler](https://github.com/tonioni/WinUAE/blob/6ae6fb6b84bb9517e0245a80fc9bdca1a8580dde/cpuemu_21.cpp#L11902-L11923)
· [Motorola MC68020 and MC68EC020 user’s manual](https://www.nxp.com/docs/en/data-sheet/MC68020UM.pdf)

A local Release build of the shared core completed the original ZooL 2
Swan Lake wall-climb replay through field 15,150. The timing change
selected a different code-wheel challenge, so the replay supplies the
corresponding original response and resumes joystick input after loading.
The final frame shows the wall climb and all HUD counters. Banshee reached
first-mission combat at field 10,500 and Lemmings reached the scrolling
Shadow stage at field 14,000. Both 68000 controls, P.P. Hammer and RoboCop 3,
retained their CPU, hardware and output fingerprints. The PAL and NTSC
CD32 Sqrxz boots both showed the v1.2 title at field 1,425. None of these
replays reported an unsupported feature.
[CopperMod source correction](https://github.com/ilehtoranta/CopperMod/commit/4ce0a14420d22f4c49b6225022a971244c2561d5)

CopperScreen currently pins Copper68k 1.5.11. The Release solution build
passed with zero warnings. Engine diagnostics passed 1,473 tests and
skipped seven optional native cases. The existing A1200 timing policy
still approximates general instruction overlap and bus phases. Physical
A1200 timing remains unverified.

### Live B, C and D channel changes

A separate synthetic AGA test reproduced a live channel discrepancy.
With a Copper switch from A+D to A+B+D during the blit, WinUAE schedules
9 to 12 B reads depending on the write cycle. The previous CopperScreen
engine scheduled zero. It also wrote all 16 destination words when
the Copper cleared D during an A+C+D blit, where WinUAE wrote 1 to 3.
[WinUAE channel selection and shifter](https://github.com/tonioni/WinUAE/blob/6ae6fb6b84bb9517e0245a80fc9bdca1a8580dde/blitter.cpp#L1220-L1373)

Changing the channel configuration while an area blit is active can
insert or remove shifter stages. Inserting B can send the A pulse
into both B and the following stage. When A and B later select their
registers on the same clock, the combined selection reads C even
with USEC clear. Removing B can discard the only pulse and leave BUSY
asserted. A fixed channel sequence remains sufficient until a
register write changes the active schedule. After that write, the
engine advances the live stages on an accepted input and advances
the two-clock destination latch even when that input stalls.
An accepted DMA transfer retires with its original address and value.

PAL AGA and OCS boot probes matched cycle-exact WinUAE 6.1 beta 23
in 2,062 transfers across 72 cases. The comparison covers channel,
address, destination word and CCK. The probes switch B at four
Copper timings with and without A or C reads, switch C and D in both
directions, and exercise descending fill. The fill fixture initializes
the C buffer used by an overlapping A and B selection. Engine tests
cover the C transfer with USEC clear, BUSY after the loss of the last
pulse, recovery by a new BLTSIZE and retirement of a D write after
USED clears. A Copper blitter-finished WAIT also produced the same
pass and stall result as WinUAE in two separate boot probes.

Use the [bootable probe generator](../../scripts/generate-blitter-area-probe.ps1)
with `-LiveChannels B`, `BWithC`, `BWithoutA`, `BWithFill`, `C` or `D`.
Add `-Ocs` for the PAL A500. With the WinUAE DMA debugger enabled,
`DBG vl 64 30 8` captures the first case. Repeat at lines 70 through 106
in six-line steps. Each case starts a four-word by four-row blit and
changes BLTCON0 once after startup.

The Release solution build completed with zero warnings. Engine
diagnostics passed 1,483 tests and skipped seven optional native cases.
The original ZooL 2 Swan Lake replay at field 12,850 and the P.P. Hammer,
Banshee, Lemmings 3 and RoboCop 3 replays retained all 13 captured frames
and all final CPU, hardware and output fingerprints. Sqrxz reached its
title at field 1,425 on PAL and NTSC CD32 with identical images to the
preceding build.
Active BLTCON1 mode changes and physical signal timing remain open.

### Alice area copy size writes

The [bootable area probe](../../scripts/generate-blitter-area-probe.ps1)
with `-LiveSize Ascending` runs on a PAL A1200 with Kickstart 39.106. The Copper
starts a 16-word A+D copy and writes a new size of two words at eight
different positions. The first five writes interrupt the old copy. The
last three are controls after the final destination output. A distinct
source word at every address and a nonzero D modulo distinguish a
retained transfer from an output produced by the new size. The disk
SHA-256 is `8099E3E696983DA3574196C949F42D03C7917EB4D38BA5A02AE97E26867AB42B`.

In cycle-exact WinUAE 6.1 beta 24, the first case reads source word 2
before the second BLTSIZE write. The previously latched destination
word 1 still retires, source word 2 produces no output, and source
words 3 and 4 fill the next two destination addresses. The output of
the old copy never reaches its row-end modulo. CopperScreen previously
completed the full 16-word copy and its modulo before starting the
two-word copy.

For a Copper BLTSIZE write during an Alice A+D area copy without fill,
the engine now reloads the size on the write CCK, after retiring the
accepted transfer. The first available control cycle injects the new
start pulse and resets ZERO. A retained A word feeds the shift latch even
when its result strobe is suppressed. The destination row modulo follows
the completed row of the new copy.
[WinUAE blitter pipeline](https://github.com/tonioni/WinUAE/blob/3d21f8548e44d2d0336f8dde2eb21cac2e097d1c/blitter.cpp)

The Release runner matches 768 destination words across the 24 cases
in the Ascending, Shifted and Descending variants. Shifted uses an A shift
of four. Descending also applies different first and last word masks.
For the Ascending cases captured on lines 64, 76 and 88, all 48 observed
A and D transfers match in channel, address, value and CCK relative
to the second size write. The Zero variant reads `DMACONR=$22C0` in both
emulators after the restarted copy writes two zero words, with the
earlier nonzero destination words intact. The diagnostic suite checks
eight restart positions, the shifted result and the ZERO readback.

The Release solution builds with zero warnings. Engine diagnostics pass
1,639 tests and skip seven optional native cases. The original ZooL 2
Bulberry Hill replay retains all 12 bitmaps through field 9,400. The
P.P. Hammer Trap Dance replay retains all 26 bitmaps through field 7,500.
Both also retain their CPU, hardware and output fingerprints and report
no unsupported features.

#### Restart during bitplane DMA

Add `-FourPlanes` to the Ascending or Descending probe to contend for
the display fetch slots. The Ascending disk SHA-256 is
`07220E8F41D1A7270786F1DBB46A93DB5684D622C8B6F64E5ED5E3C79B5F84AA`.
The Descending disk SHA-256 is
`9E961EEA318756105FF93FDABFB1C81CE4E287340A93FD5F108325CDA41C681E`.

On line 76 the bitplanes delay the first blitter slot after the size
write. WinUAE reads the pending A word in that slot and uses it for
the first output of the restarted copy. CopperScreen previously
injected a second source pulse at the same time and retained the old
destination latch. The restart now reuses the pending A pulse and
clears the destination latch after selecting the transfer for that
control cycle. Transfers already selected to write D retain their
value. The Release runner matches all 512 sampled destination and
guard words across both eight-case probes. The Ascending trace on
lines 64, 76, 82, 88 and 94 matches all 77 observed A and D transfers
in channel, address, value and CCK relative to the second size write.
Four new engine cases exercise the changed slot ordering. All four
fail on `60b2c67` and pass with the correction.

The Release solution builds without warnings. Engine diagnostics pass
1,643 tests with seven optional skips. The ZooL 2 Bulberry Hill replay
retains all 12 captures through field 9,400 and the P.P. Hammer Trap Dance
replay retains all 26 captures through field 7,500. Both retain their
CPU, hardware and output fingerprints.

CPU size writes, BLTSIZH, other active channel combinations and
physical signal timing need separate qualification. In the separate
beam-polling probe, WinUAE reads the last old A word before the second
size write. In CopperScreen a CPU read occupies that output slot and
the old A word is fetched after the size write. The extra guard write
is gone with the bitplane contention correction. The first-pass
readback is `$02C0` in CopperScreen and `$22C0` in WinUAE. The continuous
`-CpuPressure` probe also needs equivalent CPU and blitter bus grants
before comparing the restart's phase behavior. After the beam-polling
probe's first blit has drained, consecutive CopperScreen reads of
`VHPOSR` are seven CCKs apart. The sampled WinUAE read gaps are five
or six CCKs.

#### Restart with a stalled result stage

The continuous `-CpuPressure` probe distinguishes a restart that coincides
with the old result stage from one that can accept the next blitter input
on the write clock. When the pending CPU read stalls the input, the old
result stage survives the size reload. The first available slot selects
the older destination result and clocks the retained stage without
advancing the new row counter. The destination latch continues to clock
while the blitter input stalls. Both old results receive the D modulo
from the reset horizontal counter. The quiet and four-plane controls
retain their earlier results.

The focused engine tests exercise both zero and positive destination
modulo and a four-bit A shift. The initial pressured case matches
WinUAE 6.1 beta 24 in all ten A and D transfers, including their
addresses, values and relative CCKs. The zero-modulo and shifted
disk variants also match that case. Those comparisons use the local
68EC020 prefetch trial to align the CPU data and fetch slots.
Across 256 destination words in the pressure probe, Chip RAM differences
drop from 24 to 9 with the same CPU trial.

On line 82 a source read can be accepted on the BLTSIZE write clock.
When the old destination is already armed, that source input advances
the old shifter before the new startup begins. The two old results
then drain with the reset counter's modulo. Clearing the destination
latch on the write clock lost the first old result and counted the
second toward the restarted copy.

With both changes, all 180 captured A and D transfers across the eight
pressure cases match WinUAE in channel, address, value and relative
CCK. A second regression test supplies the measured CPU grant pattern
and checks the retained destination words. The same CPU trial leaves
four of 256 destination words different in the original Chip RAM snapshot.
Two of those words were written on CopperScreen's first partial test field,
before the Copper list reached its steady scanline schedule.

A follow-up probe clears the destination with a D-only blit near the
start of each field, then runs the same eight cases. Initializing the
sampled words to zero and applying the 89 destination writes from the
retained WinUAE 6.1 beta 24 trace yields a 256-word reference projection.
The Copper68k stream-read trial matches all 256 words at fields 197 and
200. The released Copper68k 1.5.18 and 1.5.19 packages each differ on 27
words in both captures. This compares a fresh CopperScreen run with the
retained reference trace. A fresh WinUAE capture of the field-clear
probe was unavailable after its debugger connection timed out. CPU grant
parity across fields and the startup writes remain open.

The same EC020 trial on the Copper68k 1.5.19 source base again matches
the 256-word projection at fields 197 and 200. It passes 197 selected
CPU tests and 1,655 engine diagnostics, with seven optional engine
cases skipped. Both the released and trial packages reach Bulberry
Hill Stage 1 on the original SPS 0415 disks. Nine of the twelve
captured bitmaps match. In the last frame, a 93,600-sample terrain
and background region is identical. The HUD shows different health
and time, and the player visibility differs. Both runs finish 9,400
fields without an unsupported feature.

#### Restart through BLTSIZH

An Alice A+D fixture compares equivalent Copper restart writes to BLTSIZE
and BLTSIZH at eight positions, from mid-copy through the final output.
The destination is cleared before each field. In a second fixture,
BLTSIZV is set to three rows before BLTSIZE starts a one-row copy.
Cycle-exact WinUAE 6.1 beta 24 produces the same 256 words in all four
sets. The earlier CopperScreen engine matched 194 words in the first
BLTSIZH fixture because it deferred the new size until the old copy
drained. Reusing the Alice restart path fixed the transfer order, but
still matched only 230 words in the stale-height fixture because BLTSIZE
had left the earlier vertical size in place.
[WinUAE combined and split size handlers](https://github.com/tonioni/WinUAE/blob/3d21f8548e44d2d0336f8dde2eb21cac2e097d1c/custom.cpp#L3817-L3868)

BLTSIZE now updates the existing vertical size register storage. For an
active Copper-written Alice A+D copy, BLTSIZE and BLTSIZH schedule the
same restart with the width and height resolved at the write. The
corrected runner matches all 1,024 destination and guard words with
Copper68k 1.5.21. A separate diagnostic build matches all 189 observed
A and D transfers in the stale-height fixture in channel, address,
value, and color clocks relative to BLTSIZH. Engine diagnostics pass
1,706 cases with seven optional native tests skipped.

The original SPS 0415 release reaches live Bulberry Hill Stage 1 gameplay
on the corrected 1.5.21 build. The 11,300-field baseline and corrected
replays match all 15 bitmap, Chip RAM and machine-state captures and all
final fingerprints. The tape moves Zool left through the opening,
collecting pickups and scrolling across the stage. The engine patch also
reproduces the 23,305-field cold replay to the eastern marker at 63%
collected on 7961cd1 with the local EC020 TST package. All four sampled
fields and the final fingerprints match that profile's earlier run.
A longer cold run on the same historical profile reaches the same marker
with 84% collected at field 26,206. The three sampled bitmaps, Chip RAM
dumps, and machine states match the original run byte for byte.
The original P.P. Hammer SPS 2809 disks reach Trap Dance Part Two
in both the baseline and corrected Copper68k 1.5.21 runs on the
PAL A500. All 26 bitmap, Chip RAM and machine-state captures and
all final fingerprints match through field 7,500.

CPU-written starts in the same Alice copy mode reload on the next
color clock. A source transfer that retires on that clock feeds the
retained destination result. Its modulo applies when the result reaches
D, including after the restart startup clocks have expired. Two
regression cases exercise the CPU bus for both size registers. They
check each affected destination at its reference color clock.

When an old D transfer retires on the Alice restart clock with A
next, a second retained D can sample the reset row counter for
destination modulo. The aligned WinUAE 6.1 beta 24 case has a CPU
request waiting when Alice selects that second D. Missing its
modulo puts the two new writes at $16198 and $1619A. With the
correction they reach $161A0 and $161A2 at the same relative
motherboard clocks, +74 and +78. The regression drives the
matching CPU bus requests for both size registers. The two
native fixtures agree with WinUAE on all 64 checked words, and
the repeating warm control matches all 12 captures. The wider
probe retains all 512 words from its prior CopperScreen
capture with published Copper68k 1.5.24. Its WinUAE comparison
remains at 492 of 512 words.

The Release build with this correction and the published
Copper68k 1.5.24 package replays the original SPS 0415 disks
from reset to playable Bulberry Hill Stage 2 at field 34,276.
All 24 bitmap, memory, PCM, machine-state and display captures
match the published control across four fields. Final CPU,
hardware and output fingerprints also match. Engine diagnostics
pass 1,722 cases with seven optional tests skipped.

A repeating PAL A1200 guest with a warm instruction cache matches
WinUAE on the two size writes and all eight A and D transfers when the
CPU leaves the status register alone. With a cold instruction cache,
the second size write follows seven A reads in WinUAE and nine in
CopperScreen. The first instruction fetch after the size write reaches
the chip bus four motherboard clocks later in CopperScreen with blitter
DMA disabled. Changing the four delay instructions from NOP to
`MOVEA.L A0,A0` preserves the respective bus sequence with DMA enabled.
The warm probe with status polling also differs in the CPU read slot.

The instrumented WinUAE 6.1 beta 24 build reproduced both measured
eight-NOP bus schedules. The two-native-clock delay between
consecutive opcode refills accumulates against the four-native-clock
color clock. With zero native clocks carried into the second delay
and two into the third, Alice grants the CPU at +4, +10, +22, +32,
+42 and +52 motherboard clocks from the first size write. With
three native clocks carried into the second delay and one into the
third, the third grant is at +20 and the other grants are the same.
Both schedules occur before the restart write. The combined-size
trace matches all 30 events in the published wide control. The
split-size trace matches all 30 in the published exact-window
control. The private CPU timing trial reproduces the +20 schedule.
The Alice destination regression drives both request sequences
through the restart for each size register and checks the retained
destination writes. Engine diagnostics pass 1,724 cases with seven
optional tests skipped. [WinUAE EC020 refill and chip-bus timing](https://github.com/tonioni/WinUAE/blob/3d21f8548e44d2d0336f8dde2eb21cac2e097d1c/newcpu.cpp#L8318-L8339)

The Release build including the CPU restart correction reproduces the
18,600-field original ZooL 2 replay on Copper68k 1.5.21 through 13%
collected, with exact bitmap, Chip RAM, and machine-state matches at
all three checkpoints. The P.P. Hammer control retains all 26
checkpoints. The historical 7961cd1 profile with the local EC020 TST
package reached the eastern marker at 96% and advanced to 98% after
returning to the western checkpoint.

A later replay with both Alice size-register fixes and a local
Copper68k 1.5.22 build with the EC020 TST operand timing fixes cleared
Stage 1 at 99% and loaded Bulberry Hill Stage 2. The original SPS 0415
disks were mounted in two drives on a PAL A1200 with Kickstart 3.0 and
2 MiB of Chip RAM. At field 34,276 Zool had moved from x8 to x17.875 on
the new map with four health points. The bitmap, machine-state capture
and AGA display capture matched the independently reproduced historical
run. The same 42 Chip RAM bytes differed at fields 9,300, 18,600 and
34,276.

With the published Copper68k 1.5.22, the corrected build reached
38.8125% in a separate Stage 1 run. The P.P. Hammer 7,500-field replay
matched all 78 captures with the published and local TST packages.
The engine diagnostic suite passed 1,715 tests with seven optional
skips. Other active-channel combinations, the cold CPU fetch discrepancy
and physical Alice signal timing remain unverified.

### Bulberry Hill Stage 2 on Copper68k 1.5.24

The [772-input Stage 2 replay](../../CopperMod.Amiga.Lightweight.Runner/Workloads/zool2-sps0415-bulberry-hill-v7.json)
clears Stage 1 at 99% and reaches playable Stage 2 at field 34,276
on the published Copper68k 1.5.24 package. It uses both original SPS
0415 disks on a PAL A1200 with Kickstart 3.0 and 2 MiB Chip RAM. At
the last capture Zool has moved from x8 to x17.875 on the second map
with four health points. The run reports no unsupported features.

All 20 bitmap, Chip RAM, machine-state and AGA display comparisons
match the historical Stage 2 replay with the local EC020 TST package.
The checkpoints are fields 1, 9,300, 18,600, 27,900 and 34,276.
The final bitmap SHA-256 is
`69C01941C633BD01E3F800BA3251EADA3EE86A1F6D269E1C778D9C3173CD1E57`.
The engine, CPU and dependencies match the stock `763393e` Release
build byte for byte. The runner includes a retry for capture writes
after the stock host runner exhausted disk space at field 27,900.
Run the workload for 34,276 fields with `--boot-probe-interval 9300`
and `--boot-probe-extended` to collect the same checkpoints.

The full Stage 2 route and an equivalent late-game replay on WinUAE
remain unverified. In the independent cold-cache fixture on 1.5.24,
the quiet first successor fetch still arrives eight motherboard
clocks after the first size write versus four in WinUAE. A private
CPU trial moved that grant to clock four. Subsequent quiet grants
still arrived at clocks 10, 16 and 20 versus 8, 12 and 16, and the
second size write still arrived at clock 24 versus 20. With blitter
DMA active, the trial restarted at clock 42 versus 40 and accepted
eight A reads before restart versus seven. The published package
continues to use the stock timing.

The [844-input moving-head replay](../../CopperMod.Amiga.Lightweight.Runner/Workloads/zool2-sps0415-bulberry-hill-v8.json)
extends the Stage 2 tape to field 36,164. It retains all 772 earlier
inputs and includes the joystick change at field 35,892. A continuous
run from reset on the published Alice destination-modulo correction
reproduced the paced replay at fields 1, 36,097 and 36,164. The bitmap,
Chip RAM, Slow RAM, PCM, machine state and AGA display capture matched
at all three checkpoints. Zool lands on the first moving head at
36,097 and misses the following jump to the second head. The Stage 2
exit remains unverified.

Use the same PAL A1200 profile and disks with `--frames 36164`,
`--boot-probe-interval 36097` and `--boot-probe-extended`. The bitmap
SHA-256 at field 36,097 is
`CA4057CA3DE378C5C5662D1DD2957B02D62C2949ED329DBBFF122EB002046BF6`.
At field 36,164 it is
`E61E743DE2DE42995FCB2D2560381BAA6FF2F10EDB56B0DC38670E54649DE557`.
The ending CPU fingerprint is `0xA0AFEA6FE17453E2`, hardware is
`0xB6F490BF40EFCADD` and output is `0x591B89FBE4DDA994`.

The [three-head replay](../../CopperMod.Amiga.Lightweight.Runner/Workloads/zool2-sps0415-bulberry-hill-v9.json)
branches from the same route at field 36,115. It lands on the second
moving head at 36,147 and on the third by 36,214. The last capture
shows 12,250 points, 4% collected and one health point. A continuous
run from reset with the unmodified Release runner matched all six
captures at fields 1, 36,147 and 36,214. The Stage 2 exit remains
unverified.

Run with `--frames 36214`, `--boot-probe-interval 36147` and
`--boot-probe-extended`. The bitmap SHA-256 values at 36,147 and 36,214
are `C74B6EB9B0FFD7A69C5F5BD5318AD32B1846A6356EF4801439734A14514E5E94`
and `5F8E7040C552E8834ABE567095EE5E4DDD7EE82CA4A697D20BAAAFA75C081C7D`.
The ending CPU fingerprint is `0xD81FDE2E2D6FB7FC`, hardware is
`0xE96D2B723AAAF850` and output is `0x3B4D1EFDC4CA1FEE`.

### Live A source enable

The `-LiveAEnable` probe changes BLTCON0.USEA in both directions
on D-enabled area blits and covers enabling A with C also active.
CopperScreen previously kept the A enable bit from BLTSIZE, causing
all 12 AGA cases to diverge from WinUAE. USEA now controls whether
the next A slot reads Chip RAM. A read accepted in the address
phase completes at the output phase even if USEA changes in between.

The corrected engine matches WinUAE 6.1.0 beta 23 in 374 transfers
on AGA and 374 on OCS. The comparison covers source and destination
addresses, destination words and relative CCK. The earlier shift,
data and minterm probe sequences also retain their reference results.

The original ZooL 2 wall, P.P. Hammer opening and Banshee first
mission replays matched all 66, 25 and 36 captures, respectively,
and all final fingerprints from the live-shift build. The Release
build completed with zero warnings and the engine diagnostic suite
passed 1,469 tests with seven optional tests skipped.

Uncovered source-only schedules, line-mode data writes, absolute Copper
start timing and physical signal measurements remain open.

### World openings

The original SPS 0415 disk pair reaches Stage 1 of all six worlds in
CopperScreen and cycle-exact WinUAE 6.1 beta 23. The replays use the
PAL A1200 profile above with both disks inserted in release order.
Each later-world replay answers the game's original code-wheel prompt,
enters the game's published stage selector at the title, selects Normal
difficulty and starts as Zool. Both engines show movement, active enemies
and the HUD in the sampled gameplay. [Published stage codes](https://www.whdload.de/games/Zool2.html)

| World | Stage selector | CopperScreen final field | Output fingerprint |
| --- | --- | ---: | --- |
| [Swan Lake](../../CopperMod.Amiga.Lightweight.Runner/Workloads/zool2-sps0415-swan-lake-v1.json) | Default | 12,850 | `0xC5DE6296A9A90397` |
| [Bulberry Hill](../../CopperMod.Amiga.Lightweight.Runner/Workloads/zool2-sps0415-bulberry-hill-v1.json) | `RONSON` | 9,400 | `0x6F95CFB46160F01B` |
| [Tooting Common](../../CopperMod.Amiga.Lightweight.Runner/Workloads/zool2-sps0415-tooting-common-v1.json) | `FUNKYTUT` | 9,800 | `0x5817978FD4854EBB` |
| [Snaking Pass](../../CopperMod.Amiga.Lightweight.Runner/Workloads/zool2-sps0415-snaking-pass-v1.json) | `HISSTERIA` | 9,800 | `0x163470576211A56D` |
| [Mount Ices](../../CopperMod.Amiga.Lightweight.Runner/Workloads/zool2-sps0415-mount-ices-v1.json) | `7SLURP` | 9,800 | `0x00043BC39E46B119` |
| [Mental Blockage](../../CopperMod.Amiga.Lightweight.Runner/Workloads/zool2-sps0415-mental-block-v1.json) | `PLUNGER` | 9,800 | `0x77C0032F29199A86` |

Pass the workload to `--input-script` and set `--frames` to the table
value. Use `--drives 2` with disk 1 in `--disk` and disk 2 in
`--disk1`. The Release runner completed each workload without an
unsupported feature. The replay checks cover the stage openings.
The Swan Lake replay includes treasure collection, scrolling and a wall
climb.

### Retimed world openings

At field 2,000, the `147a9da` replay shows the helmet and backpack
for window 25. The CIA reload build `e2b8789` shows the book pose
for the same window. The prompt on 2fa175b has the same bitmap. The earlier Swan Lake and Mental Blockage input files
stop at the code wheel on `2fa175b`. The retimed inputs answer the
observed challenge with the original wheel and use the game's menus
on the same SPS 0415 disks and PAL A1200 configuration.

Both unmodified `2fa175b` Release replays reproduced the stepped
gameplay bitmaps byte for byte and reported no unsupported features.
Swan Lake shows treasure collection, scrolling and a wall grab.
Mental Blockage shows treasure collection and a wall climb beside
the opening sculpture, with the HUD remaining visible.

Bulberry Hill, Tooting Common, Snaking Pass and Mount Ices also
reached Stage 1 gameplay on `2fa175b`. Those replays update the
wheel response and retain the previous stage selectors and game
controls. The final captures show distinct playfields and the
HUD for all four worlds. Each runner completed its requested
fields without reporting an unsupported feature.

| World | Final field | CPU | Hardware | Output |
| --- | ---: | --- | --- | --- |
| [Swan Lake](../../CopperMod.Amiga.Lightweight.Runner/Workloads/zool2-sps0415-swan-lake-v2.json) | 11,772 | `0xD7C038DB2C49DE29` | `0x816784BBB3A3FFB5` | `0x1E32E52345973485` |
| [Bulberry Hill](../../CopperMod.Amiga.Lightweight.Runner/Workloads/zool2-sps0415-bulberry-hill-v2.json) | 9,400 | `0x9552A27606F2A87A` | `0x86A08409768BB52D` | `0xA21B838C018D5A33` |
| [Tooting Common](../../CopperMod.Amiga.Lightweight.Runner/Workloads/zool2-sps0415-tooting-common-v2.json) | 9,800 | `0x98C01F907E997E69` | `0x8471D4B7DA4AFBA5` | `0xDD108B91B905CB94` |
| [Snaking Pass](../../CopperMod.Amiga.Lightweight.Runner/Workloads/zool2-sps0415-snaking-pass-v2.json) | 9,800 | `0x3E0C6FC9316962F1` | `0x419968AB393B785F` | `0xD6046F5E824CB23B` |
| [Mount Ices](../../CopperMod.Amiga.Lightweight.Runner/Workloads/zool2-sps0415-mount-ices-v2.json) | 9,800 | `0xEF7DAC35C240D789` | `0x498330F76AD9C881` | `0xCB51F713C663DE9C` |
| [Mental Blockage](../../CopperMod.Amiga.Lightweight.Runner/Workloads/zool2-sps0415-mental-block-v2.json) | 9,800 | `0x8934C4D7521BE35C` | `0x8B0B5E9320F1EF65` | `0x2DFD7A9367FE08B4` |

The floppy revision `667fdb9` presents a different wheel challenge
from the one recorded by Bulberry Hill v2. The
[v3 replay](../../CopperMod.Amiga.Lightweight.Runner/Workloads/zool2-sps0415-bulberry-hill-v3.json)
answers the observed challenge with the original wheel and retains
the stage selection and gameplay inputs. On `7118ed0` with
Copper68k 1.5.19, the unmodified Release runner matched the stepped
bitmap and Chip RAM at field 9,400 with all 42 inputs. The bitmap
matches 566,708 of 568,408 RGB pixels from the earlier published-core
replay. The final CPU, hardware and output fingerprints are
`0x529A1AA55A9EB619`, `0x0C6AC86B0D718040` and `0xACC061F879C947A7`.
The runner reported no unsupported feature.

The stepped Bulberry Hill continuation on the updated floppy timing
scrolls through the electrical hazard area and collects tokens. The HUD
retains the score and collected percentage across a respawn. At field
11,258 it shows a score of 410, 5% collected and two lives remaining.

The unmodified `30bca13` Release runner with Copper68k 1.5.19 replayed all
106 inputs and matched the stepped bitmap and Chip RAM at fields 1,
9,400 and 11,258. At the last field the bitmap SHA-256 is
`E1D667239AF8FDBAF9FBAA30F7C5C3405389D293364EBF6BEA3B230348946C86`
and the Chip RAM SHA-256 is
`CA766CD1755AD829EC326CF1E5D1387F7314A6C946CF166A1A86ACB6F979293F`.
The CPU, hardware and output fingerprints are `0xBDDB2DCB05FAAB2D`,
`0xC70B4F3B3BE30AD2` and `0xF9FDF53075EBC9DB`. The runner reported no
unsupported features. Use `--frames 11258 --boot-probe-interval 9400`
with the boot probe. The full stage exit remains open.
[Bulberry Hill gameplay replay](../../CopperMod.Amiga.Lightweight.Runner/Workloads/zool2-sps0415-bulberry-hill-v4.json)

The next continuation passes the hanging light, collects a token beside
the vertical column and moves into the next electrical hazard area.
At field 11,861 the HUD shows 460 points, 6% collected and two lives.
The unmodified `d26bcb0` Release runner with Copper68k 1.5.19 replays the
130 inputs and matches the stepped bitmap and Chip RAM at field 11,861
byte for byte. The bitmap SHA-256 is
`707B9C5CEA0C180FB822D806CF4DAD6A2FDE7A1B771617EC2A229D9D20476200`
and the Chip RAM SHA-256 is
`4B5BE53020CDB977A940ADDC7A3BCA0CA53A150011F0E0F6C8F15687956B35B3`.
The CPU, hardware and output fingerprints are `0xAAC0A221C0F522C6`,
`0x671D6E193D702A2F` and `0xA81DF9B48B1667EB`. The runner reported no
unsupported feature. Capture the checkpoint with
`--frames 11861 --boot-probe-interval 11861` and the boot probe.
[Bulberry Hill electrical hazard replay](../../CopperMod.Amiga.Lightweight.Runner/Workloads/zool2-sps0415-bulberry-hill-v5.json)

The unmodified `7961cd1` Release runner with Copper68k 1.5.20
completed the same 130-input replay and reproduced the field 11,861
bitmap byte for byte. The HUD still shows 460 points, 6% collected
and two lives. The final cycle is 1,685,377,274. The CPU, hardware and
output fingerprints are `0xF977BDE8BC2B3B9E`, `0x9BD9DF01CF3EECEF`
and `0xDB55BEC7078A8EE3`. The Chip RAM SHA-256 is
`B79B33F32D30481D106769D8689D0367D3343F74E2CDDDE68E8428549E5B3B5C`.
The runner reported no unsupported feature.

An independent WinUAE 6.1 beta 24 run used the same SPS 0415 disks
and cycle-exact PAL A1200 profile. From a saved title screen it entered
`RONSON`, selected Zool on Normal and started Bulberry Hill Stage 1.
At the idle gameplay checkpoint, all 154,880 playfield pixels match
the `d26bcb0` replay at field 9,300. Sample WinUAE x=74–713 and even
y=64–546 against CopperScreen x=516–1794 in steps of two and y=58–299.

The WinUAE run then replayed the joystick transitions from the
gameplay tape, scrolled into the electrical hazard area and reached
the hanging light with 630 points, 7% collected and three lives. A
further joystick sequence crossed the electrical hazard and reached
the passage beyond it. The two runs ended with different actor positions,
scores and life counts.

The next comparison stopped WinUAE at Kickstart's level-3 interrupt
entry on each vertical blank and checked the reported field before
sampling the screen and game RAM. With the original scheduling, the
game's latched direction and Fire word at `$051AF0` changed one
field later in WinUAE. The projectile, movement counter and position
also changed one field later. Advancing the WinUAE input sequence by
one field brings the sampled input, projectile word, movement counter,
player x/y and camera y into agreement across all 31 sampled fields.
[WinUAE debugger input sequences](https://github.com/tonioni/WinUAE/blob/master/gdb_monitor.cpp#L3373-L3412)

The correction removes all 56,896 playfield pixel differences at
field 9,465 and all 63,134 at field 9,470, where the camera scrolls
during the first jump. All 154,880 playfield pixels also match at the
sampled fields 9,462, 9,480, 9,490, 9,500 and 9,520. Other captures
still differ in parts of the scene and HUD.

The [upper-passage replay](../../CopperMod.Amiga.Lightweight.Runner/Workloads/zool2-sps0415-bulberry-hill-v6.json)
adds 33 inputs to the electrical hazard replay. CopperScreen crosses
to the west wall, jumps back toward the hanging light and reaches
the upper passage with 655 points, 8% collected and two lives. The
unmodified `7961cd1` runner matches the stepped bitmap, Chip RAM
and machine-state snapshot at field 12,469 byte for byte. The bitmap
SHA-256 is `A48D730AF0754177BF39F73377BA0B1B2C46B8F3F01B61744BC5C53A0D63B131`.
Use `--frames 12469 --boot-probe-interval 9300` with the boot probe.
The runner completed all 163 inputs with no unsupported feature.

The longer WinUAE run with the same input adjustment matches all
154,880 playfield pixels at field 9,600. By field 9,800 the latched
input still agrees, but the actor's position differs in game RAM.
At field 12,469 WinUAE shows 665 points, 7% collected and two lives
during a fade. The full stage exit remains unverified.

The per-field comparison from the imported WinUAE checkpoint matches
all 154,880 playfield pixels at fields 9,690 through 9,694. In that
comparison the first position difference is at field 9,694 while both
games hold left.
CopperScreen writes player x `$0BA0` to `$051AD4`. WinUAE retains
`$0BA5` until the following field. At the vertical blank WinUAE is
still at `$03490E` in the object-drawing loop. It is in the same loop
again at field 9,698, where it retains x `$0B95` while CopperScreen
reaches `$0B89`. A separate WinUAE replay that stops only on three
selected guest vertical-blank counter writes reproduces both delayed
positions. The visible difference first appears at field 9,695.

Across the six paired intervals ending at fields 9,689 through 9,694,
the number, order and values of the `BLTSIZE` writes agree. In the
last interval, the span from the first to the 48th write is 62,092
color clocks in the WinUAE write-watch trace and 41,381 in the
CopperScreen bus-grant trace. The first five repeated A+D copies
use `BLTCON0=$09F0`, `BLTCON1=$0000` and `BLTSIZE=$1001`.
Their start intervals are 204–207 color clocks in WinUAE and
175–184 in CopperScreen. The busy-loop read stops in WinUAE are
58–64 color clocks apart, while CopperScreen's repeated accepted
reads are typically 20 apart in the same sequence. WinUAE reports
instruction stops rather than the individual transfer slots, so
these observations leave the exact arbitration difference open.

The game's poll loop reads CIA-A PRA at `$BFE001` twice per iteration
before sampling the busy bit. The corresponding program bytes agree
in the two engines. The WinUAE comparison from the imported checkpoint
has `CACR=$00000000`. CopperScreen's CIA and blitter trace shows
`CACR=$00000001` throughout the sampled interval. The two CIA reads
in a game poll iteration are five color clocks apart in CopperScreen
and 16–20 apart in WinUAE's instruction-stop trace. This timing
comparison paired different instruction-cache settings.
[WinUAE CPU state format](https://github.com/tonioni/WinUAE/blob/master/newcpu.cpp#L7290-L7311)

The [standalone polling probe](../../scripts/generate-blitter-poll-probe.ps1)
starts eight 64-row A+D copies with the display DMA off. Its
`-Uncached -CiaPaced` variant adds two CIA-A PRA reads and three
NOPs to each busy poll. Boot the generated ADF with the same PAL
A1200 profile. Chip RAM at `$040000` holds eight triples of
big-endian words containing the beam position before the start,
the poll count and the beam position after the last poll. The
completion marker is `$BEEF` at `$0401FE`.

All 512 copied words have the expected value in both engines for
all four variants. The number of polls per copy is:

| Variant | CopperScreen | WinUAE 6.1 beta 24 |
| --- | ---: | ---: |
| Default cache setting | 17–18 | 20–21 |
| `-Uncached` | 7–8 | 6–7 |
| `-BlitterPriority` | 2 | 2 |
| `-Uncached -CiaPaced` | 3 | 3 |

The CIA-paced probe still records different beam positions. Its
poll counts match and the larger gap during the game's rendering
remains open. The standalone captures are in `standalone-ad-poll/`
under the local bus-trace evidence.

The local per-field comparison and timing traces are under
`bulberry-hill-gameplay-reference-b24-input-phase-collision-fine/`
and `bulberry-7961cd1-collectible-bus-trace/`. The diagnostic
CopperScreen trace reproduces the uninstrumented bitmaps at
fields 9,690 and 9,706.

### Matching the instruction-cache setting

The older WinUAE title checkpoint stores `CACR=$00000001`. Restoring
it in beta 24 and immediately saving again produces
`CACR=$00000000` at the same guest PC. WinUAE beta 24 booted cold
from the original disks, passed the game's wheel and entered Bulberry
Hill with the cache enabled. A fresh title checkpoint and a fresh
stage-entry checkpoint each retain `CACR=$00000001` across a restore.
The final gameplay checkpoint also retains that setting.

The comparison from the fresh stage entry aligns all 154,880 pixels
at the idle anchor. The player x values at fields 9,694 and 9,698
now agree at `$0BA0` and `$0B89`. The two one-field delays seen in
the imported-checkpoint run are absent. One-field position differences
at 9,700, 9,701 and 9,703 converge by field 9,704. At field 9,800 the
input, projectile, movement counter, player coordinates and camera y
agree, along with 153,348 of 154,880 playfield pixels. By field 10,000
the player coordinates differ again with the same latched input.
The full stage exit remains open. The fresh WinUAE captures and
comparison are in `bulberry-hill-gameplay-reference-b24-cold-cacr/`.

### Restarting AGA bitplane DMA inside the fetch window

At the stationary Bulberry Hill start, the preceding build shifted the
parallax background 16 lores pixels to the left. The Copper clears
bitplane DMA during the terminal fetch group on line `$39` and
re-enables it after DDFSTRT on line `$3A`. WinUAE reads BPL2 at
`$1553E8` in the resumed group and applies modulo `$FFFC`, so the
next line starts at `$1553E6`. CopperScreen omitted the resumed
group and started the next line one word ahead.

Alice now latches the DDF window independently of the DMA gate.
The gate settles two CCKs after DMACON is written. A rising gate
inside the open window starts the sequencer on the following CCK.
When the gate falls, the fetch counter can still reach its stop
phase during the next two CCKs. A paired probe holds the enable
write fixed and varies the accepted disable write. The retained
phase determines whether the restart has one terminal group or
a full group followed by a terminal group. Focused tests check
the restart slot, BPL2 address and modulo in both cases.
[WinUAE DDF and bitplane start logic](https://github.com/tonioni/WinUAE/blob/6ae6fb6b84bb9517e0245a80fc9bdca1a8580dde/custom.cpp#L9383-L9501)

At CopperScreen field 9,400 all 154,880 sampled playfield RGB values
match the independent stationary WinUAE capture. The coordinate map
takes stock x=58–697 and even y=62–544 to CopperScreen `2*x+400`
and `y/2+27`. The HUD matches 8,722 of 8,960 samples at the two
capture times. A steady-state dual-playfield probe also matches all
8,896 samples across the 16 even-plane delays. The later stages and
physical A1200 timing remain unverified.

The [AGA refresh collision probe](../../scripts/generate-aga-refresh-collision-probe.ps1)
reproduces the four-plane late enable seen at field 7,222 of the
SPS 0415 Bulberry Hill replay. Boot both generated disks with
Kickstart 3.0 on a PAL A1200 with 2 MiB of Chip RAM.

```powershell
./scripts/generate-aga-refresh-collision-probe.ps1 -Path refresh.adf
./scripts/generate-aga-refresh-collision-probe.ps1 -Path earlier-modulo.adf -EarlierOddModulo
```

The second disk changes BPL1MOD from `-44` to `-56` on raster
`$39`. Both disks program `-44` and the same BPL1 and BPL3
pointers on raster `$3A` before enabling DMA. In WinUAE 6.1
beta 24, the merged refresh register values on raster `$3B`
are `$014` at CCK `$03` and `$110` at CCK `$05`. The first
ordinary BPL3 read then returns `$AAAA` from `$07FFF8` on the
first disk and `$CCCC` from `$07FFEC` on the second. The BPL1
read returns `$F0F0` from `$080022` on both. Plane 1 appears red
and plane 3 green. The two 720×568 WinUAE screenshots differ
only on rows 64 and 65, which show the doubled diagnostic line.
The comparison works from the screen without an emulator
debugger. The expected pattern on physical Alice remains open.
[WinUAE refresh and bitplane output](https://github.com/tonioni/WinUAE/blob/6ae6fb6b84bb9517e0245a80fc9bdca1a8580dde/custom.cpp#L11795-L11853)

In the earlier ZooL 2 timing experiment, holding the bitplane
sequencer at the odd-length rollover moved the last BPL1
request onto a refresh slot. The CPU's first differing transfer
was a write to `$053268` that completed four motherboard clocks
earlier. The next differing read was VHPOSR, `$2569` in the
experiment and `$256B` in the baseline. The game incorporated
that value into two Chip RAM words. The field 7,222 bitmaps matched.

CopperScreen now reproduces both pointer and data sequences.
Alice holds the fetch counter across the odd-length rollover.
When a bitplane request meets refresh, refresh supplies the RAM
address and the existing modulo in that address phase survives.
The horizontal strobe advances the pointer without loading new
bitplane data. When the register selection still addresses a
bitplane data register, the refresh read loads the data and the
pointer retains the refresh address. This explains why the
earlier BPL1MOD write affects BPL3 and leaves BPL1's read intact.
[WinUAE fetch clock and refresh transfer](https://github.com/tonioni/WinUAE/blob/3d21f8548e44d2d0336f8dde2eb21cac2e097d1c/custom.cpp#L12068-L12263)

A six-plane PAL A1200 probe sets DDFSTRT to `$D4` and DDFSTOP
to `$FC`. The stop comparator never matches on a 227-CCK
line. The DDF latch remains open after the hard limit stops the
burst. Across the next line, all 150 bitplane fetches agree
with WinUAE 6.1 beta 25 by plane, address and relative timing.
A delayed DDFSTRT write isolates a short burst at the end of
the first visible line. With reset REFPTR and two programmed
addresses, all 21 ordinary fetches in each compared window
match. The two tagged variants also match the ordinary BPL3
and BPL1 words after the refresh collisions. The comparison
uses the guest VHPOSR reading to align the three-CCK difference
between the engines' trace coordinates.

The original Lemmings 3 SPS 0625 disks completed the published
Egyptian Level 1 replay on the PAL A1200 profile. All 20
lemmings survived. The field 16,945 results bitmap matches
the published checkpoint byte for byte with SHA-256
`787E1107C6C641901416BA1380A30E7B79517F3886EEFEFF322845D9F24D7B1D`.
The run produced real PCM and reported no unsupported feature.
The Release solution built without warnings, and the engine
diagnostics passed 1,726 tests with seven optional skips.

The original ZooL 2 SPS 0415 disks reached the code-wheel
prompt with torso 6 and legs 8 in window 26. The original
wheel gives `09`. Entering that answer reached the title at
field 4,200 and the options at 6,300. By field 10,500 ZooL
was moving and firing in the opening Bulberry Hill stage.
The [844-input replay](../../CopperMod.Amiga.Lightweight.Runner/Workloads/zool2-sps0415-bulberry-hill-v9.json)
continued to the published Stage 2 checkpoint at field 36,214 on
`41a11f8`. The final bitmap, Chip RAM dump, empty Slow RAM dump,
PCM and machine snapshot match the published captures byte for byte.
The bitmap SHA-256 is
`5F8E7040C552E8834ABE567095EE5E4DDD7EE82CA4A697D20BAAAFA75C081C7D`.
The run produced nonzero PCM and reported no unsupported feature.

The [NTSC long-line probe](../../scripts/generate-ntsc-line-latch-probe.ps1)
isolates the length of the rollover line. Boot it with Kickstart 3.0 on
a PAL A1200 with 2 MiB of Chip RAM.

```powershell
./scripts/generate-ntsc-line-latch-probe.ps1 -Path line-32.adf
./scripts/generate-ntsc-line-latch-probe.ps1 -Path line-33.adf -SwitchLine 33
./scripts/generate-ntsc-line-latch-probe.ps1 -Path field-carry.adf -AcrossFields
```

At chip address `$70000`, the boot block records a marker, VPOSR and
VHPOSR for each sample. Marker `$600D` ends the records. A switch from PAL
to NTSC on raster 32 or 33 leaves the current line at 227 CCK and starts
the next line at 228 CCK. LOLDIS takes effect at the next horizontal
boundary. VPOSW clears LOL on the current line. An odd-length NTSC field
carries the alternating phase across its vertical boundary. VPOSR keeps
the fitted PAL Alice identifier during the timing switch.

The Release engine matches all 52 full VPOSR samples and corresponding
VHPOSR vertical bytes from WinUAE 6.1 beta 24. The CPU polling loops reach
the read at different horizontal positions. The probe covers fixed beam
timing. Programmable beam timing and physical hardware are unverified.
[WinUAE VPOSR and VPOSW](https://github.com/tonioni/WinUAE/blob/6ae6fb6b84bb9517e0245a80fc9bdca1a8580dde/custom.cpp#L2407-L2475)
[WinUAE horizontal rollover](https://github.com/tonioni/WinUAE/blob/6ae6fb6b84bb9517e0245a80fc9bdca1a8580dde/custom.cpp#L11033-L11046)

The PAL A1200 SPS 0415 Bulberry Hill replay through field 11,861
retained both captured bitmaps, Chip RAM dumps and machine snapshots.
Its final CPU, hardware and output fingerprints are
`0xAAC0A221C0F522C6`, `0x671D6E193D702A2F` and `0xA81DF9B48B1667EB`.

The [130-input Bulberry Hill replay](../../CopperMod.Amiga.Lightweight.Runner/Workloads/zool2-sps0415-bulberry-hill-v5.json)
also matches across the Paula change. The same diagnostic runner with
the `443e570` and `b9cd777` Release engine assemblies matches the
complete framebuffer, PCM and board cycle for every one of the
11,861 PAL fields. The final bitmap, Chip RAM, machine snapshot and
AGA display state also match the earlier PAL Alice qualification.
Both runs finish at board cycle 1,685,377,234 with the fingerprints
above. The SHA-256 field records are in
`artifacts/paula-output-field-probe/buffered/zool2-pal-*/`.

Sqrxz v1.2 reached the title at field 1,425 at normal disc speed on
both CD32 profiles. PAL retained its captured state byte for byte.
NTSC reached the title with different timing and a different phase
of the title animation. A CD32 Play button press after field 1,450
opened the title menu on both profiles. Engine diagnostics passed
1,673 tests and skipped seven optional native tests.

The Banshee mission openings, Lemmings 3 Egyptian scroll, RoboCop 3
gyropack and P.P. Hammer movement replays retained their final CPU,
hardware and output fingerprints and all 587 paired bitmap captures.
Sqrxz reached its v1.2 title by field 1,425 on PAL and NTSC CD32.
The Release solution built with zero warnings. Engine diagnostics
passed 1,603 tests with seven optional skips, and all 184 disk tests
passed. One host ROM-guidance assertion and two desktop launch assertions
failed identically on the preceding build.

## P.P. Hammer and His Pneumatic Weapon

The original SPS 2809 disk passed the disk-operation screen, played the
intro and entered Level 1 on CopperScreen `61e2d42` and cycle-exact WinUAE
6.1 beta 23. The early 2,100-field probe had ended while disk loading was
still in progress. An 8,000-field replay used brief port 2 fire presses to
advance the prompts. It completed without an unsupported feature report.

The CopperScreen field 6,450 capture and WinUAE's opening-room capture match
86,362 of 86,664 RGB samples from the playfield at CopperScreen x=260–887,
y=80–217. For each sample, WinUAE x is `x - 198` and its double-height y is
`2 * y - 54`. The differences are confined to the animated flames, player
outline and pickup. These are captures from different gameplay fields.

A second 7,200-field CopperScreen replay moved and jumped through the room,
picked up items and used the hammer. The score reached 100 and the camera
scrolled as the player moved. The WinUAE replay also showed movement,
jumping, item collection and scrolling. Both replays showed the animated
flames and running countdown. The CopperScreen replay ended with CPU
fingerprint `0x29F2B9E8C02194C4`, hardware `0x652E5424481AC45A` and output
`0x5253696AB2B81319`, with no unsupported feature report.

The opening-room capture SHA-256 hashes were
`36B3D7687C628514B372D6EF6CADB36BACE3EBA5FADDBAF6D32582ECBFE91BD0`
for CopperScreen and
`73D8A3CBC93A2724D607D6631DA93ABCCABC1F93A27DB1C8E5F51C27A1AD4DA5`
for WinUAE. The opening-room comparison required no emulator change. The
historical WinUAE timing note identifies a broad CPU and blitter improvement.
[WinUAE P.P. Hammer history](https://github.com/tonioni/WinUAE/blob/6ae6fb6b84bb9517e0245a80fc9bdca1a8580dde/od-win32/winuaechangelog.txt#L19736-L19741)

### Castlemaster and the ice room

The same original SPS 2809 disk loaded level 2, Castlemaster, in
CopperScreen `f13a116` and cycle-exact WinUAE 6.1 beta 23. The replays
used the game’s name and password prompts with player name `HAMMER`
and password `UDICGRAJ`. The CopperScreen input starts the name at field
2,950 and the password at field 3,220, with keys 14 fields apart.
Port 2 fire advances the prompts at fields 2,750, 3,050 and 3,400,
then starts play after disk loading.
[Published level codes](https://manuals.plus/m/20b7a97d11212a193646ac40a312191e3e24a6a49630ad30e22bf2e0d259aa58.pdf)
· [Amiga Computing correction for the player name](https://amigaland.com/dataz/press_magazine/Amiga_Computing/PDF_TXT/Amiga_Computing_Issue_040_1991_Sep.pdf)

At CopperScreen field 5,700, 86,638 of 86,664 playfield RGB samples
match the independent WinUAE capture using the opening-room coordinate
mapping. The status region matches 13,426 of 13,816 samples at rows
58 through 79. Animation positions and countdown values differ between
the captures. The 7,200-field CopperScreen replay moved through the
room and collected a pickup, raising the score to 10. It ended with
CPU `0xC0D4505B618D84E1`, hardware `0x3DF27FC578695A57` and output
`0xFC7AECABC09D609D` and reported no unsupported feature.

Changing the password to `RVJBTFHH` loaded level 30 in both emulators.
At CopperScreen field 5,700, the ice room matches 86,242 of 86,664
playfield samples and 13,370 of 13,816 status samples in an independent
WinUAE capture at a different countdown value. The CopperScreen replay
then moved and jumped through the room while the camera scrolled. Its
final field 7,500 fingerprints were CPU
`0xCA10C5947634AF96`, hardware `0x56905E1DA6F54047` and output
`0x0EDAD125AA9D132E`. It reported no unsupported feature. Other rooms
and physical A500 timing remain unverified.

### Trap Dance (Part Two)

The original SPS 2809 disk reaches level 62 in CopperScreen
`0b254e4` and cycle-exact WinUAE 6.1 beta 23. The replays enter
`HAMMER` and the published password `IERBDSGD` at the game's prompts.
[Published level codes](https://manuals.plus/m/20b7a97d11212a193646ac40a312191e3e24a6a49630ad30e22bf2e0d259aa58.pdf)

At CopperScreen field 5,700, all 86,664 sampled RGB values in the
opening playfield match the independent WinUAE capture with the
same camera position. The same coordinate map used for level 2
matches 13,608 of 13,816 HUD samples. The differences are confined
to the countdown, which reads 796 and 798 at the two captures.
Both engines show movement and camera scrolling. The CopperScreen
replay also reaches the trap, loses a life and resumes gameplay.

Use the [level 62 input script](../../CopperMod.Amiga.Lightweight.Runner/Workloads/pp-hammer-sps2809-trap-dance-v1.json)
with the PAL A500 configuration and `--frames 7500`. The final
fingerprints are CPU `0x6B2088970BB725B0`, hardware
`0xB705B1EB9798011A` and output `0xD3678C8B33ADA01C`.
The runner reports no unsupported feature. Completion of the
room and the intermediate levels remain unverified.

On `2fa175b`, the same original disk and input script still reach Trap
Dance, scroll through the room, lose a life at the trap and resume play.
All 26 captures through field 7,500 match `0b254e4` byte for byte,
including the field 5,700 opening used for the WinUAE comparison.
The CPU, hardware and output fingerprints are
`0xBE7EE7F1FAC2048E`, `0x9616A680D4C3600A` and
`0xAE01B76C728341FF`. The runner reported no unsupported feature.

With published Copper68k 1.5.19, all 26 bitmaps through field 7,500
match the local MOVE.L timing trial. Chip RAM matches at 23 checkpoints.
The three differences occur at fields 300, 600 and 1,200. The field
5,700 opening still matches all 86,664 playfield samples from the
WinUAE capture. Its 208 differing HUD samples fall within the
countdown digits.

The [extended replay](../../CopperMod.Amiga.Lightweight.Runner/Workloads/pp-hammer-sps2809-trap-dance-v2.json)
crosses three gaps, collects the scroll and descends into the slot.
It reaches the loss-of-energy message after landing on the lower
spikes. Use the same PAL A500 and original disk with `--frames 8334`.
The unmodified `7a3ebe9` Release runner reproduced the stepped
bitmap and Chip RAM byte for byte with all 79 inputs. The CPU,
hardware and output fingerprints are `0x962FF28026DE242A`,
`0xD9B9016FC73A19EE` and `0xEC559286D777B16F`. The room exit
remains unverified.

After the floppy timing change in `667fdb9`, the same 79 inputs
produce 28 of the 29 earlier bitmaps. The 1,046 changed pixels at
field 5,400 belong to the start prompt. The field 8,334 bitmap,
Chip RAM and final CPU and hardware fingerprints match. The run's
output fingerprint is `0x742784DA61DA1ED2`.

The OCS Denise display-window change `960bebf` retains all 29 bitmaps,
all 29 Chip RAM captures, and all three final fingerprints from that
floppy-timing replay. This comparison used the unmodified `30bca13`
Release runner with Copper68k 1.5.19.

The [lower-corridor replay](../../CopperMod.Amiga.Lightweight.Runner/Workloads/pp-hammer-sps2809-trap-dance-v3.json)
uses 201 inputs on the same PAL A500 and original SPS 2809 disk.
It includes practice deaths, then crosses the upper spike shafts and
descends to the lower corridor at field 13,446. The room exit remains
unverified. Use `--frames 13446` with `--boot-probe <directory>` and
`--boot-probe-interval 3000`.

The `7a3ebe9` and `30bca13` Release runners with Copper68k 1.5.19
match the stepped final bitmap and Chip RAM. All six paired bitmaps
match. Chip RAM differs at fields 3,000 and 6,000 and matches at the
other four checkpoints. The final CPU and hardware fingerprints match
at `0x336A00D98E8EB971` and `0x4E5346161FDD5712`, respectively. The output
fingerprints are `0x2F125DD8BC2F235D` and `0xF2D887BAF75E7144`,
respectively. Both runners report no unsupported features.

The Release engine from `636b401`, which includes the PAL OCS
first-field change `49592d8`, completed the same 13,446-field replay.
All six bitmaps and Chip RAM captures match `30bca13`. From field
3,000 through the lower corridor at 13,446, the sampled machine
states match with a constant offset of 47,410 motherboard cycles
in the elapsed cycle count. The final CPU, hardware and output
fingerprints are `0xA805F4D671E861DF`, `0x512FB64DF8FCD202` and
`0x5F8055C60903C232`. No unsupported feature was reported.

The [ladder replay](../../CopperMod.Amiga.Lightweight.Runner/Workloads/pp-hammer-sps2809-trap-dance-v4.json)
extends the route with 224 inputs from boot. It crosses the lower
corridor, jumps onto the hanging ladder at field 13,766 and reaches
the passage above it. Leftward input stops at the red lock by field
13,957 with one life remaining. This replay ends at the lock. Use `--frames 13957` and `--boot-probe-interval 13766`
with the same original disk and PAL A500 configuration.

The unmodified Release engine from `636b401` reproduces the stepped bitmap
and Chip RAM at both fields. The final bitmap SHA-256 is
`DC1520C21433D5D10807EBA703DE3A31D03986CF8F42B79E61212030C1ED97CD`.
The final CPU, hardware and output fingerprints are
`0x71E2325497EBAE7B`, `0xBF6D0C1E9C8210AF` and
`0x4D0E124E142335B8`. No unsupported feature was reported.

#### Surface route and red lock

The [red-lock replay](../../CopperMod.Amiga.Lightweight.Runner/Workloads/pp-hammer-sps2809-trap-dance-red-lock-v1.json)
uses 186 inputs from boot with the same original SPS 2809 disk and
PAL A500 profile. It crosses the upper gaps and climbs the hanging
ladder at field 7,666. A falling block forms the foothold by 8,192,
and drilling the cracked floor exposes a blue potion that is in
inventory at 8,491. The return route uses the potion to reach the
ladder, then uses the fallen block to jump into the red-key alcove.
It collects the key at field 8,826 and uses F1 at 8,969. At field
9,042 P.P. Hammer is on the far side of the opened lock with five
lives and 21 treasures still to collect.
[Independent level recording](https://www.youtube.com/watch?v=pY20HIjkWBk&t=50s)

The `1667da7` Release runner matches the stepped bitmap and Chip RAM
at fields 8,192 and 8,491 with the corresponding input prefix. With
the full replay and `--frames 9042 --boot-probe-interval 8826`, it also
matches both captures at 8,826 and 9,042 byte for byte. The final
CPU, hardware and output fingerprints are `0xF5A00A963233E1C3`,
`0x7868B0A4C5042502` and `0xB768221D07932C04`. It reports nonzero
PCM and no unsupported feature. The Release solution build passed
with zero warnings. Engine diagnostics passed 1,674 cases with
seven optional skips.

The [yellow-key continuation](../../CopperMod.Amiga.Lightweight.Runner/Workloads/pp-hammer-sps2809-trap-dance-yellow-keys-continuation.json)
replaces the inputs from field 9,006 onward. Append its 19 events
to the first 184 red-lock events. P.P. Hammer jumps the gap beyond the
open lock and crawls under the stone to collect the first yellow key by
field 9,130. The remaining potion boost reaches the ledges below the
second key, which is in inventory at field 9,259. The `1667da7` Release
run matches both bitmaps and Chip RAM with `--frames 9259` and
`--boot-probe-interval 9130`. Final fingerprints are `0x7042F014B4E37349`
for CPU, `0x1B1DEA52B63149CE` for hardware and `0x5450C40350F70D79`
for output. The treasure counter still reads 21.


A separate replay used the first 69 events through field 6,242.
The unstepped and stepped runs with the same runner binary match
the bitmap, Chip RAM and machine-state files at 6,113 and 6,242.
Stock `30bca13` first differs from that control at the 6,113 capture
in two Chip RAM bytes, at `$3318D` and `$3321D`, with the bitmap and
board cycle equal. Stock `7a3ebe9` and a `667fdb9` diagnostic build
with the earlier READY delay both reproduce the stepped Chip RAM.
The earlier-delay diagnostic and `7a3ebe9` still have different floppy
bit positions. All variants match Chip RAM again at 6,242. The
room exit and physical A500 timing remain unverified.


#### Kickstart timing with Copper68k 1.5.17

Changing only the Copper68k package from 1.5.16 to 1.5.17 in a paired
PAL A500 replay reproduces the difference from the earlier record.
The 1.5.16 replay matches all 26 older captures and the final
fingerprints. With 1.5.17, the only different capture is field 2,700,
where the intro hammer impact is in a different animation phase. The
gameplay captures from Trap Dance, including field 5,700 and the
recovery from the trap, match the older replay.

The first timing difference occurs in field 17, before the game
starts. Kickstart 1.3 writes the slow RAM clear loop's longword as
two words with `MOVE.L D2,(A0)+` at `$FC060E`. When refresh delays
the second write, 1.5.17 fetches the fall-through word at `$FC0612`
in the MOVE's refill phase. Version 1.5.16 defers that read to the
following `DBF`. The taken branch takes 10 CPU clocks in this slot
with 1.5.17 and 12 with 1.5.16.
[Copper68k refill correction](https://github.com/ilehtoranta/CopperMod/commit/dcf353c266c07e1dc775c67f1d0a5ca3d9e7006d)

WinUAE 6.1 beta 24 also fetches `$FC0612` after the low-word write,
before the two taken-branch refills. In a refresh-aligned sample
of the same loop clearing Chip RAM in WinUAE, the next destination
write falls one CCK later than the 1.5.17 result in CopperScreen
and one CCK earlier than the 1.5.16 result.
[WinUAE cycle-exact MOVE.L implementation](https://github.com/tonioni/WinUAE/blob/3d21f8548e44d2d0336f8dde2eb21cac2e097d1c/cpuemu_13.cpp#L19300-L19351)

A local Copper68k trial makes the longword store retire at the
final refill's transfer edge. The following branch can advance
once that bus phase has completed. Standalone ROM loops match
WinUAE across 430 samples writing Chip RAM or slow RAM, including
refresh-delayed low words. Comparison aligns the refresh strobes
and accounts for the one-CCK ROM trace timestamp offset measured
without contention. The Chip RAM instruction-fetch control
matches 182 samples and retains the earlier native trace.
The full Copper68k candidate suite passed 5,773 tests with
109 skipped. The corresponding engine diagnostics passed 1,655
tests with seven optional tests skipped.

The trial completes the 7,500-field P.P. Hammer replay with all
26 bitmaps matching 1.5.17. RoboCop 3 with the dongle fitted
reaches the pursuit through field 16,800 and responds to the
suspect and cockpit camera inputs. The unplugged control shows
Access Denied at field 3,000. Both original titles run without
an unsupported-feature report. Production integration awaits
a published Copper68k package carrying the change.

Copper68k 1.5.19 reproduces five of the six focused MOVE.L failures.
The same correction rebased to that release passes all 527 selected CPU
tests and 1,655 engine diagnostics, with seven optional engine cases
skipped. Its three synthetic bus captures match all 430 ROM and 182
Chip-code observations. The 17,539-record native Chip-code trace also
matches. The local package `1.5.20-move-irc-tail-trial.1` reproduces all
26 P.P. Hammer and 35 fitted RoboCop 3 gameplay captures and the final
fingerprints of the earlier trial. The unplugged RoboCop control again
shows Access Denied.

The full .NET 11 CPU suite on the rebased local trial at `90ff01d`
passed 5,811 tests with 109 skips.

The Windows x64 desktop suite passed all 324 disk-image and file-viewer
cases with the published packages and again with the trial CPU. The
private filesystem service package preserved the published 0.5.0-dev.15
assembly byte for byte and declared an exact dependency on the trial CPU.
The production package pins remain at their published versions.

#### Low crawl in Trap Dance

The [209-input replay](../../CopperMod.Amiga.Lightweight.Runner/Workloads/pp-hammer-sps2809-trap-dance-low-crawl-v1.json)
takes the original SPS 2809 release through the red-lock route and
crawls beneath the low ceiling toward the lower shaft. Use the same
PAL A500 with `--frames 9405 --boot-probe <directory>` and
`--boot-probe-interval 9006 --boot-probe-extended`.

The `443e570` and `b9cd777` Release runners with Copper68k 1.5.20
match all three framebuffers, Chip RAM, Slow RAM and PCM captures.
The field 9,405 bitmap also matches the earlier Copper68k 1.5.19
stepped run. The two Release runs finish at cycle 1,336,289,108 with
CPU, hardware and output fingerprints `0xC2E49BE8A210452F`,
`0xA4F14984E35499F2` and `0xD3DC32E9A0F9124F`.

Stock cycle-exact WinUAE 6.1 beta 24 cold-booted the same SPS 2809
image and replayed the same field-numbered inputs. The reference
adapter converts the 209 input entries to 250 raw key and joystick
transitions using WinUAE's direction codes. At reference field 9,406,
the player stands at the lower shaft with two yellow keys, five lives,
40 points and 21 treasures still to collect.
[WinUAE debugger input mapping](https://github.com/tonioni/WinUAE/blob/master/gdb_monitor.cpp#L697-L715)

All 128,000 active display RGB samples match CopperScreen field 9,405,
including the playfield, player sprite, inventory, scoreboard and timer.
Compare native x=258–897 and y=54–253 with reference coordinates
`x - 184` and `2 * y - 52`. The reference PNG SHA-256 is
`E0085DEFD691374456287EA6E8E400758217F3D9C4AB9A99544E59391EF68602`.
The reference configuration, raw inputs and captures are in
`artifacts/challenging-games/pp-hammer/trap-dance-low-crawl-reference-b24-remapped/`.

#### Lower trap loop

A first continuation dropped into the narrow shaft. Both emulators
showed the loss-of-energy death message at its base. Starting the
jump closer to the lip cleared the gap. The player crawled past the
raised stone, jumped the pressure spikes, and dropped down the far
shaft onto the safe side of the lower trap.

The `b9cd777` Release runner with Copper68k 1.5.20 matches all
128,000 active RGB samples at the safe landing. Compare CopperScreen
field 10,059 with WinUAE `frame-021.png` using the same coordinate
map as the low crawl. At the approach to the fires below the return
ladder, CopperScreen field 10,347 and WinUAE `frame-028.png` match
127,758 of 128,000 samples. The other 242 samples lie within the
animated flame at reference x=248–279 and y=290–320.

Both engines jumped past the fires, grabbed the hanging ladder and
climbed back to the upper passage with five lives, both yellow keys
and 21 treasures still to collect. CopperScreen field 10,512 matches
127,532 of 128,000 samples from WinUAE `frame-031.png`. The other
468 samples are within the player's animation at the ladder top.

A frame-boundary scan from the same ladder checkpoint reproduces
both poses in WinUAE 6.1 beta 24. Queue Up immediately and hold it for
32 fields. At local frame 47 the reference matches all 128,000 RGB
samples of CopperScreen field 10,512. Delay the same hold by one
field and frame 47 reproduces the original WinUAE PNG byte for byte.
The 468-pixel difference follows the start of the ladder input.

Across local frames 21–65, 17 reference captures match the native
field selected by the board-cycle offset at the safe landing.
Another 12 match the preceding native field. The original scan did
not align the other 16 capture pairs. The temporary capture runner's
bitmap, Chip RAM, Slow RAM and PCM at fields 10,059 and 10,512
match the stock captures byte for byte. The scan, both reference input
variants and the comparison are in
`artifacts/challenging-games/pp-hammer/trap-dance-ladder-animation/`.

A second scan restored the same WinUAE 6.1 beta 24 ladder checkpoint
for four joystick schedules. The unchanged schedule reproduced all
47 earlier reference screenshots. Moving the Up press from local
field 0 to field 1 while retaining the release at field 32 gives a
single mapping for all 47 captures. WinUAE local fields 21–67 match
CopperScreen fields 10,485–10,531 on `8c07f8b` with the published
Copper68k 1.5.24 package. All 128,000 active RGB samples agree in
each pair, including the player, ceiling and spikes. Moving only
the release one field earlier or later retains the earlier
differences. The scans and field comparison are in
`artifacts/accuracy-1524/pp-hammer-ladder-phase-8c07f8b/`.

Run the [262-input lower-loop replay](../../CopperMod.Amiga.Lightweight.Runner/Workloads/pp-hammer-sps2809-trap-dance-lower-loop-v1.json)
with `--frames 10512 --boot-probe <directory> --boot-probe-interval 10059
--boot-probe-extended` and the same PAL A500 and original disk.
The `b9cd777` replay's final CPU, hardware and output fingerprints are
`0x46FB24C4B92DCBF8`, `0x03E5F472597C6F22` and
`0x3A41C6D2D3BA6ADD`. No unsupported feature was reported. The reference
controls and captures are in `lower-shaft-continuation/` in the
reference directory above. The CopperScreen captures and comparisons
are in `artifacts/challenging-games/pp-hammer/trap-dance-lower-loop-release-1520/`.
The room exit remains unverified.

#### Blue gate crossing

The [678-input replay](../../CopperMod.Amiga.Lightweight.Runner/Workloads/pp-hammer-sps2809-trap-dance-blue-gate-v1.json)
uses the original SPS 2809 disk on the same PAL A500. Use
`--frames 24763 --boot-probe <directory> --boot-probe-interval 24308
--boot-probe-extended`. The player approaches the eastern ladder
at field 24,308. The replay uses the blue key and crosses to the
west side of the open gate by field 24,763 with 11 treasures
remaining.

The `8c07f8b` Release engine with Copper68k 1.5.24 reproduces the
bitmap, Chip RAM, Slow RAM, PCM and machine state of the earlier
control at both fields. The final CPU, hardware and output
fingerprints are `0x125B911EEB4E3949`, `0xB2545F8E184A2902` and
`0x3F5B221C72D9417A`. WinUAE gameplay comparison at the blue
gate and the route to the room exit remain unverified.

#### West ladder descent

The [681-input replay](../../CopperMod.Amiga.Lightweight.Runner/Workloads/pp-hammer-sps2809-trap-dance-west-ladder-v1.json)
continues the blue gate route on the original SPS 2809 disk and PAL
A500. Use `--frames 24892 --boot-probe <directory> --boot-probe-interval 24892
--boot-probe-extended`. P.P. Hammer jumps over the ladder opening
and grabs the ladder on the way down. He reaches the lower corridor
at field 24,892 with enough separation to move ahead of the guard.

The unmodified `d461544` runner with Copper68k 1.5.24 matches the
stepped replay's bitmap, Chip RAM, Slow RAM, PCM and machine state
at field 24,892. The final CPU, hardware and output fingerprints are
`0x0A38C517A5331C14`, `0x55BBD19CBC037982` and `0xB8699A12984716E9`.
The runner reports no unsupported feature. The lower corridor and
room exit still need a WinUAE gameplay comparison.

After the Alice refresh change, the `41a11f8` Release runner
reproduced all five field-24,892 captures and the same three
final fingerprints on the PAL A500. This checks that the
shared bitplane path retains the OCS behavior on the route.

#### Lower shaft and fire passage

The [716-input lower-shaft replay](../../CopperMod.Amiga.Lightweight.Runner/Workloads/pp-hammer-sps2809-trap-dance-lower-shaft-v1.json)
continues the same route through field 25,720. Hammer crawls under
the overhang, descends both lower ladders and lands beside the fires
with one life and 11 treasures remaining. Use the same PAL A500 and
original SPS 2809 disk with `--frames 25720 --boot-probe <directory>`,
`--boot-probe-interval 24892` and `--boot-probe-extended`.

The `41a11f8` Release replay from reset matches the stepped runner's
bitmap, Chip RAM, Slow RAM, PCM and machine snapshot byte for byte
at fields 24,892 and 25,720. The final CPU, hardware and output
fingerprints are `0x75228D32D04C8535`, `0x08D81BE945039662` and
`0x2F6F88E9841D0DD4`. The run produced real PCM and reported no
unsupported feature.

WinUAE 6.1 beta 25 reproduced all 47 beta 24 PNGs from the earlier
Trap Dance ladder checkpoint and the same joystick schedule. That
reference comparison covers the earlier ladder animation.

A separate WinUAE 6.1 beta 25 run booted the original disk into
Trap Dance Part Two at normal floppy speed. The 716-input replay
converted to 903 keyboard and joystick transitions. Its first 250
transitions are identical to the earlier WinUAE low-crawl recording.
The original comparison stopped 14 of its 17 batches with a
control held. WinUAE releases held controls when a debugger batch
completes, so those stops changed the input timeline. The
apparent route divergence is inconclusive as a comparison of the
two emulators. [WinUAE debugger input scheduler](https://raw.githubusercontent.com/tonioni/WinUAE/master/include/gdb_input.h#L61-L84)

The short beta 25 run using the earlier beta 24 batch boundaries
reaches scheduled field 9,405 with the same bitmap, two yellow
keys and 21 treasures remaining. Four of the five screenshots
match byte for byte. The other shows the same lost-energy event,
captured two fields later in beta 25. For the long replay,
place each intermediate boundary after all controls are released
and preserve the final Down hold through the capture.

With those boundaries, the 903 transitions reach the lower fire
passage in WinUAE 6.1 beta 25. The final debugger capture was taken at
field 25,722 with Down still held. CopperScreen field 25,720 matches
127,680 of 128,000 RGB samples using the earlier low-crawl coordinate
map. Both show one life, a score of 580, 11 treasures remaining and
a timer of 406. The 320 differences are within the player sprite at
CopperScreen x=620–651 and y=162–185. A field-by-field capture from the
same native replay matches all 128,000 samples at field 25,721. Its
field-25,720 capture matches the unmodified Release run in the bitmap,
RAM dumps, PCM and machine snapshot.

An intermediate boot replay also matches all 128,000 samples at
CopperScreen field 12,374 versus WinUAE field 12,375. At native
field 15,794 versus WinUAE 15,796, the score band matches all 12,800
samples. Shifting the playfield comparison three WinUAE scanlines
from the normal alignment gives 76,722 matching samples out of 77,184.
The room exit remains unverified.

#### MC68000 absolute-long JMP prefetch

The original Kickstart 1.3 boot on the PAL A500 reads one word past
the absolute-long jump at `$C001EC` with Copper68k 1.5.23. The extra
transfer delays the target refill and the following `SUBQ.B` at
`$FC1F9C` takes 20 clocks. The corrected core reads the remaining
address extension and both destination words. The jump takes 12
clocks and the following instruction takes 16, matching the
cycle-exact WinUAE 6.1 beta 24 capture.
[CopperMod source correction](https://github.com/ilehtoranta/CopperMod/commit/d35427009bdd55751852ea6c0f3e52385949b8e0)
· [MC68000 timing table](https://www.nxp.com/docs/en/reference-manual/MC68000UM.pdf#page=124)

The local CPU trial passed 718 interpreter and control instruction
tests. On the original SPS 2809 disk it matches all 128,000 pixels
from the aligned WinUAE return-ladder capture at CopperScreen field
10,512. The 16,445-field replay reaches nine collected treasures
with a bitmap identical to the released 1.5.23 control. The trial
has one changed Chip RAM byte and 16 changed Slow RAM bytes at that
checkpoint. The same 16 Slow RAM differences are present during
disk loading at field 240. The PCM captures differ by one stereo
sample in length and share the same peak amplitude.

The full input tape replayed from reset in WinUAE follows a different
route. The first sampled opening has the same HUD, a 16-pixel camera
offset and a different player pose. The unaligned replay leaves the
late route and room exit unverified against the reference. CopperScreen
continues to use the published CPU package.

### Four-plane chipset contention

Another WinUAE changelog entry identifies bitplane DMA taking blitter slots
as a source of rendering glitches in P.P. Hammer. The captured opening-room
Copper list uses four lores planes, with DDFSTRT `$38` and DDFSTOP `$D0` for
one display region. In fields 5,401 through 7,200, BLTPRI stays set across
all 327,856 recorded A+D blit starts.
[WinUAE bitplane contention history](https://github.com/tonioni/WinUAE/blob/6ae6fb6b84bb9517e0245a80fc9bdca1a8580dde/od-win32/winuaechangelog.txt#L19206-L19210)

The [area probe generator](../../scripts/generate-blitter-area-probe.ps1)
reproduces that display and runs eight-by-eight word blits while the 68000
reads Chip RAM. Use `-Ocs -FourPlanes -CpuPressure -Width 8 -Height 8
-WaitPosition 0x47 -BlitterPriority`. CopperScreen and WinUAE 6.1 beta 23
match all 128 A+D and 256 A+B+C+D transfers by address and CCK. The traces
use the Copper BLTSIZE write to align the horizontal origin.

Remove `-BlitterPriority` and add `-Modes 9` to isolate a shared-bus A+D
blit. The CPU prefetches match before the first arbitration difference.
An instrumented build of the same WinUAE revision shows that startup
holds at CCK `$51` when the waiting CPU earns the next slot. With the
extra startup clock, WinUAE grants slot `$56` to the CPU read at `$40000`
and fetches the first blitter A word at `$58`. The old CopperScreen engine
advanced startup at that arbitration boundary and fetched A at `$56`.
Area startup now uses the same CPU-yield rule as active transfers. A
regression starts the blit while the Copper and bitplanes keep the CPU
waiting and verifies the first A transfer with both priority settings.

After the correction, all 128 shared A+D transfers match WinUAE in the
isolated and full probes. The isolated shared A+B+C+D mode (`-Modes 15`)
also matches all 256 transfers.
[WinUAE blitter startup arbitration](https://github.com/tonioni/WinUAE/blob/6ae6fb6b84bb9517e0245a80fc9bdca1a8580dde/blitter.cpp#L1741-L1778)

### Source-only C blits

In the full shared probe, C, A+C and A+B+C ran slow because CopperScreen
inserted an idle phase after C when D was disabled. An isolated 3-word C
blit (`-Modes 2 -Width 3 -Ocs -BlitterPriority -WaitPosition 0x47`)
shows three WinUAE C reads at CCKs `$53`, `$55` and `$57`, with BLIT IRQ
at `$56`, the input phase of the final read. The area pipeline now ends
each source-only word on the C slot, tests the freshly read data for the
zero flag, and clears BUSY while the last C output is still pending.

The source-only correction matches all 384 transfers in C, A+C and A+B+C,
and 127 of 128 in B+C. A+B+C+D matches all 256 through the scanline boundary
after the earlier source-only blits.
[WinUAE area shifter stages](https://github.com/tonioni/WinUAE/blob/6ae6fb6b84bb9517e0245a80fc9bdca1a8580dde/blitter.cpp#L1120-L1152)

The source-only correction retained the CPU, hardware and output
fingerprints of all five original game replays on the preceding startup
build. The Release solution built cleanly, and engine diagnostics passed
1,479 tests with seven optional cases skipped.

### B-only area startup

The B-only case had one fewer startup clock than the other area blits.
In the isolated four-plane probe (`-Modes 4`), both engines reach the
same BLTSIZE write, but the earlier startup schedules a B read at CCK
`$58` where WinUAE reads at `$5A`. Keeping the standard three startup
clocks matches all 64 isolated B reads. A focused test also measures the
first B read and subsequent spacing on a quiet bus.

With all three corrections, the full shared-bus probe matches WinUAE
across all 2,048 source and destination transfers, covering all channel
selections that transfer RAM data in this four-plane setup.
All five original replays retained their prior fingerprints. Sqrxz still
reached its title on PAL and NTSC CD32. The Release solution built cleanly,
and engine diagnostics passed 1,480 tests with seven optional cases skipped.

## All New World of Lemmings

The original SPS 0625 set boots on the PAL A1200 profile with all four disks
mounted. CopperScreen `0347773` and cycle-exact WinUAE 6.1 beta 23 reached the
title, the animated Ark menu and the first Classic level. The CopperScreen
replay used mouse movement and a left click on the Classic Lemming on the
Ark's roof. It completed 11,500 fields and drew the playfield, moving
Lemmings, mouse cursor and skill bar without an unsupported feature report.
The final CPU, hardware and output fingerprints were `0xB596337889663E10`,
`0x104B88F5AB42E4EE` and `0xEC9DCD3447260BA2`.

The title logo matched all 5,328 sampled RGB pixels. At field 11,500,
125,214 of 128,000 samples from the first-level playfield and skill bar
matched the independent WinUAE capture. The captures show different
animation positions and timer states. The first-level comparison samples
even CopperScreen x values from 516 through 1,794 and rows 70 through 269.
Reference coordinates are `(x - 400) / 2` and `2 * y - 54`.

The first-level capture SHA-256 hashes were
`65027C8257D07112A070745B9614C8C860005D5740FEFFEE28BC53BBD0393975`
for CopperScreen and
`A49D7E450D88F2A56A4A2D78C29F457B89253CA924B56032B8AC0D7845C99A55`
for WinUAE. The hardware checkpoints show DDFSTRT `$0028`, DDFSTOP `$00C8`
and a modulo of `-8` at the CopperScreen frame boundary. A WinUAE register
dump from the level shows FMODE `$0003` and a modulo of zero at a different
raster position.
The changelog records a historical cycle-exact bitplane modulo correction.
Moving the cursor to both edges in a 13,750-field replay left this level's
view fixed while animation continued. WinUAE also kept the first-level view
fixed at the right edge. [WinUAE Lemmings history](https://github.com/tonioni/WinUAE/blob/6ae6fb6b84bb9517e0245a80fc9bdca1a8580dde/od-win32/winuaechangelog.txt#L19933-L19936)

### Terminal bitplane modulo timing

The [bootable probe generator](../../scripts/generate-bitplane-modulo-probe.ps1)
sets up two 64-bit lores planes and sweeps Copper writes to BPL1MOD and
BPL2MOD across the terminal fetches on 14 raster lines. Capture each line
and its successor in cycle-exact WinUAE 6.1 beta 23 on the PAL A1200 profile.
`DBG vl 64 48 6` starts the DMA trace at line 64 and horizontal position
48. Collect the trace through line 117.

WinUAE samples the old modulo when the Copper writes the new one one CCK
before the terminal RAM access. BPL2 on line 96 uses `$0008`, producing
the next line's first address `$00016418`. BPL1 on line 112 uses `$0000`,
producing `$00018010`. CopperScreen sampled modulo at RAM output and
produced `$00016480` and `$00018030`, respectively. Capturing the signed
modulo alongside the accepted DMA address fixes both cases. The candidate
matches all 112 bitplane transfer addresses after aligning each engine's
trace to its first bitplane transfer. Four automated cases verify the old
and new modulo on the two sides of the address-phase edge. No physical
chipset measurement was taken.
[WinUAE bitplane address and modulo pipeline](https://github.com/tonioni/WinUAE/blob/6ae6fb6b84bb9517e0245a80fc9bdca1a8580dde/custom.cpp#L9248-L9272)

On the original disks, the 14,000-field Shadow replay selected the masked
Lemming in the Ark and reached the opening city level. Moving the cursor
to opposite edges scrolled the city in both directions while the skill bar
stayed fixed. All 48 captures matched the pre-fix replay, including fields
11,700 and 12,300 on either side of the first scroll and field 13,800 after
scrolling back. The replay ended with CPU `0x260E5FABF29EFBAE`, hardware
`0x425D28FE61A7129B` and output `0x1A80A903249080BB` and no unsupported
feature report. The Release build passed with zero warnings and the engine
diagnostics passed 1,436 tests with seven optional tests skipped. Repeating
the build after the AGA custom register read corrections in `9b383f0`
also passed with zero warnings and 1,440 diagnostic tests passed. The same
Shadow replay matched all 48 captures and all three fingerprints.

The 7,200-field PAL OCS P.P. Hammer replay matched all 25 captures and
all three final fingerprints from the earlier area blitter build.

WinUAE 6.1 beta 23 also scrolled the opening Shadow level to the right and
back with the skill bar fixed. After alignment using the same coordinates as
the Classic level, the initial left, right and return views matched 125,446,
124,450 and 125,302 of 128,000 RGB samples respectively. The captures came
from different fields with different Lemming positions, pointer positions
and countdown frames.
Later stages and the timing of the game's actual Copper list writes remain
unverified.

### Live DDFSTOP writes

The [bootable bitplane probe](../../scripts/generate-bitplane-modulo-probe.ps1)
with `-DdfStopSweep` sets up two lores planes and changes DDFSTOP between
`$0048` and `$0070` at six points in either direction. In cycle-exact
WinUAE 6.1 beta 23, moving the stop to `$0048` near the comparator edge
can miss the new position and run to the hard stop. Moving it away from
`$0048` at the same edge can leave the shorter run intact. The previous
CopperScreen engine used the new register value too soon in four of the
twelve cases on each chipset.
[WinUAE DDFSTOP write timing](https://github.com/tonioni/WinUAE/blob/6ae6fb6b84bb9517e0245a80fc9bdca1a8580dde/custom.cpp#L3678-L3686)
· [WinUAE stop comparators](https://github.com/tonioni/WinUAE/blob/6ae6fb6b84bb9517e0245a80fc9bdca1a8580dde/custom.cpp#L9434-L9445)

The bitplane sequencer now observes the change after the comparator
write delay. The PAL A500 and PAL A1200 probes each match all 210 DMA
transfers by plane, address, width, and relative CCK. Capture with
`DBG vl 64 32 13` and repeat every four lines through line 108.
Four automated cases check the last pointer after moving the stop
earlier or later on either side of its sampling edge. A separate
mid-line FMODE sweep between 16- and 64-bit fetches matched all
132 transfers on the existing engine.

The Release solution build completed with zero warnings. Engine diagnostics
passed 1,497 tests and skipped seven optional native cases. The original
ZooL 2, Banshee, P.P. Hammer, Lemmings 3 and RoboCop 3 replays retained all
13 reference-build frame captures and all final CPU, hardware and output
fingerprints. Sqrxz reached its title on PAL and NTSC CD32.

### Live DDFSTRT writes

The [bootable bitplane probe](../../scripts/generate-bitplane-modulo-probe.ps1)
with `-DdfStartSweep` changes DDFSTRT between `$0038` and `$0050` at six
points in each direction. It uses two lores planes and distinct bitplane
addresses per test line. In stock WinUAE 6.1 beta 23, a change near the
start position can prevent the old and new values from comparing on the
same CCK. The previous CopperScreen engine issued 16 extra reads on
each of lines 76 and 80 and missed six reads on line 104 on both chipsets.
[WinUAE DDFSTRT write timing](https://github.com/tonioni/WinUAE/blob/6ae6fb6b84bb9517e0245a80fc9bdca1a8580dde/custom.cpp#L3668-L3677)
· [WinUAE AGA start comparator](https://github.com/tonioni/WinUAE/blob/6ae6fb6b84bb9517e0245a80fc9bdca1a8580dde/custom.cpp#L9418-L9433)
· [WinUAE OCS start comparator](https://github.com/tonioni/WinUAE/blob/6ae6fb6b84bb9517e0245a80fc9bdca1a8580dde/custom.cpp#L9558-L9576)

The sequencer publishes the new DDFSTRT comparator four CCKs after the
write and suppresses the comparison on the CCK immediately before
publication. Adding the delay alone produced six extra reads on line 100.
With both edges modeled, the PAL A500 and PAL A1200 each match WinUAE in
all 12 cases, covering 120 DMA transfers per chipset. The plane, address,
width and CCK agree after applying a constant three-CCK offset between
trace origins. Capture with `DBG vl 64 32 13` and repeat every four lines
through line 108. Five automated cases check the final bitplane pointers
when a write moves the start earlier or later around the sampling edge.

The Release solution build completed with zero warnings. Engine diagnostics
passed 1,502 tests and skipped seven optional native cases. The five original
game replays retained all 13 captures and final CPU, hardware and output
fingerprints. Sqrxz retained both title captures and final fingerprints on
PAL and NTSC CD32.

### DDFSTRT rewrites of the same value

Run the same probe with `-DdfStartSweep -RepeatDdfStartValue` to rewrite
the initial value at each of the 12 positions. A Copper MOVE of `$0038`
on line 100 suppressed the start comparator in both PAL WinUAE profiles.
CopperScreen previously skipped writes that left the value unchanged and
issued 16 extra reads on that line. Every DDFSTRT write now participates in
comparator timing. The corrected trace matches all 140 DMA transfers per
chipset by plane, address, width and CCK. Three more regression cases cover
rewriting `$0038` before, on and after the compare edge.

The Release solution build completed with zero warnings. Engine diagnostics
passed 1,505 tests and skipped seven optional native cases. The five original
game replays and the two CD32 region checks retained their captures and final
fingerprints. The same checks passed again with Copper68k 1.5.12.

### Egyptian opening level

CopperScreen `9b3e8e4` selected the Egyptian Lemming in the Ark and reached
the opening temple on the original four IPFs. The 12,600-field replay
skipped the title at field 5,450, moved the mouse by a total of `(392, 188)`
at fields 8,000 through 8,030 and clicked the Egyptian at field 8,200.
The replay drew the moving Lemmings and fixed skill bar and reported no
unsupported feature. WinUAE 6.1 beta 23 also reached the temple after
mounting the requested Egyptian volume, disk three, in DF0.

At field 12,600, the CopperScreen playfield matched 100,230 of 103,040
RGB samples and the skill bar matched 24,238 of 25,600 samples in the
independent WinUAE capture. The comparison samples even x values from
516 through 1,794, playfield rows 70 through 230 and skill-bar rows 231
through 270. The reference coordinates are `(x - 400) / 2` and `2 * y - 54`.
The two captures show different Lemming positions, pointer positions and
timer states. Both engines report BPLCON0 `$5201`, DDFSTRT `$0028` and
DDFSTOP `$00C8` at the measured level checkpoints.

The capture SHA-256 hashes were
`95E4FE5A9FC594C1501C3219BD4A1813E7DA5B416A2024878728F8FDE0600AC4`
for CopperScreen and
`9F8ACA04C5941DF58317B9DEB82F179A1F877FAFA43E962F55837D707222DC7A`
for WinUAE. These checks cover the opening level of each of the three
tribes and the previously recorded Shadow scrolling route.

#### Egyptian level 1 rescue after the floppy timing change

The original SPS 0625 level 1 route depended on when the first scout
reached the skill target. After `6f60ced` changed floppy bit delivery,
the old input replay missed the rescue. At field 11,000, the temple was
fully lit on `6f60ced` and `10a7e05` while the older `1c47340` run was
still fading in. At field 16,500, the two newer builds had identical
bitmaps with the group still on the upper floor. The old replay's
successful result remained reproducible on `1c47340`.

The [retimed level 1 replay](../../CopperMod.Amiga.Lightweight.Runner/Workloads/lemmings-3-sps0625-egyptian-level1-v1.json)
starts from boot with the four original disks in release order. The
scout cuts through the yellow floor and reaches the exit. The result
shows all 20 saved at field 14,750 on `147a9da`. Use `--frames 14750`
with `--boot-probe <directory> --boot-probe-interval 5500`.

The unmodified Release runner completed the 26-input replay with no
unsupported features. Its final BMP matches the interactive result
byte for byte, with SHA-256
`787E1107C6C641901416BA1380A30E7B79517F3886EEFEFF322845D9F24D7B1D`.
The CPU, hardware and output fingerprints were `0x2A45D11AB27A56F1`,
`0xFAD8D2AC0CB1669E` and `0xE3DCA3BC4211B04F`, respectively. The Release
solution built successfully, and the engine diagnostic suite passed
1,622 tests with seven optional skips.

At field 12,583, 87,860 of 87,898 sampled pixels match the independent
WinUAE temple capture. The sample covers x=58–697 and even y=86–404,
excluding lemming rows 196–236 and cursor rectangles x=358–396 and
678–697 at y=276–310. All 38 differences fall within the statue's face
at x=336–351 and y=164–170.

#### Egyptian level 1 rescue after the CIA timer reload change

The v1 replay on `e2b8789` reaches the temple and leaves the scout on
the upper floor at field 14,750. The
[v2 replay](../../CopperMod.Amiga.Lightweight.Runner/Workloads/lemmings-3-sps0625-egyptian-level1-v2.json)
retimes the scout's selection and downward cut. Use the same four disks,
`--frames 14848`, `--boot-probe <directory>` and
`--boot-probe-interval 5500`.

The unmodified `edb8cf2` Release runner completed all 26 inputs and
saved all 20 lemmings. Its result BMP at field 14,848 has the same
SHA-256 as the v1 rescue on `147a9da`. The CPU, hardware and output
fingerprints were `0x1EF8A9B7881DA23D`, `0xECBA4448B41469BE` and
`0xEF7055193CE595A3`, respectively. The runner reported no unsupported
feature.

#### Egyptian level 1 rescue on the later AGA build

On `c6d8023`, the historical level 2 v3 recording still shows the
first temple's upper floor intact at field 29,223. The first field
and the field-5,500 bitmap match the `2fa175b` replay, but the floppy
transfer state already differs at 5,500. At field 12,607 the selected
spade carrier is about 40 display pixels farther right. The
[retimed level 1 v3 replay](../../CopperMod.Amiga.Lightweight.Runner/Workloads/lemmings-3-sps0625-egyptian-level1-v3.json)
adjusts the cursor and the two clicks that select and confirm the
downward cut. Run the 26 inputs with the same four disks,
`--frames 14848`, `--boot-probe <directory>` and
`--boot-probe-interval 5500`.

The unmodified `0ed4c47` Release runner with Copper68k 1.5.18 saved all
20 lemmings. The results bitmap at field 14,848 matched the earlier
result byte for byte with SHA-256
`787E1107C6C641901416BA1380A30E7B79517F3886EEFEFF322845D9F24D7B1D`.
The CPU, hardware and output fingerprints were `0x654AA9C142A04C3D`,
`0x5C170F10A61A89BE` and `0x5867E3DFDC18BF35`. The final field had
nonzero audio and the runner reported no unsupported features.

Stock WinUAE 6.1 beta 24 booted the same SPS 0625 release on PAL A1200
and saved all 20 in normal mode after the Egyptian volume was mounted
in DF0. The results screen matches CopperScreen field 14,848 at all
163,840 sampled RGB pixels across WinUAE columns 58–697 and even rows
34–544. The WinUAE screenshot SHA-256 is
`9B94CB3CA733CD6B8841C315803FFEDE47321054F914C8FF85998DDAF14E4F5C`.

#### Egyptian startup after the drive READY change

With the same four IPFs, Copper68k 1.5.19 and the recorded Egyptian
inputs, `667fdb9` draws the first temple at field 11,000. The
`7a3ebe9` capture at that field is black during the transition.
At field 5,500 the two bitmaps match and Chip RAM already differs.

A diagnostic build keeps the new floppy code and restores only the
previous half-second motor-to-READY duration. Its bitmaps, Chip RAM and
board cycle counts match `7a3ebe9` at fields 1, 5,500 and 11,000. This
isolates the startup shift to the READY duration in this PAL A1200
replay.

On the current 5,872-line delay, the earlier inputs leave the upper
floor intact at field 14,848. The
[retimed level 1 replay](../../CopperMod.Amiga.Lightweight.Runner/Workloads/lemmings-3-sps0625-egyptian-level1-v4.json)
selects the spade carrier at field 14,937 and confirms the downward
cut at 14,961. The unmodified `7118ed0` Release runner used all 37
inputs and saved all 20 at field 16,945. The results bitmap and
Chip RAM match the stepped run byte for byte. The results bitmap
also matches the earlier level 1 rescues. The CPU, hardware and output
fingerprints are `0x9F1DB6E43BE00013`, `0x0A90BBCF3D1F901A`
and `0x8E7AA312663769AE`. Use `--frames 16945` with the boot probe.

The Release runner from `1667da7` repeats the 37-input rescue on the
same four disks, with all 20 saved. At fields 1 and 16,945 both
bitmaps and Chip RAM match `7118ed0`. The board cycle and all three
final fingerprints also match after the OCS final disk slot change.

### Egyptian level 2 and scrolling

A replay on CopperScreen `2b47027` used the spade twice on the opening
level, first digging diagonally left and then down through the upper
platform near the exit. The result screen at field 15,304 reported all
20 Lemmings saved. Selecting Play Next Level continued loading from the
original Egyptian disk in DF2 and reached level 2 by field 18,184.
[Game manual for the spade and level controls](https://db.hfsplay.fr/files/2018/10/06/c9f24f28-42dd-4046-aa9b-1d0b7622142e.pdf)

Moving the mouse against the edges scrolled the second level to the
right by field 18,614 and back to the opening position by field 19,474.
The skill bar stayed fixed and Lemmings continued moving during the
scroll. The Release runner with the DDFSTOP correction reproduced the
level 2 frame at field 18,184 byte for byte. The capture SHA-256 is
`F6C3E0620B0DB1D217F2DBFFDE81EEA45B19534F1E25D5728FCD5657A7038E42`.
With the DDFSTRT correction, a fresh Release replay from boot reproduced
the field 19,474 framebuffer and Chip RAM byte for byte. The framebuffer
SHA-256 is `217334EC8B5364207DEF2850A6C28B5387432AA5E339792B74B60578920DA483`.
The same-value write correction reproduced that capture, Chip RAM, audio
and all three final fingerprints in a second boot replay.

An independent WinUAE 6.1 beta 23 replay loaded the original Egyptian
volume in DF0. After selecting a Lemming carrying a spade with the Use
skill, it opened the gold platform above the exit and saved all 20
Lemmings. The results screen offered Play Next Level. The second level
loaded, scrolled to the right edge and returned to the opening position.

The level 2 captures align with the retained CopperScreen replays using
`nativeX = 2 * x + 400` and `nativeY = y / 2 + 27`. The playfield comparison
uses WinUAE x=58–697 and even rows 86–404. The wall band uses rows 300–320
and the skill bar uses rows 410–484. The captures were taken at different
points in the character movement and timer animation.

| View | CopperScreen field | Playfield RGB matches | Wall band RGB matches | Skill bar RGB matches | WinUAE capture SHA-256 |
| --- | ---: | ---: | ---: | ---: | --- |
| Opening | 18,184 | 99,010 / 102,400 | 7,024 / 7,040 | 23,864 / 24,320 | `EE72F446D1A2B39C63B2C384A0531E45E43FD736C9CD925674C5D0CFF0443131` |
| Right edge | 18,614 | 100,678 / 102,400 | 7,040 / 7,040 | 23,134 / 24,320 | `9545E0D69534057D1358864786200E2294D47A0C35A3EAD3B3C7160ECFE40870` |
| Returned left | 19,474 | 101,100 / 102,400 | 7,040 / 7,040 | 23,010 / 24,320 | `05C3B2B47A41ADF11CE962D341A6CF00F177796364FEC4350D0CAA942765A705` |

On CopperScreen `11b66e0`, the retimed replay opens the upper platform with
one spade carrier and saves all 20 Lemmings. The results screen at field
15,200 matches all 163,840 RGB samples across WinUAE columns 58–697 and
even rows 34–544, using the same alignment as the gameplay comparison.
The input schedule boots from the original SPS 0625 disks and selects Play
Next Level in the game. It uses PAL A1200, Kickstart 39.106, 2 MiB Chip RAM,
no Slow RAM, and DF0–DF3 in disk order. Capture every 400 fields through
field 19,200 with the Release runner's extended boot probe and this input
script. [Egyptian scroll replay](../../CopperMod.Amiga.Lightweight.Runner/Workloads/lemmings-3-sps0625-egyptian-scroll-v1.json)

| View | CopperScreen field | Playfield RGB matches | Wall band RGB matches | Skill bar RGB matches |
| --- | ---: | ---: | ---: | ---: |
| Opening | 18,000 | 98,764 / 102,400 | 7,024 / 7,040 | 23,876 / 24,320 |
| Right edge | 18,400 | 100,466 / 102,400 | 7,040 / 7,040 | 23,804 / 24,320 |
| Returned left | 19,200 | 100,964 / 102,400 | 7,040 / 7,040 | 22,950 / 24,320 |

The WinUAE captures are the same three views in the preceding comparison.

The Release boot replay reproduced the result and all three scroll captures
byte for byte from the interactive run. It completed 19,200 fields with
CPU fingerprint `0x36DF525AA453F411`, hardware `0xE41EE2CD019C1402`
and output `0x685BDAF306B0B8EF`. It reported no unsupported features.

On Copper68k 1.5.24 the same 45-input recording stays in Egyptian
Level 1. The recorded skill use fails to open the platform above the
exit, so the subsequent mouse inputs never reach Level 2. A Release
comparison held the runner, CPU package, CopperDisk, ROM, disks and
inputs fixed and changed only the engine assembly from `617585f` to
`41a11f8`. All 49 bitmaps, RAM dumps, PCM captures and machine snapshots
match through field 19,200. Both runs end with CPU, hardware and output
fingerprints `0xD6B6D734EF7F30F8`, `0x934942DE19D1EB4B` and
`0x0BA150841ABD6F80`. The missed transition predates the Alice change.

The `41a11f8` stepped replay used the verified Level 1 v4 inputs and
selected Play Next Level after saving all 20. It reached Level 2 by
field 19,147, scrolled right by 19,507 and returned left by 19,867.
Against the same three WinUAE snapshots, the playfield matches 100,536,
101,364 and 100,782 of 102,400 RGB samples. The wall band matches
7,024, 7,040 and 7,040 of 7,040, respectively. The snapshots sample
different points in the character and timer animation.

The [48-input scroll replay](../../CopperMod.Amiga.Lightweight.Runner/Workloads/lemmings-3-sps0625-egyptian-scroll-v2.json)
reproduces the stepped result from reset on the unmodified `41a11f8`
Release runner. Use the same PAL A1200 and original disks with
`--frames 19867 --boot-probe <directory> --boot-probe-interval 16945
--boot-probe-extended`. The bitmap, Chip RAM, Slow RAM, PCM and machine
snapshot match byte for byte both at the Level 1 result and after
the Level 2 scroll. The final CPU, hardware and output fingerprints
are `0x5D3132C835BA3208`, `0xBC0A5859D1CEB12E` and
`0xCCFEE61C988D29FC`. The replay produced real PCM and reported no
unsupported feature.

### Egyptian level 2 rescue

A separate boot of the original SPS 0625 disks solved Egyptian level 2 on
PAL A1200 with Kickstart 39.106, 2 MiB Chip RAM, no Slow RAM and DF0–DF3 in
release order. The scout used both swimmer tools, built both eight-brick
bridges, jumped past the creature over the upper pool and opened the
prison cell with the spade. After releasing the blocker, 20 Lemmings
reached the exit. The results screen at field 30,005 offered Play Next
Level. The same interactive run selected it and loaded Egyptian level 3
by field 32,995.

The Release runner from `10aa099` reproduced the field 30,005 result
bitmap byte for byte. Its SHA-256 is
`D6B63E2AE93BCD1F21CF909440CAC31C496EE63C60DBAA539ED24BC2FAF6D6C0`.
The CPU, hardware and output fingerprints are `0x0354C0399C833840`,
`0xE212C401B5ACF6EA` and `0x9C8289B68E67D674`. The runner reported no
unsupported feature. Run the input script through field 30,005 with
the extended boot probe to capture the results.
[Egyptian level 2 rescue replay](../../CopperMod.Amiga.Lightweight.Runner/Workloads/lemmings-3-sps0625-egyptian-level2-v1.json)

On `147a9da`, the retimed route built both bridges and opened the cell.
Each completed bridge matched all 512 sampled RGB pixels from the
corresponding WinUAE capture. The first attempt saved 10. Repeating Jump
as the group crossed under the creature on the upper bridge saved 20.

The unmodified `147a9da` Release runner reproduced the same results
bitmap at field 29,094, with the SHA-256 given above. The CPU, hardware
and output fingerprints were `0xCA26CFC8BED214BA`,
`0x7F6EC1466E7954BE` and `0x911AC1EAE807DBEF`. The runner reported no
unsupported features. Use the same PAL A1200 configuration and run the
697-input workload through field 29,094 with the extended boot probe.
This replay predates the CIA timer reload change in `e2b8789`.
[Retimed Egyptian level 2 rescue replay](../../CopperMod.Amiga.Lightweight.Runner/Workloads/lemmings-3-sps0625-egyptian-level2-v2.json)

On `edb8cf2` after the CIA reload change, the retimed scout built
both bridges and opened the cell. Each bridge again matched all 512
sampled WinUAE surface pixels. The adjacent sampled walls matched all
24,320 pixels below the upper pool and all 8,128 pixels
above the lower pool.

The unmodified `2fa175b` Release runner saved 20 with the 688-input
workload at field 29,223 and reproduced the same results bitmap. The CPU,
hardware and output fingerprints were `0x3BC9BE782DA2446C`,
`0x3003CE8C61070A12` and `0xE0C7FD2CD747496C`. The runner reported no
unsupported features.
[Post-CIA Egyptian level 2 replay](../../CopperMod.Amiga.Lightweight.Runner/Workloads/lemmings-3-sps0625-egyptian-level2-v3.json)

WinUAE 6.1 beta 23 independently crossed the upper pool, collected eight
bricks and built the horizontal bridge from the right bank. The completed
bridge reproduced all 512 sampled RGB pixels at CopperScreen field
19,217. The comparison uses WinUAE columns 298–425 and even rows 202–208
with the same alignment as the preceding scrolling checks. All 512 of
those pixels changed between the WinUAE captures before and after building.
The wall below the pool matched all 24,320 samples across WinUAE columns 58–697 and even rows 330–404.
The full gameplay view matched 100,988 of 102,400 samples. The cursor and
characters occupied different positions, and the timer was at a different
point in its animation.

The completed WinUAE bridge capture has SHA-256
`7AC2AB08F1361C8B7ADE12849A3C10D593119203D554A519C24BEB4371D5792F`.
The corresponding CopperScreen bitmap has SHA-256
`CA374C4EA1768FD70EA71F340A186664E87AB227BA5F8728C22105D96D4FF24C`.
The WinUAE learner replay repeated the approach to the second pool and
accepted the horizontal build command on the left bank. The finished
lower bridge matched all 512 sampled RGB pixels in the CopperScreen
diagnostic capture at field 21,844. The comparison uses reference
columns 378–505 and even rows 310–316. All 512 pixels changed after
construction. The full gameplay view matched 101,084 of 102,400 samples,
including all 8,128 samples in the wall above the pool at columns
190–697 and even rows 166–196. The WinUAE and CopperScreen bridge
captures have SHA-256 `9D548CAF38FD809254E3081BF1094DA95B4D375434D85C9E70C66D90EA050A74`
and `FF3C14E2697BA11324CD0B821963004643264680DC0673E2E5303E82B8966DCF`,
respectively.

The WinUAE learner replay also opened the prison and freed the occupant.
The aperture matched 889 of 945 samples at CopperScreen field 22,847
across reference columns 90–152 and even rows 280–308. The 56 differences
are all on the CopperScreen cursor at x=138, y=296. The lower bridge
still matched all 512 samples after the excavation. WinUAE reached the
results screen and counted three rescues in learner mode.

Stock WinUAE 6.1 beta 24 resumed the saved level 2 chute checkpoint
with the four original SPS 0625 disks on the same PAL A1200
configuration. The scout descended the lower stairs, set down the
first bag of bricks, used the second swimmer and built the
eight-brick bridge from the left bank.

Against post-CIA CopperScreen field 22,104, all 512 bridge samples
and all 8,128 samples from the static wall above the pool matched.
The full playfield matched 101,826 of 102,400 RGB samples using the
same alignment. All 512 bridge samples changed between the WinUAE
captures before and after construction. The WinUAE capture SHA-256
values are `7D6E7CBD34E26FA646C3CC30CE62D560551928619DA81B4131492E1469BFDB94`
before construction and `682676086FFC71C5305651464001C8B13C2163106207190E80AC0536279BA2BB`
after construction. The CopperScreen BMP SHA-256 is
`E25380B61D037F7E5F28D4269BFD8188B5B865E5D888A5A2DBF1B03CF8E2C97C`.

A stock cycle-exact WinUAE 6.1 beta 24 normal-mode replay continued
from the far bank. The brick carrier walked into the shaft, descended
the colored steps and reached the lower pool. Compare WinUAE `frame-014.png`
and `frame-032.png` with CopperScreen fields 19,480 and 20,130.
The shared terrain and stairs match all 10,937 samples in these regions.

| Region | WinUAE bounds | Matching RGB samples |
| --- | --- | ---: |
| Far-bank gold terrain | x=525–600, y=220–286 | 2,584 of 2,584 |
| Far-bank shaft and wall | x=617–712, y=221–294 | 3,552 of 3,552 |
| Upper colored steps | x=530–670, y=194–246 | 3,807 of 3,807 |
| Lower colored steps | x=374–444, y=248–274 | 994 of 994 |

Sample every column and even row. The raw CopperScreen coordinates
are `2 * (x - 16) + 400` and `(y - 2) / 2 + 27`. The scout and
creature are at different gameplay phases.

A further normal-mode WinUAE run replayed from the right-bank checkpoint.
The scout set down the eight-brick bag, picked up the swimmer and crossed
the lower pool. Reference frame 1,350 shows the scout swimming onto the
left bank. Frame 1,460 shows the scout ashore beside the second bag.
The capture SHA-256 values are
`A2D04229BA6EDDDC401F572A0B11B365C15370520B795EF3FBBBBFD844FB2FD0`
and `8FF1E0B9DC6FC1E9710F097712903752A55AF1BC663511E59CB292451CDCA010`.
The checkpoint and timed inputs are in
`artifacts/challenging-games/lemmings-3/next-stage/egyptian-reference-b24-gdb-far-bank/lower-pool-ring-pickup/`.

The normal-mode continuation collected the second bag, built the
eight-brick bridge from the left bank and crossed it in both directions.
WinUAE frame 1,504 matches all 512 bridge-surface samples and all
8,128 samples from the wall above the pool in CopperScreen field
21,975. The full playfield matches 101,332 of 102,400 RGB samples.
All 512 bridge samples changed between WinUAE frames 869 and 1,504.
Use the same transform with WinUAE columns 394–521 and even rows
312–318 for the bridge, and columns 206–713 and even rows 168–198
for the wall.

The scout used the spade to open the cell in the same run. The
prisoner was walking outside the cell by WinUAE frame 2,448.
At frame 2,530, after moving the reference cursor away, 888 of 945
aperture samples match CopperScreen field 22,847. The 57 differences
are confined to x=140–168 and y=284–310 around the CopperScreen
cursor. The aperture uses x=106–168 and even rows 282–310.
The bridge and cell captures, comparison and input records are in
`artifacts/challenging-games/lemmings-3/next-stage/egyptian-reference-b24-gdb-far-bank/`.
That run left the upper pool unbridged and reached the normal-mode results
screen at WinUAE frame 7,241 with three rescues. The capture is
`normal-mode-cell-open/frame-041.png` beneath the same directory. Its
SHA-256 is `3CDDA03C51DF4A90271E80EE5C959B615818572130EFD4D190FD4EA3DE75EBAA`.

In a separate stock beta 24 run from the upper right-bank checkpoint,
leaving the blocker at the upper pool's left lip produced a seven-brick
bridge. All 448 samples across those seven bricks matched CopperScreen
field 19,044. With the blocker repositioned farther left before the
build command, the carrier placed all eight bricks. At WinUAE frame
842, all 512 bridge samples match CopperScreen across reference columns
314–441 and even rows 204–210 using the same transform. All 512 had
changed since the build-direction prompt at frame 201. The carrier
then jumped past the creature and reached the right bank at frame 979.
After a checkpoint resume, the same scout crossed the lower pool with
the second swimmer and laid the eight-brick lower bridge. At frame 2,792
of the resumed run, all 512 lower bridge samples and all 8,128 samples
from the wall above match CopperScreen field 21,975. All 512 bridge
samples changed between the build-direction prompt and completion.
The scout opened the cell in the same run. The prisoner and scout
were outside the aperture at frame 3,976.
At frame 9,517, the WinUAE results screen reported 21 saved and
offered Play Next Level. This matches all 128,000 RGB samples
from CopperScreen's 21-rescue v4 result at field 33,086, across
reference columns 74–713 and even rows 88–486. The older 20-rescue
path at field 30,005 differs only in the rescue count and rating.
The WinUAE PNG SHA-256 is
`0669105177BFDAB756B71CA186976A562C15EA4E574D05838CEC8445869BFDD0`.
The reference checkpoint, timed inputs and per-brick comparisons are
in `normal-upper-bridge-b24/` beneath the same evidence directory.

#### Egyptian level 2 rescue after the EC020 timing update

Cold-boot probes without gameplay input reproduce the older CPU and
Chip RAM state through field 120 on `93aaf9f` with Copper68k 1.5.16.
The first different sample on `c6bb6c0` with 1.5.17 is field 75.
The floppy state still matches at field 100 and differs at field 105.
Using the old EC020 address-wrap behavior on `c6bb6c0` produces the
same new boot samples.

In a bounded scalar trace, the first change after field 70 is
`SUB.L D0,($1C,A0)` at Kickstart PC `$F81CD6`. It starts at board
cycle 9,969,420 on both builds. The previous timing completes it
at 9,969,437 and the updated timing completes it at 9,969,432.
Copper68k's displacement arithmetic correction accounts for the
operand read and posted write in this instruction.
[MC68020/MC68EC020 User's Manual, §§8.2.1 and 8.2.8](https://www.nxp.com/docs/en/data-sheet/MC68020UM.pdf)

The [retimed level 2 v4 replay](../../CopperMod.Amiga.Lightweight.Runner/Workloads/lemmings-3-sps0625-egyptian-level2-v4.json)
uses the same PAL A1200 and four original SPS 0625 disks. It keeps the
recorded level restarts and confirms the horizontal build direction
once the scout reaches the edge. Run the 745 inputs through field
33,086 with `--boot-probe <directory> --boot-probe-interval 5500`.

In the stepped run, the bridge surfaces at fields 22,907 and 25,967
match all 512 samples each from the WinUAE beta 23 upper bridge and
beta 24 lower bridge. The corresponding wall regions match all 24,320
and 8,128 samples. The full playfields match 101,030 and 101,970 of
102,400 samples, respectively.

The unmodified `0ed4c47` Release runner with Copper68k 1.5.18
saved all 21 and reproduced the stepped result at field 33,086.
The bitmap and Chip RAM match at all eight saved checkpoints.
The results bitmap SHA-256 is
`38FEA5EFC20009DADA87CB816CDDB96EAECFDEDD2AA2F01426DC1E03D3DB8BFB`.
The CPU, hardware and output fingerprints are `0xA56360CFB12197CA`,
`0xF00E6040980C1F1E` and `0xAEC65B3B68DD2120`. The final field
has nonzero audio and the runner reports no unsupported features.
The Release solution built successfully, and the separate engine
diagnostic suite passed 1,655 tests with seven optional tests skipped.

The [level 2 v5 replay](../../CopperMod.Amiga.Lightweight.Runner/Workloads/lemmings-3-sps0625-egyptian-level2-v5.json)
continues from the retimed level 1 rescue after the floppy READY change.
The upper and lower bridge captures at fields 25,004 and 28,064 match
the corresponding v4 bitmaps byte for byte. The unmodified `30bca13`
Release runner with Copper68k 1.5.19 saves all 21 using 756 inputs.
Run through field 35,183 with `--boot-probe <directory>` and
`--boot-probe-interval 5500`. All eight shared bitmap and Chip RAM
checkpoints match the stepped run. The final result bitmap matches v4.
The CPU, hardware and output fingerprints are `0x4A4FF4BC3D8CECDC`,
`0xEF6C4F9B3B94E172` and `0x7B47BC679727741C`, and the runner reports
no unsupported features.

The `b9cd777` Release runner with Copper68k 1.5.20 ran the same v5
input through field 35,183. It again saved 21, with the same result
bitmap, CPU fingerprint and hardware fingerprint. The output
fingerprint was `0xD181917D5DD10635`; the runner reported no
unsupported features.

### Egyptian level 2 on Copper68k 1.5.24

The original 756-input v5 recording reaches the same first level result with
Copper68k 1.5.24. During the second level it misses the scout's turn and
eventually times out. A scalar boot trace first sampled a different
`TST.B (A0)` completion before the recording's first input. Both packages
entered that instruction at motherboard cycle 6,526,324. It completed at
6,526,335 with 1.5.23 and 6,526,332 with 1.5.24. The changed timing
accounts for the operand read once. The trace establishes the earlier
boot timing difference. It leaves the exact first missed input unlocated.

The [level 2 v6 recording](../../CopperMod.Amiga.Lightweight.Runner/Workloads/lemmings-3-sps0625-egyptian-level2-v6.json)
uses 1,476 inputs and includes practice restarts from the game's own
controls. It sends a scout across both pools, releases the prisoners and
brings the group to the exit. In the stepped run, the completed upper
and lower bridges each match all 512 WinUAE 6.1 beta 24 samples at
fields 46,666 and 48,869. The static walls match all 24,320 and 8,128
samples, respectively.

The unmodified `a950a4e` Release runner with Copper68k 1.5.24
uses Kickstart 3.0, the original four SPS 0625 IPFs, a PAL A1200,
a 68EC020, Alice, Lisa and 2 MiB Chip RAM. Run through field 60,000
with `--boot-probe <directory> --boot-probe-interval 56013 --boot-probe-extended`.
The result at field 56,013 reports all 21 saved and matches the
1.5.19 and 1.5.23 result bitmap. Its SHA-256 is
`38FEA5EFC20009DADA87CB816CDDB96EAECFDEDD2AA2F01426DC1E03D3DB8BFB`.
Play Next Level reaches Egyptian Level 3 by field 60,000.
The bitmap, Chip RAM, Slow RAM, PCM and machine JSON match the stepped
run byte for byte at both fields. The final CPU, hardware and output
fingerprints are `0x75DACAC71BDA4FAA`, `0xAB0CDA0DA1F582CB` and
`0x5050C091E2A4E28A`. The runner reports no unsupported features.

### Egyptian level 3 rescue

The original SPS 0625 disks continue from the Egyptian level 2 result
on the same PAL A1200 configuration. The level 3 input schedule includes
practice restarts before the completed attempt. Two blockers hold the
group while the scout digs through the stone, uses the shimmier to pass
under the exit platform, then jumps past the exit and builds a four-brick
bridge. Releasing the blockers sends the group across the bridge.

| Diagnostic field | Checkpoint |
| ---: | --- |
| 39,930 | The scout traverses the underside of the stone ledge. |
| 40,175 | The scout lands beyond the exit and collects the brick bag. |
| 40,877 | The bridge reaches the opposite wall and the scout enters the exit. |
| 42,775 | The results show all 20 saved and offer Play Next Level. |
| 44,925 | Egyptian level 4 is in play. |

The ordinary Release runner from `10aa099` reproduced the level 3
results bitmap byte for byte at field 42,775. The SHA-256 is
`EAB2FC024ADCBB355CFACB2B9DE7F3551892064E904B8BD637AB0192CC86CEA2`.
The CPU, hardware and output fingerprints are `0xA4A912D355E0E3F0`,
`0x71B7E52E726755D2` and `0x9C234A7A30F27FDF`. The runner reported no
unsupported features. Capture field 42,775 through the extended boot
probe.
[Egyptian level 3 rescue replay](../../CopperMod.Amiga.Lightweight.Runner/Workloads/lemmings-3-sps0625-egyptian-level3-v1.json)

Stock WinUAE 6.1 beta 24 continued from the 21-rescue level 2 result
into Egyptian level 3. At WinUAE frame 1,944, the opening playfield
matches 100,700 of 102,400 RGB samples from CopperScreen field 35,100.
All 7,316 central-wall samples and all 5,985 samples from the right
column match. The characters and their cursor positions differ.
The scout cut two tiles through the right platform, collected the
shimmier and traversed the underside of the exit ledge. WinUAE
frame 4,772 matches CopperScreen field 37,053 on all 256 samples
from the cut shaft at columns 538–553 and even rows 312–342,
and on 100,966 of 102,400 samples across the full playfield.
After the scout jumped past the gate, the four-brick bridge reached
the opposite wall. A capture at frame 575 after the checkpoint resume
matches CopperScreen field 38,000 on 248 of 256 bridge samples.
The remaining eight samples overlap the CopperScreen cursor.
After both blockers were released, the WinUAE results at frame 2,673
reported 21 saved. They match all 128,000 RGB samples of CopperScreen's
21-rescue result at field 40,518, using reference columns 74–713 and
even rows 88–486. The WinUAE results PNG SHA-256 is
`405B08872905C3BC28FF487753600D6862A5ED2D608C8FDA39D789F521C65FAA`.
The reference checkpoint and comparison are in
`egyptian-reference-b24-gdb-far-bank/normal-upper-bridge-b24/`
beside the level 2 WinUAE captures and input records.

The retimed run after the CIA reload change again used two blockers,
the shimmier and the four-brick bridge. In the stepped `edb8cf2` run,
the bridge reached the exit at field 35,513 and the result at 38,031
showed all 20 rescued.

The unmodified `2fa175b` Release runner completed the same 796-input
workload and reproduced the original result bitmap byte for byte at
field 38,031. Its CPU, hardware and output fingerprints were
`0xA641AEE07CA146E0`, `0xFD3153F73B353B72` and
`0x027B73A2AC9CC001`. It reported no unsupported features.
[Retimed Egyptian level 3 replay](../../CopperMod.Amiga.Lightweight.Runner/Workloads/lemmings-3-sps0625-egyptian-level3-v2.json)

The [level 3 v3 replay](../../CopperMod.Amiga.Lightweight.Runner/Workloads/lemmings-3-sps0625-egyptian-level3-v3.json)
continues from the current level 2 rescue with 21 lemmings. Run the
849 inputs through field 40,518 with
`--boot-probe <directory> --boot-probe-interval 5500`. After the
recorded level restart, the playfield at fields 35,523, 37,053 and
38,000 matches all 102,400 sampled pixels at historical fields
33,036, 34,566 and 35,513. The completed bridge matches all 256
samples across columns 426–489 and even rows 198–204. The HUD
animation differs at the latter two checkpoints.

The unmodified `0ed4c47` Release runner with Copper68k 1.5.18 saved
all 21 and matched the stepped run's bitmap and Chip RAM at all nine
checkpoints. The level 3 results bitmap SHA-256 is
`9985A9175D128EACA3E09C284691ABE1BB57DEEBDA7F353E5B1BF69ABFE6F88B`.
The CPU, hardware and output fingerprints were
`0xF9BDF58D66E9B42E`, `0x2D6C9F34ECB0643E` and
`0x8BA31FD0227B0293`. The final field had nonzero audio and the
runner reported no unsupported features. The stepped continuation
entered Egyptian level 4 at field 42,650. The Release solution built
successfully, and separate engine diagnostics passed 1,655 tests
with seven optional skips.

The [level 3 v4 replay](../../CopperMod.Amiga.Lightweight.Runner/Workloads/lemmings-3-sps0625-egyptian-level3-v4.json)
continues after the floppy READY change. The adjusted jump clears the
exit lip and the scout builds the four-brick bridge. The first attempt
saves 20. On the retry, turning the last blocker toward the bridge
after releasing him brings the rescue count to 21. The result retains
the earlier 20-rescue score in its sidebar.

The unmodified `30bca13` Release runner with Copper68k 1.5.19 replays
1,365 inputs through field 63,340. All seven shared bitmap and Chip RAM
checkpoints match the stepped run. Use `--boot-probe <directory>` and
`--boot-probe-interval 11000`. The CPU, hardware and output fingerprints
are `0x93399BF56BC991BA`, `0xBD410A050C9DE05E` and `0xCE4E022E7FD454A5`.
The runner reports no unsupported features.

The [level 3 v5 replay](../../CopperMod.Amiga.Lightweight.Runner/Workloads/lemmings-3-sps0625-egyptian-level3-v5.json)
extends the 1.5.24 level 2 recording to 1,582 inputs. After a normal
restart, the earlier level 3 inputs align with a shift of 25,295
fields. At fields 62,348 and 63,295 the excavation and bridge captures
each match all 102,400 sampled playfield pixels from historical fields
37,053 and 38,000. Against WinUAE 6.1 beta 24, all 256 shaft samples
and 248 of 256 bridge samples match. The eight bridge differences
overlap the cursor.

The unmodified `a950a4e` Release runner uses the same original SPS 0625
disks and PAL A1200 profile. Run through field 67,945 with
`--boot-probe <directory> --boot-probe-interval 65813 --boot-probe-extended`.
The field 65,813 result reports all 21 saved and matches all 128,000
sampled pixels from WinUAE. The full bitmap matches the earlier 21-rescue
result with SHA-256
`9985A9175D128EACA3E09C284691ABE1BB57DEEBDA7F353E5B1BF69ABFE6F88B`.
Play Next Level reaches Egyptian Level 4 by field 67,945.
The bitmap, Chip RAM, Slow RAM, PCM and machine JSON match the stepped
run byte for byte at both fields. The final CPU, hardware and output
fingerprints are `0x8FB5EC270AA9230A`, `0xCE36C7AAC8F273BE` and
`0x4D1D381B00DB7882`. The runner reports no unsupported features.

### Egyptian level 4 rescue

The SPS 0625 replay continues on the same PAL A1200 configuration. The
first scout crosses the yellow post and floats down with an umbrella.
The second scout drops the suckers from the top ledge. The first uses
them to climb to the ledge with the bricks, then builds a staircase to
the exit. Repeated jump commands move the rest of the group over the
post. Releasing the blocker lets them drop onto the staircase.

| Diagnostic field | Checkpoint |
| ---: | --- |
| 47,785 | The first scout has the suckers on the lower floor. |
| 48,402 | The scout has climbed the wall and collected 16 bricks. |
| 51,952 | The staircase reaches the exit and the scout enters it. |
| 53,844 | The remaining group has crossed the yellow post. |
| 54,814 | The normal-mode result shows all 20 saved. |
| 59,004 | Play Next Level has loaded Egyptian level 5 gameplay. |

The Release runner from `205031b` reproduced the field 54,814 result
bitmap byte for byte. Its SHA-256 is
`EF31E00E842AD5DB70DCB225C9BC7704F8518D979ED06FC2F6D91E238445D54A`.
The CPU, hardware and output fingerprints are `0x5C8B961D7AF3B65F`,
`0x7964AFA12D03E89E` and `0xAFD431255E05C051`. The runner reported no
unsupported feature. The replay includes practice restarts and ends at
the level 4 results. An independent WinUAE level 4 rescue remains open.
[Egyptian level 4 rescue replay](../../CopperMod.Amiga.Lightweight.Runner/Workloads/lemmings-3-sps0625-egyptian-level4-v1.json)

The retimed replay after the CIA reload and OCS timing changes used
the same two-scout route. The first scout picked up the suckers at
field 50,622 and climbed the wall at field 50,772. He built the exit
staircase with eight bricks. The exit opened by field 52,227, and
repeated jumps over the yellow post brought the group to the exit.

The unmodified Release runner from `2fa175b` replayed all 1,599 inputs
and saved all 20 lemmings at field 54,576. The results bitmap matches
the historical field 54,814 bitmap byte for byte. The CPU, hardware
and output fingerprints are `0xA41A813C3528E6F7`, `0x2A6D9B48090C48BE`
and `0x6E3575867E2C031A`. The runner reported no unsupported features.
Use `--frames 54576` and `--boot-probe` to capture the result. The
stepped continuation entered Egyptian level 5 at field 57,456.
[Retimed Egyptian level 4 rescue replay](../../CopperMod.Amiga.Lightweight.Runner/Workloads/lemmings-3-sps0625-egyptian-level4-v2.json)

The next retiming starts from the 21-lemming level 3 rescue. The scout
entered the exit by field 49,305. Releasing the blocker west of the
yellow post allowed the rest of the group to jump over it. All of them
were east of the post at field 51,290. Releasing the blocker at the
platform edge sent the group down onto the staircase by field 51,590.

The unmodified Release runner from `0ed4c47` with Copper68k 1.5.18
replayed all 1,404 inputs and saved 21 lemmings at field 52,410. All
11 shared bitmap and Chip RAM checkpoints match the stepped run. The
results bitmap SHA-256 is
`C82FA72C27D23E70A6229BAE9CEEDD070DF1BA4C3CD98905BDF9956BAC1730DD`.
The CPU, hardware and output fingerprints are `0xA31550B290BED1E7`,
`0x2DF90C971F8FF31E` and `0xB32BA3B2ADBF6BE8`. The runner reported no
unsupported feature. Use `--frames 52410` and `--boot-probe` to capture
the result. The stepped run continued into level 5 at field 54,492.
[21-lemming Egyptian level 4 replay](../../CopperMod.Amiga.Lightweight.Runner/Workloads/lemmings-3-sps0625-egyptian-level4-v3.json)

The unmodified `7a3ebe9` Release runner with Copper68k 1.5.19
reproduced all 11 bitmap and Chip RAM checkpoints and the final
fingerprints.

The retimed replay after the drive READY change repeats the umbrella
descent, sucker transfer and staircase, then sends both groups over the
yellow post to the exit. The unmodified Release runner from `30bca13`
with Copper68k 1.5.19 boots the four original disks and replays 1,656
inputs. The results at field 71,659 show all 21 lemmings saved and
match the earlier field 52,410 results bitmap byte for byte.

Across two runs from boot, all eight shared bitmap and Chip RAM
checkpoints match the stepped run. The first run matched fields 1,
11,000, 22,000, 33,000, 44,000, 55,000 and 66,000 before running out
of disk space during its final bitmap write. The retry wrote the
complete results bitmap and Chip RAM. The final Chip RAM SHA-256 is
`48867CBACD2A4899AB6E6FC2E264A03A3FF12B59592C82F747AFACA4E349E68D`.
The CPU, hardware and output fingerprints are `0x71834FD78753F025`,
`0x55D5345F280C0332` and `0x3DD477EA6A5A5D14`. The runner reported no
unsupported features. Use `--frames 71659 --boot-probe-interval 71659`
with the boot probe to capture the result.
[Level 4 replay after the floppy READY change](../../CopperMod.Amiga.Lightweight.Runner/Workloads/lemmings-3-sps0625-egyptian-level4-v4.json)

The [level 4 v5 replay](../../CopperMod.Amiga.Lightweight.Runner/Workloads/lemmings-3-sps0625-egyptian-level4-v5.json)
extends the 1.5.24 Level 3 tape to 2,138 inputs. The earlier staircase
route uses the same 25,295-field shift as the Level 3 continuation.
At field 74,600 the staircase connects to the open exit. The unmodified
`a950a4e` Release runner replayed this input prefix as part of the
Level 5 continuation. It saved all 21 at field 77,705. The bitmap,
Chip RAM, Slow RAM, PCM and machine JSON all match the stepped capture
byte for byte. The result bitmap matches the earlier 1.5.19 verification
with SHA-256 `C82FA72C27D23E70A6229BAE9CEEDD070DF1BA4C3CD98905BDF9956BAC1730DD`.
Play Next Level reaches Egyptian Level 5 by stepped field 79,787.

### Egyptian level 5 rescue

The original SPS 0625 disks save all 20 lemmings in normal mode on the same
PAL A1200. The first scout carries the umbrella down to the middle ledge,
collects suckers and jumps to the left ledge. He drops a bag of 64 suckers
and blocks before falling. The second scout picks up the bag and climbs.
Both cross the middle gap. A scout reaches the exit ledge, trades the
remaining suckers for eight bricks and builds back across the upper gap.

| Diagnostic field | Checkpoint |
| ---: | --- |
| 66,883 | The sucker bag falls beside the left wall. |
| 67,022 | The second scout holds all 64 suckers. |
| 70,037 | The first scout has eight bricks on the exit ledge. |
| 70,122 | The game shows the green horizontal build arrow. |
| 70,673 | The eight bricks join the two upper ledges. |
| 71,489 | The group has crossed the bridge and is entering the exit. |
| 72,351 | The result shows all 20 saved. |
| 74,581 | Play Next Level has opened Egyptian level 6. |

The replay includes practice restarts. Run it with the four original disks
in release order and use `--frames 72351` and `--boot-probe` to capture the
result. The unmodified Release runner from `1c47340` completed all 72,351
fields with no unsupported features and reproduced the diagnostic result
bitmap byte for byte. Its SHA-256 is
`3B2A1FDD73D6667D2984BA986382DBC8F398F612EBF21DADDDC8D33DF0A04213`.
The CPU, hardware and output fingerprints were `0x10E5F7DF762656AA`,
`0xC0556D2E0671D272` and `0x7F26EB06CD1D50B5`, respectively.
Independent WinUAE gameplay at this level remains unverified.
[Egyptian level 5 rescue replay](../../CopperMod.Amiga.Lightweight.Runner/Workloads/lemmings-3-sps0625-egyptian-level5-v1.json)


The retimed replay after the CIA reload and OCS timing changes repeats
the umbrella descent, the transfer of the sucker bag and the bridge to
the exit. The unmodified Release runner from `2fa175b` replayed all
1,848 inputs and saved all 20 lemmings at field 71,761. The result
matches the historical field 72,351 bitmap byte for byte. The CPU,
hardware and output fingerprints are `0x49C3ABC5B4D2BEF6`,
`0x00085C3B3D1B4E1A` and `0xEDAFAF9DE14AC0D0`. The runner reported
no unsupported features. Use `--frames 71761` and `--boot-probe`
to capture the result. The stepped continuation opened Egyptian level
6 at field 73,991.
[Retimed Egyptian level 5 rescue replay](../../CopperMod.Amiga.Lightweight.Runner/Workloads/lemmings-3-sps0625-egyptian-level5-v2.json)

The next retiming begins with 21 lemmings. Its stepped run joins the
upper ledges with eight bricks at field 59,624. The bridge and lower
scenery match 512 and 59,520 sampled RGB values, respectively, from
the earlier replay. The results at field 61,024 show 20 saved and one
loss. The unmodified `7a3ebe9` Release runner with Copper68k 1.5.19
replayed all 1,504 inputs and matched all 13 shared bitmap and Chip RAM
checkpoints. Its CPU, hardware and output fingerprints are
`0x3B7CF0E5F38F77D8`, `0x4592582ACF89463E` and
`0xB3F969C4102B54BF`. The runner reported no unsupported feature.
Use `--frames 61024 --boot-probe-interval 5500` with the boot probe.
[Egyptian level 5 replay verified on Copper68k 1.5.19](../../CopperMod.Amiga.Lightweight.Runner/Workloads/lemmings-3-sps0625-egyptian-level5-v3.json)

The [level 5 v4 replay](../../CopperMod.Amiga.Lightweight.Runner/Workloads/lemmings-3-sps0625-egyptian-level5-v4.json)
continues the level 4 rescue after the floppy READY change. The bridge
joins the upper ledges and the group is crossing at field 103,930. The
results screen at field 104,832 records 15 saved before time expires.
The stepped continuation reaches Egyptian level 6 at field 109,007.

The unmodified `d26bcb0` Release runner with Copper68k 1.5.19 replayed
all 2,083 inputs and matched the stepped bitmap and Chip RAM at field
104,832 byte for byte. The bitmap SHA-256 is
`9CCE928AD151F739E7A771A53D917207F3EF7C08AB8627B051A3DD13CCCBA907`.
The Chip RAM SHA-256 is
`7400411D06424FA90F81DAA7F5EF8F80889D332A05B115F29886F1F236B6C2FF`.
The CPU, hardware and output fingerprints are `0x8D1E79AA0DCD8E18`,
`0xFF3264D00FCB8BBE` and `0xB50D0F40ECA681C6`. Use
`--frames 104832 --boot-probe-interval 104832` with the boot probe.
The runner reported no unsupported feature.

The [level 5 v5 replay](../../CopperMod.Amiga.Lightweight.Runner/Workloads/lemmings-3-sps0625-egyptian-level5-v5.json)
extends the Level 4 v5 prefix to 2,416 inputs on Copper68k 1.5.24.
It includes normal in-game restarts to align the scout and passing group.
The scout crosses between platforms, gives the lower scout 64 suckers
and builds the eight-brick bridge by field 95,915.

Use the same PAL A1200 profile and original SPS 0625 disks. The
unmodified `a950a4e` Release runner captures both results with
`--frames 97315 --boot-probe <directory> --boot-probe-interval 77705 --boot-probe-extended`.
The field 97,315 result shows 20 of 21 saved and matches the earlier
field 61,024 bitmap. Its SHA-256 is
`313372BCB117378F0069D2241F07B2A25F0413F96110F1A5A342E513E8C85893`.
The bitmap, Chip RAM, Slow RAM, PCM and machine JSON match the stepped
captures at both results. The final CPU, hardware and output fingerprints
are `0x306F1606FB4849C0`, `0xE8569D46790E7F7E` and
`0x3A5E92EEBB61DDD1`. The runner reports no unsupported features.

### Egyptian level 6 rescue

The original SPS 0625 disks save all 21 lemmings in normal mode on the
same PAL A1200, including the prisoner. The scout uses both brick
bags to build past the left wall, takes the shimmier past the door
and builds a four-brick stack to redirect the mole. The mole opens
both descending passages. A second scout retrieves the spade,
opens the prison roof and then digs through its floor. The group
uses the two exits on the bottom floor.

| Diagnostic field | Checkpoint |
| ---: | --- |
| 74,581 | The level opens through Play Next Level. |
| 82,191 | Green vertical build direction appears above the left scout. |
| 84,783 | The four-brick stack is complete. |
| 85,799 | The mole has opened the passage leading down from the group. |
| 87,873 | The spade carrier has reached the prisoner. |
| 88,442 | The floor is open and the group can reach the exits. |
| 90,242 | The result shows all 21 saved. |

The [Egyptian level 6 replay](../../CopperMod.Amiga.Lightweight.Runner/Workloads/lemmings-3-sps0625-egyptian-level6-v1.json)
includes practice restarts in the 1,579 recorded inputs and starts
from boot with four original disks. Use `--frames 90242` with
`--boot-probe <directory> --boot-probe-interval 4500`.
The unmodified Release runner from `1c47340` completed all 90,242
fields without reporting an unsupported feature. Its final bitmap
matches the diagnostic result byte for byte, with SHA-256
`FEE84DC3811267AEC3683003E203A9A3BF4FCD6E2E3D897A811BF55FB2D69EE5`.
The CPU, hardware and output fingerprints are `0x68043CE16DF16B34`,
`0x8ADD673D9033B53E` and `0x405D2BD5E3BAFE55`, respectively. Independent WinUAE
gameplay at this level remains unverified.

The [retimed level 6 replay](../../CopperMod.Amiga.Lightweight.Runner/Workloads/lemmings-3-sps0625-egyptian-level6-v2.json)
uses 2,069 recorded inputs and the same PAL A1200 and original four disks.
The mole opened both descending passages, and the spade carrier cut the
prison roof and floor. The results screen reports 20 of 21 lemmings saved.
The stepped continuation opened level 7 through Play Next Level.

Run the input script from boot with `--frames 98733`,
`--boot-probe <directory>`, and `--boot-probe-interval 19000`.
The unmodified Release runner from `2fa175b` matched the stepped results
bitmap byte for byte, with SHA-256
`C225EF2BE24698140A47F394EF565E14FEE909D3EBDF323C942BF019B0C5F185`.
The CPU, hardware and output fingerprints were `0xAC7B1352785F92FE`,
`0x5F79A70E7F20640A` and `0x8212C80BC86EE2F9`. The final field had
nonzero audio and reported no unsupported feature.

The [level 6 v3 replay](../../CopperMod.Amiga.Lightweight.Runner/Workloads/lemmings-3-sps0625-egyptian-level6-v3.json)
saves all 21 on the unmodified `7a3ebe9` Release runner with Copper68k
1.5.19, before the floppy READY change. The four-brick stack is visible
at field 81,523, both mole tunnels are open at 82,522, and the spade
carrier opens the floor at 85,105. Run the 1,750 recorded inputs through
field 87,150 with `--boot-probe <directory> --boot-probe-interval 11000`.
All nine shared bitmap and Chip RAM checkpoints match the stepped run.
The results bitmap matches the original 21-lemming rescue. The CPU,
hardware and output fingerprints are `0x8F38069926BE66AC`,
`0x35DAE1A360E675DE` and `0x8F45E4020841AE62`. The runner reports no
unsupported features.

The [level 6 v4 replay](../../CopperMod.Amiga.Lightweight.Runner/Workloads/lemmings-3-sps0625-egyptian-level6-v4.json)
continues the 2,083-event level 5 v4 route after the floppy READY
change. The scout redirects the mole and the spade carrier reaches
the prison. The results at field 126,557 show 16 saved and all
lemmings accounted for. Play Next Level opens Egyptian level 7 in
the stepped continuation by field 129,927.

Run the 2,247-event script from boot with the original four SPS 0625
disks, `--frames 126557`, `--boot-probe <directory>` and
`--boot-probe-interval 124847`. The unmodified `d26bcb0` Release
runner matches the stepped bitmap and Chip RAM at fields 124,847
and 126,557. The results bitmap hash is
`FFBB322EBAB4A2D11FBCF5F8C3CD90DF43A071E6342EEAEA88CA3D810AEA12FF`
and the Chip RAM hash is
`E0629AFF1FF54C12A764E275BDA6EED132B69826518DBE728A3099B43489F272`.
The CPU, hardware and output fingerprints are `0x7D47FCDA98EBE59E`,
`0xF25A486F89E9790A` and `0x71E2FB9BFC92D967`. The final field
has nonzero audio and reports no unsupported feature.

The [level 6 v5 replay](../../CopperMod.Amiga.Lightweight.Runner/Workloads/lemmings-3-sps0625-egyptian-level6-v5.json)
saves all 21 lemmings, including the prisoner, at field 124,767.
The mole opens both descending passages, and the spade carrier cuts
through the prison roof and floor. Play Next Level enters Egyptian
level 7 by field 127,164.

Run the 2,661 inputs from boot on a PAL A1200 with the four original
SPS 0625 disks. Use `--frames 127164 --boot-probe <directory>
--boot-probe-interval 124767 --boot-probe-extended`. The unmodified
`763393e` Release runner matches the stepped bitmap, Chip RAM,
Slow RAM, PCM and machine JSON at both fields. The result bitmap
SHA-256 is `FEE84DC3811267AEC3683003E203A9A3BF4FCD6E2E3D897A811BF55FB2D69EE5`.
The final CPU, hardware and output fingerprints are `0x9F96CEA2E3327D8C`,
`0x7953B2AF4316EC6D` and `0x2F836155E83DDAD6`. The runner reports
nonzero PCM and no unsupported features.

### Egyptian level 7 rescue

The original SPS 0625 disks save all 21 lemmings in normal mode on the
same PAL A1200. The scout cuts through the first wall, jumps the pit,
and collects the two sucker pickups. The second pickup gives him
enough charges to reach the upper ledge and collect the shimmier.
He crosses the ceiling to the two brick boxes and builds a bridge
to the exit stairs. He then retrieves the spade and cuts the pit's
left lip from below so the waiting group can climb out.

| CopperScreen field | Observed checkpoint |
| ---: | --- |
| 106,598 | The scout has climbed the wall and collected the shimmier. |
| 109,293 | The scout is traveling left beneath the ceiling. |
| 109,617 | The scout has collected both brick boxes. |
| 110,174 | The brick bridge connects to the yellow exit stairs. |
| 110,739 | The scout has jumped back over the pit and recovered the spade. |
| 111,538 | The scout and the first followers climb out of the pit. |
| 112,543 | The result shows all 21 saved. |

Use the [Egyptian level 7 replay](../../CopperMod.Amiga.Lightweight.Runner/Workloads/lemmings-3-sps0625-egyptian-level7-v1.json)
with the four original disks, `--frames 112543`, `--boot-probe <directory>`
and `--boot-probe-interval 5500`. This replay uses 1,972 inputs and
includes practice restarts. The unmodified Release runner from
`1c47340` completed all 112,543 fields with no unsupported feature and
reproduced the interactive result byte for byte. Its BMP SHA-256 is
`DD49E4DE9A8F81E2D59910A1D02F8426B098DCD433C4EB62A279B4E7801C07CF`.
The CPU, hardware and output fingerprints were `0x16DDC21D5600FDE1`,
`0x25FCAE8A342C5672` and `0x48CA72024ACC2009`, respectively.

After the floppy timing change, the same inputs miss the first stage's
rescue. The independent WinUAE level 7 comparison remains open.

The [retimed level 7 replay](../../CopperMod.Amiga.Lightweight.Runner/Workloads/lemmings-3-sps0625-egyptian-level7-v2.json)
follows the 20-survivor level 6 route with the same original disks and PAL
A1200. The scout opens the first wall, crosses the ceiling, builds the
bridge and frees the group from the pit. The results screen reports all
20 lemmings accounted for. The stepped continuation opens level 8.

Use the 2,238-input script from boot with `--frames 108929`,
`--boot-probe <directory>`, and `--boot-probe-interval 18000`. The unmodified
Release runner from `2fa175b` reproduces the results bitmap byte for byte,
with SHA-256
`2F5E1E095CCBDAA54DB84F2DA136975179310A6DC1A80C42D4356B5431547E70`.
The CPU, hardware and output fingerprints are `0x711BE9CFBC850C6D`,
`0x9B0B377224E550DA` and `0x2F75CD9BED38D393`. The final field had
nonzero audio and reported no unsupported feature.

The [level 7 v3 replay](../../CopperMod.Amiga.Lightweight.Runner/Workloads/lemmings-3-sps0625-egyptian-level7-v3.json)
continues from the 21-lemming level 6 rescue on `7a3ebe9` with
Copper68k 1.5.19, before the floppy READY change. The scout reaches the
shimmier ledge at field 103,506 and connects the bridge to the exit
stairs at 107,082. The final results show all 21 saved and match the
original 21-lemming bitmap.

Run the 2,143 inputs from boot through field 109,451 with
`--boot-probe <directory>` and `--boot-probe-interval 11000`. The
unmodified Release runner matches the stepped bitmap and Chip RAM at
all 11 shared checkpoints. Its CPU, hardware and output fingerprints
are `0x6C92B878D8687519`, `0x02F31B80A6ACA5B2` and
`0x0C3C2BCB6A5D9B2A`. The runner reports no unsupported features.

The [level 7 v4 replay](../../CopperMod.Amiga.Lightweight.Runner/Workloads/lemmings-3-sps0625-egyptian-level7-v4.json)
continues from the 16-lemming Level 6 rescue after the floppy READY
change. The scout connects the bridge to the exit stairs at field
157,186 and returns to the pit with five spade charges at 157,996.
One up-left cut opens the pit lip. The group is walking out by
field 158,336, and the results at 159,556 show all 16 saved. The
stepped continuation opens Level 8 at field 164,970.

Run the 2,992 inputs with the four original disks on the same PAL A1200
with `--frames 159556`, `--boot-probe <directory>` and
`--boot-probe-interval 158336`. The replay includes practice restarts.
The unmodified `1667da7` Release runner with Copper68k 1.5.19
also ran the 2,972-input bridge prefix. Its bitmaps and Chip RAM at
fields 126,557 and 157,996 match the stepped captures byte for byte.
The same Release runner matched the bitmap and Chip RAM at fields
158,336 and 159,556 in the full rescue replay. The final bitmap SHA-256
is `6E17E51A68AEC096A3720AC7F86E403962B9D441DBC9F677A06D62F1C667AAB5`.
The run ended at cycle 22,673,132,114 with real PCM and no unsupported
features. Its CPU, hardware and output fingerprints are
`0x33F4B7A2AC0FD06B`, `0xFD59095E59AE1F7E` and `0x646423BB89D73AFE`.

The Release runner from `443e570` with published Copper68k 1.5.20 also
saved all 16 using the same inputs. Both field 158,336 and field 159,556
matched the earlier bitmaps and Chip RAM byte for byte. The final cycle
count and all three fingerprints matched as well. The run produced real
PCM and reported no unsupported features.

The current PAL A1200 [Level 7 and Level 8 replay](#egyptian-level-8-completion)
saves all 21 at field 133,768 on Copper68k 1.5.24. At that result the
unmodified `763393e` runner matches all six stepped captures.

### Egyptian level 8 completion

On the same PAL A1200 and original SPS 0625 disks, the scout leaves
the starting ledge, crosses the ceiling with the shimmier and
collects 16 bricks. He builds a short staircase, survives the drop to
the lower ledge, discards the bricks and collects three hadokens.
He defeats the Potato Beast on the bottom floor. The group follows
through the opened passage and 12 of the 21 lemmings reach the exit.

| CopperScreen field | Observed checkpoint |
| ---: | --- |
| 119,639 | The scout has 16 bricks on the gold ledge. |
| 120,826 | The scout has reached the hadoken platform. |
| 121,251 | A hadoken hits the Potato Beast. |
| 123,015 | The released group descends through the opening. |
| 124,293 | The result shows 12 saved. |
| 127,433 | The stepped continuation has entered level 9. |

The unmodified `1c47340` Release runner completed the 2,137-input
[replay](../../CopperMod.Amiga.Lightweight.Runner/Workloads/lemmings-3-sps0625-egyptian-level8-v1.json)
through field 124,293 and matched the stepped results bitmap byte for
byte. Its SHA-256 is
`1DAF446700918777AA65556B02D3040CD179E85769DB38B8645B84F7041C60D5`.
The CPU, hardware and output fingerprints were `0x0BC1BE91B8329CC7`,
`0x8D10EDAD0037382A` and `0xC551C79F0B03E647`. The runner reported
no unsupported features. Use `--frames 124293` with `--boot-probe`.

The unmodified `1667da7` Release runner with Copper68k 1.5.19 cold-booted
the [3,411-input continuation](../../CopperMod.Amiga.Lightweight.Runner/Workloads/lemmings-3-sps0625-egyptian-level8-v2.json)
of the 2,992-input Level 7 rescue. This playthrough saved seven before
time expired at field 199,282. The game accepted Play Next Level, and
Level 9 gameplay was visible at field 202,763. Both BMPs and both Chip
RAM snapshots matched the stepped run byte for byte. Use
`--frames 202763 --boot-probe <directory> --boot-probe-interval 199282`.

The Level 9 entry BMP SHA-256 is
`953F9112077D4CAE87EE572302210EC9FA89679B2DCEA5F52666BA483E9DF954`.
The run ended at board cycle 28,812,933,235 with nonzero PCM and no
unsupported feature. Its CPU, hardware and output fingerprints are
`0xCA78ABB039B59E04`, `0xB3A4F6BA7AC4E332` and `0x796BCCC584A44A8D`.

The unmodified `443e570` Release runner with Copper68k 1.5.20 cold-booted
the same route and continued through Level 9. The results screen at
field 223,081 reports nine saved and offers Play Next Level. The final
capture at field 226,581 shows Level 10 gameplay. Both full bitmaps
and both Chip RAM captures match the stepped playthrough byte for byte.
The Level 9 result and Level 10 bitmap SHA-256 values are
`999A444D7B50F79A62D3BDC4D1BEE01C60E3ADA1406E4B9E31856BA3675682B9`
and `7CFBD91997A461BB4F182EC4AC91809E9C0FC992EB9E06B317AE6E71DF47EBBB`.

Append the [288-event Level 9 continuation](../../CopperMod.Amiga.Lightweight.Runner/Workloads/lemmings-3-sps0625-egyptian-level9-continuation-v1.json)
to the 3,411 inputs above, retaining the original field numbers and
event order. Run the resulting JSON on the same PAL A1200 through
`--frames 226581 --boot-probe-interval 223081` with `--boot-probe`.
The end cycle is 32,197,518,671 and the CPU, hardware and output
fingerprints are `0x908814C0455B476C`, `0x3288419861129D9B` and
`0x9366D705AD484813`. The runner reports nonzero PCM and no
unsupported feature. The Level 8 and Level 9 replays still need
independent WinUAE comparisons.

The [Level 7 and Level 8 v3 replay](../../CopperMod.Amiga.Lightweight.Runner/Workloads/lemmings-3-sps0625-egyptian-level8-v3.json)
runs 2,924 inputs from reset with the four original SPS 0625 disks
on a PAL A1200 with Copper68k 1.5.24. It saves all 21 on Level 7 at
field 133,768. Play Next Level enters Level 8 in the stepped run by
field 136,248. The scout builds a bridge, reaches the lower ledge,
throws a hadoken at the Potato Beast and clears the route for the
remaining group. The result at field 145,371 shows 12 saved.

Use `--frames 145371 --boot-probe <directory> --boot-probe-interval 133768
--boot-probe-extended`. The unmodified `763393e` runner matches the
bitmap, Chip RAM, Slow RAM, PCM, machine state and AGA display state
at both results. The Level 7 and Level 8 bitmap SHA-256 values are
`DD49E4DE9A8F81E2D59910A1D02F8426B098DCD433C4EB62A279B4E7801C07CF`
and `1DAF446700918777AA65556B02D3040CD179E85769DB38B8645B84F7041C60D5`.
The final CPU, hardware and output fingerprints are `0xB55B609290217E91`,
`0x0470EE78741C7D9E` and `0x5C1687FD8E327F7B`. The runner reports
no unsupported features. The input tape stops at the Level 8 result.

## RoboCop 3

The initial 2,100-field CopperScreen replay of SPS 0805 reached the expected
access-denied screen with no dongle fitted. With its RoboCop 3 dongle option
enabled, WinUAE 6.1 beta 23 reached the original developer logo, credits
and language selection.

The original boot code configures CIA-A PRA bit 7 as an output, samples
JOY1DAT, pulses the fire line and samples JOY1DAT again. It requires bit 8
to change across the pulse and repeats the check on the access-denied screen.
CopperScreen fits the accessory explicitly through
`LightweightA500Configuration.RoboCop3DongleEnabled` or the runner's
`--robocop3-dongle` option. The CIA output clocks the dongle's vertical
counter bit on the rising latch transition. The affected JOY1DAT readback
uses bits 8 and 0. Focused tests cover the output-direction requirement,
repeated writes, two pulses, unplugged behavior and the other port.
[WinUAE dongle model](https://github.com/tonioni/WinUAE/blob/6ae6fb6b84bb9517e0245a80fc9bdca1a8580dde/dongle.cpp#L151-L201)

The [controller-port boot probe](../../scripts/probes/new-robocop3-controller-pulse.ps1)
creates an ADF that records actual guest bus reads of both controller
ports following nine CIA-A latch and direction conditions. Run it on
a PAL A500 with Kickstart 1.3 through field 460, with and without the
dongle. With `--boot-probe-interval 460`, examine Chip RAM at `$25300`
for the `$CAFE` header, nine pairs of JOY1DAT and JOY0DAT words, and
the `$ACED` completion word.

Add `-Display` when generating the ADF to show nine bands between
cyan and magenta markers. Each band shows JOY1DAT bit 8 relative to
the first sample. Red indicates the same value and green indicates
a change. The four runs below used the same generated ADF, with
SHA-256 `545D3A5AAC458B07A34D73F746F769962F574877D785419D8920A6C2B9DB4A24`.

| PAL A500 boot probe | Dongle fitted | Dongle unplugged |
| --- | --- | --- |
| CopperScreen `7a3ebe9` with Copper68k 1.5.19 | `0 0 0 0 1 1 1 0 0` | `0 0 0 0 0 0 0 0 0` |
| WinUAE 6.1 beta 24 | `0 1 1 1 0 0 0 1 1` | `0 0 0 0 0 0 0 0 0` |

Both fitted runs toggle at each of the two driven rising edges. A
direction change with the latch low, a repeated high write, and falling
edges leave the sampled bit steady. The only difference in transitions
is the second sample, immediately after a rising PRA latch write with
PA7 set as input. WinUAE increments its vertical counter on that write.
CopperScreen requires PA7 to be an output. The CopperScreen screen
readings match the recorded Chip RAM words, and its JOY0DAT stays steady
with and without the dongle. The physical dongle's input-mode response
and electrical timing remain unverified.
[WinUAE CIA write path](https://github.com/tonioni/WinUAE/blob/6ae6fb6b84bb9517e0245a80fc9bdca1a8580dde/cia.cpp#L2016-L2026)

With `-DirectionRelease`, the probe adds a PRA readback word after
each JOY1DAT and JOY0DAT pair and samples after 16 NOPs. It separates
a direction change that releases a low output from a PRA high write
while PA7 is already an input. The end marker moves to `$25338`. The
nine display bands still show JOY1DAT bit 8 relative to the first
sample. The generated disk with `-Display -DirectionRelease` has SHA-256
`DE8A12F24A2710DB47ABFB7F2709FEBB569B29872E7BA4E307CA5B5CFD321F36`.

CopperScreen `30bca13` with Copper68k 1.5.19 completed both runs
with the same Kickstart 1.3 ROM and boot-probe settings.

| PAL A500 direction-release probe | Nine samples |
| --- | --- |
| CopperScreen CIA-A PRA bit 7, fitted and unplugged | `0 1 1 1 0 1 1 1 0` |
| CopperScreen relative JOY1DAT bit 8, fitted | `0 0 0 0 0 1 1 1 1` |
| CopperScreen relative JOY1DAT bit 8, unplugged | `0 0 0 0 0 0 0 0 0` |
| WinUAE 6.1 beta 24 relative JOY1DAT bit 8, fitted | `0 0 1 1 1 0 0 0 0` |

Both fitted counter traces stay steady when DDRA releases the low
output. CopperScreen's CIA readback rises at that point and stays
high across the input-mode latch writes. The WinUAE counter toggles
on the input-mode high write. Both fitted counters toggle on the
driven rising edge. The 8520 specification describes the port's
passive pull-ups. The dongle's response to a direction-only release
on a physical A500 remains unverified.
[Commodore 8520 pin behavior](https://www.devili.iki.fi/Computers/Commodore/C1581/Service_Manual/Page_07.html)
[WinUAE rising-latch change](https://github.com/tonioni/WinUAE/commit/2686fcfd84674707f5553ed8c1bedf5daaf6c620)

With the accessory enabled, the PAL A500 replay passed protection and
entered English Movie Adventure, including the Delta City introduction
and the animated Mediabreak. A separate 11,600-field replay entered
Arcade Action, selected the driving scenario from the headlines and
accelerated and steered the car with the cursor keys. Both replays used
the unmodified disks. WinUAE also reached playable driving. The right
dashboard fascia matched all 11,620 sampled RGB values from independent
driving captures. The comparison uses CopperScreen x=732–897, y=174–243
and WinUAE coordinates `x - 198`, `2 * y - 54`.

The driving replay ended with CPU fingerprint `0xBEC477F258AD96EC`,
hardware `0x800B30BC29E9F590` and output `0x0730A40FB12432B0`, with no
unsupported feature report. The same build without the accessory still
showed access denied. The Release solution build passed with zero warnings.
Engine diagnostics passed 1,427 tests and skipped seven optional native
cases. Physical dongle signal timing and later missions remain unverified.

### Arcade gyropack trials

The original three-disk release selected F4 at the Arcade Action headlines
and entered the gyropack trial by field 10,500 on CopperScreen. The HUD showed
the altitude, thrust, heading and cannon ammunition. F2 switched to the
external camera by field 10,625. The recorded cursor-key inputs then
exercised pitch and bank. The Release replay mounts the original disks in
DF0–DF2 with Kickstart 1.3, PAL A500 settings and `--robocop3-dongle`. It
runs for 11,525 fields with a boot-probe interval of 125.
[Gyropack input script](../../CopperMod.Amiga.Lightweight.Runner/Workloads/robocop3-sps0805-gyropack-v1.json)
[RoboCop 3 manual](https://www.gamesdatabase.org/Media/SYSTEM/Commodore_Amiga/Manual/formated/Robocop_3_-_1992_-_Ocean_Software_Ltd..htm)

WinUAE 6.1 beta 23 also entered the flight trial at normal speed after
loading the original disk C. The lower HUD matches all 13,440 sampled
RGB values across WinUAE columns 60–699 and even rows 444–484. The score
and efficiency line matches all 4,941 samples across columns 72–620 and
even rows 142–158. The mapping to CopperScreen is
`nativeX = x + 198` and `nativeY = (y + 54) / 2`. The 3D scene and
objective text were captured at different times.

Commit `2a9c1b8` exposed a CIA timer phase error during Kickstart disk
startup. Its CIA timing change reproduced Guru `0000000B.00C01570`
before the first guest input. The timer start and interrupt publication
correction restores the flight replay. The unplugged control still shows
Access Denied at field 2,500.
[CIA timing evidence](ISSUES.md#lwa-cia-004--e-clock-timer-startup-and-request-publication)

The Release replay completed 11,525 fields with CPU fingerprint
`0xF8A298BB399D8448`, hardware `0x9AE3C0F9EA81CDCC` and output
`0x92C1DCD5B222DA8B`. It reported no unsupported features.

The unmodified Release runner from `7a3ebe9` with Copper68k 1.5.19
replayed the same inputs and entered the flight HUD at field 10,500
and the external camera at 10,625. Both captures match all 13,440
lower-HUD and 4,941 score and efficiency samples from the retained
WinUAE flight capture. The full run matches 81 of 94 bitmaps from the
earlier CIA-corrected replay. The flight scene differs at fixed fields
and the trial objective remains unverified. The run reached field
11,525 with no unsupported features. The CPU, hardware and output
fingerprints are `0x3ED66F98D51C3EBE`, `0x4F7BE3DC682B7D10` and
`0x38E7CC4967212B51`.

The first bitmap difference from the earlier CIA-corrected replay
is the Game Options fade at field 4,250. The text occupies the same
pixels and 1,608 of those pixels differ in color. A field-by-field
capture reproduces the earlier bitmap byte for byte on the next
field with Copper68k 1.5.19.

The floppy change `667fdb9` retains the original-disk gyropack entry
with Copper68k 1.5.19. The field 10,500 capture matches all 18,381
sampled WinUAE HUD pixels. The unplugged control displays Access Denied
at field 3,000. Both runs reached their requested fields without an
unsupported feature report. The separate engine diagnostics passed
1,661 tests with seven optional skips.

The unmodified `30bca13` Release runner includes the OCS Denise
display-window change `960bebf`. All 25 fitted and seven unplugged
bitmaps and Chip RAM captures match the floppy-timing replays. The
field 10,500 flight capture again matches all 18,381 sampled WinUAE
HUD pixels. The production solution builds with zero warnings, and
the separate engine diagnostics pass 1,666 tests with seven optional
skips.

### Movie Adventure pursuit

The original SPS 0805 disks pass protection on CopperScreen `6f60ced`
with the dongle fitted. The same Release build without a dongle shows
Access Denied at field 3,000. CopperScreen and cycle-exact WinUAE 6.1
beta 24 both play the Delta City introduction and enter the first
pursuit through the Movie Adventure story. The CopperScreen run enters
the cockpit by field 15,500 after loading the original Disk 2 from DF1.

The same coordinate mapping as the gyropack comparison applies here.
At CopperScreen field 4,500, all 128,000 sampled Delta City pixels
match WinUAE x=60–699 and even y=82–480. In pursuit, the CopperScreen
field-24,500 capture matches 127,406 of 128,000 samples at x=60–699
and even y=34–432. All 594 differences fall within x=60–333 and even
y=146–164, where the captures show traffic in different positions.
The right dashboard fascia (11,620 samples), score and efficiency
readout (5,560), and map (6,490) match exactly.

Use the [Movie Adventure driving replay](../../CopperMod.Amiga.Lightweight.Runner/Workloads/robocop3-sps0805-movie-chase-v1.json)
with the same PAL A500 profile, all three original disks, and
`--robocop3-dongle --frames 16800 --boot-probe <directory>`.
It uses F8 for the suspect camera, cursor inputs for acceleration
and steering, then F1 to return to the cockpit. WinUAE also
responded to F8 during independent Movie Adventure gameplay.
The CopperScreen Release replay completed every field without
reporting an unsupported feature. CPU, hardware and output
fingerprints are `0x17CBE0F25A39A641`, `0xBD4A029289E0FCC1` and
`0x779A90B19138A602`, respectively. The replay covers the pursuit
opening and camera controls.

The [extended pursuit replay](../../CopperMod.Amiga.Lightweight.Runner/Workloads/robocop3-sps0805-movie-chase-v2.json)
uses 70 inputs through field 18,293 on `30bca13` with Copper68k 1.5.19.
With the same PAL A500 setup and fitted dongle, the original disks
reach the suspect view at field 16,000, the cockpit at 16,500, and
the F9 camera after further steering and throttle inputs at 18,293.
The final camera shows 87% efficiency and a zero score. The pursuit
objective remains unverified. The Release run reports no unsupported
features and ends with CPU `0x8D0F549FDC0C9E7F`, hardware
`0x69CB6BB3855CBF41` and output `0xC3B7024B5171658B`.

### Retention after CIA and OCS timing changes

The unmodified Release runner at `2fa175b` completed the same 16,800-field
Movie Adventure workload on the original SPS 0805 disks. With the dongle
fitted, it passed protection, showed the suspect van under F8 at field
16,000 and returned to the cockpit under F1 at field 16,500. The
unplugged control showed Access Denied at field 3,000.

Of the 35 paired captures against `6f60ced`, 31 BMPs match byte for byte,
including the Delta City introduction at field 4,500 and the suspect van
at field 16,000. The turret and pursuit captures at fields 12,500,
15,500, 16,500 and 16,800 differ in 2,804, 1,112, 10,760 and 4,078 RGB
pixels respectively, out of 284,204 pixels per capture. The unplugged
comparison differs by 28 RGB pixels on the last two rendered text rows.
Later objectives and physical dongle timing remain unverified.

The timing boundary replay used the same pinned Copper68k 1.5.16 binary.
On `147a9da`, all 35 captures and all three terminal fingerprints match
`6f60ced`. At the CIA reload change `e2b8789`, the game instead shows
Guru Meditation `#00000004.00C01570`. The same alert persists on
`edb8cf2`, both with the dongle fitted and with it unplugged. Its first
differing bitmap in the 500-field samples is field 1,000.

The OCS external-sync resume change in `3bffc78` restores boot and the
field 4,500 Delta City bitmap. The same commit extends an optional CIA
bus lookahead that Copper68k 1.5.16 does not expose. Applying that
lookahead change alone to `edb8cf2` reproduces the Guru bitmap and the
CPU, hardware and output fingerprints at field 4,500. The OCS resume
change preserves the remaining horizontal cycles before the vertical
strobe and their phase relative to the CIA E-clock.

The replay completed without an unsupported feature report. Its CPU,
hardware and output fingerprints were `0x3E2A6239F5C364CD`,
`0x7690763AA7709B18` and `0xFAD351F2048581C1`. The Release solution
built with the retained local FileSystem Service feed. The separate
engine diagnostics passed 1,629 tests with seven optional skips.

### Postincrement EOR prefetch during boot

The original SPS 0805 disks reach Guru `0000000B.00C01570` before
the protection check on the PAL A500 with Copper68k 1.5.19.
The result repeats with the dongle fitted and unplugged, and with
scalar CPU execution. The predecessor of the short-field boot change
`49592d8` reaches the title with the same ROM and disk images.

The two startup variants produce identical decompressed code at
field 416. In the short-field run, a Chip RAM wait changes the
prefetch phase. The word-sized postincrement EOR at `$8D6C` writes
`$62B1` to `$8D6E` before the successor refill. Executing that
replacement word takes the guest away from the expected instruction
sequence and eventually into the line-F exception. Controls that keep
or discard the last disk DMA word both reproduce the failure.

The [68000 EOR prefetch probe](../../scripts/generate-68000-eor-prefetch-probe.ps1)
boots on the same PAL A500. It modifies a word that the 68000 is
about to execute and records D0 and the modified RAM word at chip
address `$70000`. Generate the disk with
`./scripts/generate-68000-eor-prefetch-probe.ps1 -Path eor-prefetch.adf`.
Stock WinUAE 6.1 beta 24 and a local Copper68k
build with prefetch between the operand read and write return
`$3E00, $7071` in all eight cases. Copper68k 1.5.19 returns
`$0071, $7071`. The last word is the completion marker `$600D`.

The development package `1.5.20-dev.robocop-eor.1`, built from
1.5.19 with the EOR change, reaches the Movie Adventure pursuit at
field 18,293 with the fitted dongle and shows Access Denied at
field 3,000 with it unplugged. It uses the original 70-input script
and PAL A500 configuration above.

The [Copper68k source correction](https://github.com/ilehtoranta/CopperMod/commit/1b1bcc82c1b41def44fb1124ee176873b2945cab)
also reached the pursuit at field 18,293 using the development package
`1.5.20-dev.robocop-eor.2`. The unplugged control showed Access Denied
at field 3,000. The full Copper68k Release suite at the correction
commit passed 5,948 tests and skipped 109. CopperScreen engine
diagnostics passed 1,673 tests and skipped seven optional native tests.
The P.P. Hammer ladder replay matched all three retained bitmaps.

The Windows x64 Release solution at `2e71df0` built with zero warnings
using the published dependencies and using the trial CPU package with
`CopperStart.FileSystem.Service 0.5.0-dev.16-robocop-eor.2`. This
private service package updates the exact CPU dependency in its metadata.
Its service assembly matches published `0.5.0-dev.15` byte for byte,
including the embedded ROM. Both builds passed the same 324 desktop
disk-image and file-viewer tests and 186 CopperDisk tests.

### Published Copper68k 1.5.20

CopperScreen `443e570` built the Release runner with the published
Copper68k 1.5.20 package and locked restore. The same PAL A500, original
SPS 0805 disks and 70-input workload entered Movie Adventure pursuit
with the dongle fitted. The F9 camera showed 57% efficiency and zero
score at field 18,293. The run ended at cycle 2,599,291,496 with real
PCM and no unsupported features. The CPU, hardware and output
fingerprints were `0xEEA3773C53746FE7`, `0x586CE3B825501133` and
`0xE24AF6EB43796195`.

Six of the eight fitted captures matched the earlier `robocop-eor.2`
bitmaps. The pursuit captures at fields 18,000 and 18,293 differed.
The unplugged control showed Access Denied at field 3,000, with both
recorded bitmaps and Chip RAM images matching the previous control.
The pursuit objective and physical A500 timing remain unverified.

Engine diagnostics passed 1,674 tests and skipped seven optional
native tests. The full solution restore could not resolve the locked
`CopperStart.FileSystem.Service` 0.5.0-dev.16 package from the
available feeds.

### OCS blitter interrupt visibility during boot

On the original SPS 0805 disks and PAL A500 configuration, stock
`763393e` with Copper68k 1.5.24 shows the fitted-dongle credits at
field 3,000 and reaches the F9 pursuit view at field 18,293. The
unplugged run shows Access Denied at field 3,000. The fitted
run uses the same 70 inputs from the v2 pursuit replay, has real
PCM, and reports no unsupported features.

Replacing only the Lightweight engine assembly with `a950a4e`
reproduces Guru Meditation `0000000B.00C01570` before the protection
check. The runner, CPU package, media and inputs are identical.
The engine source difference defers the Paula request and CPU IPL
until four CCK after OCS/ECS blitter completion.

The first different field-end cycle is at field 206. Both traces
start the `$0D20` blit at raster 43 CCK 103 and record Agnus
completion at raster 65 CCK 193. The corrected engine publishes
the request at CCK 197. The following INTREQR read at `$FC0D2E`
returns `$1040` in both runs and occurs four CCK later with the
correction. The first different framebuffer is at field 500. The
traced replays reproduce the respective stock captures at fields
1, 400 and 500. The standalone PAL A500 probe independently
verifies the [four-CCK request and IPL delay](ISSUES.md#flexible-zoom-on-pal-ocs).

The current pursuit ends at 47% efficiency, compared with 57% at
the same field on `b9cd777`. The field 15,750 cockpit bitmap agrees
with the earlier run. The later pursuit phase still needs an
aligned comparison. The boot pair, field hashes and bus traces are
under `artifacts/accuracy-1524/stock-763393e/robocop-movie/`.

### OCS disk completion and pursuit timing

Two Release runs used the same ROM, SPS 0805 disks, 70 inputs and
Copper68k 1.5.20. The control replaced only the engine assembly, built
from `443e570` with `LightweightDiskDma.cs` from the parent of `1667da7`.
At field 18,293 the control matches the earlier `robocop-eor.2`
pursuit bitmap, Chip RAM and all three fingerprints exactly. The
unmodified engine reproduces the published-package capture. Both runs
reached the pursuit with real PCM and no unsupported features.

The first difference in per-field Chip RAM hashes is at field 3,287.
During the DF0 track 100 read, both variants write `$4952` to `$7474`.
At cycle 466,848,050, line 179 and CCK 12, the current engine latches
DSKBLK and discards the queued `$5445`. RAM at `$7476` retains `$2529`.
The control writes `$5445` there and latches DSKBLK 454 CPU cycles
later, at CCK 12 on the next line. The trace builds match their paired
Release bitmap and Chip RAM captures at field 3,500.

Stock cycle-exact WinUAE 6.1 beta 24 also ran this loader. Its track 100
read requested `$1BFF` words into `$3C7A` and logged `$7476` at
completion. The reference did not use the same starting disk phase.
The [WinUAE disk output path](https://github.com/tonioni/WinUAE/blob/bc946ffbb74b1217e023fd7c2d6246bfd6e2de12/custom.cpp#L11694-L11710)
can log completion before the pointer increment for the current DMA
slot. A later run captured the actual Chip RAM writes through the
[WinUAE debugger's disk DMA watchpoints](https://github.com/tonioni/WinUAE/blob/bc946ffbb74b1217e023fd7c2d6246bfd6e2de12/custom.cpp#L5218-L5243).
Separate watchpoints on CPU writes to DSKLEN delimit each read. Both
reads requested 7,167 words at `$3C7A` and logged completion at `$7476`.

| DF0 track | WinUAE start and completion fields | Last accepted RAM word | RAM at `$7476` after the read |
| ---: | --- | --- | --- |
| 99 | 3,384–3,396 | `$4915` at `$7476` | `$4915` |
| 100 | 3,411–3,424 | `$5114` at `$7474` | `$4915` |

The track 100 read completed without overwriting the word from
track 99. CopperScreen's track 100 trace also ends at `$7474`.
The two runs start the read at different disk phases, so this confirms
the accepted address boundary for the observed reads. Comparison of DSKBLK
timing at the same serial alignment remains open. The watchpoint log SHA-256
is `084D8C0D93D5A28D6822E5622D6F4908AAD58A9A79D7535B9C53076FDD9A4ED5`.

Another stock run broke on the `$7474` DMA write during track 100.
At the next debugger stop, line 192 H19 of field 3,424, INTREQR bit 1
was clear. Instruction stepping found it clear at H88 and set at H96.
The earlier word `$1492` at `$7476` survived through H168 with no
additional watched DMA writes. This sequence matches the empty-FIFO
serial completion path. Its starting disk phase differs from the
CopperScreen OUTC completion. The instruction-step log SHA-256 is
`5A8DB97C8A3533A42B5B2AE6A6DC6C39E11A256A45255BD804F6DEEA0B31EFAD`.
[WinUAE empty-FIFO completion](https://github.com/tonioni/WinUAE/blob/bc946ffbb74b1217e023fd7c2d6246bfd6e2de12/disk.cpp#L4082-L4105).

The `b9cd777` Release runner repeated the fitted-dongle pursuit after
the Paula audio reload change. All eight sampled bitmaps, Chip RAM,
Slow RAM and PCM captures match `443e570`, including field 18,293.
The final board cycle, CPU and hardware fingerprints match. The
combined video and audio fingerprint across the full replay changes
from `0xE24AF6EB43796195` to `0x18A743D52C07765D`.

The field-by-field diagnostic identifies the change in PCM. All 18,293
complete framebuffers match. PCM differs in 35 fields between 16,080
and 17,587. The field-end cycle differs at 16,080, 17,443, 17,576 and
17,578. The final pursuit frame and its PCM match. The diagnostic uses
one runner and swaps only the engine assembly. Its full-frame SHA-256
records are retained under `artifacts/paula-output-field-probe/buffered/`.

A separate capture at the first differing field, 16,080, matched the
full framebuffer and Slow RAM. Chip RAM differs. Of the 961 stereo
sample pairs, 691 differ in the right channel. All left-channel
samples match, and the largest right-channel delta is 368 in signed
16-bit PCM units.

Bounded Paula tracing reproduces both original field-hash logs through
field 16,080. The first traced state difference is channel 2 accepting
its final word, `$0000` from `$032810`, at board cycle 2,284,714,910.
The corrected engine reloads `$05ACA6` and arms the delayed audio
interrupt at that slot. Both engines still read `$0000` from
`$05ACA6` on the next channel 2 transfer. They latch the loop
interrupt at cycles 2,284,716,206 and 2,284,717,726 on `b9cd777`
and `443e570`, respectively.

The guest disables channel 1 DMA 1,522 cycles earlier on `b9cd777`.
This removes two channel 1 reads, including the `$FFFD` word from
`$05C236`, and an earlier channel 2 disable removes another
`$0000` read. All 830 channel 3 reads match over the trace window.
The PCM first differs at zero-based pair 270 in field 16,080, on
the right output that mixes channels 1 and 2. The game-specific
interrupt observation still needs a phase-aligned WinUAE trace.
The instrumentation and logs are in
`artifacts/paula-output-field-probe/robocop-paula-slot-causality/`.

The CPU trace reproduces both field-hash logs and links this earlier
request to the guest's DMA writes. Both runs enter the level 4
handler from `$019D3C` 20 board cycles after latching the loop
request. At entry the CPU-visible request mask is `$07C0` and
INTENA is `$4228`, so channel 2 is the only enabled source.
The handler reads INTREQR at `$03455A` and disables channel 1
at `$0345E6`. In the old run it handles a second channel 1
request before disabling channel 2 at `$03462A`. The CPU
dispatch, register reads and writes are retained in
`artifacts/paula-output-field-probe/robocop-paula-cpu-interrupt/`.

Stock cycle-exact WinUAE 6.1 beta 24 resumed the saved Delta City scene,
entered the pursuit and played the F8, throttle and F9 inputs. Before
the inputs, all 336 sampled Chip RAM bytes match CopperScreen field
16,080 across the handler and the three sample windows. Over reference
fields 12,177–12,548, the watches record 458 events with no evictions.
WinUAE reads channel 2 word `$0000` at `$05ACA6` 19 times. Channel 1
reads each of `$05C232`, `$05C234` and `$05C236` 11 times, returning
`$0001`, `$0000` and `$FFFD`, respectively.

The reference shows the explosion with 99% efficiency. The CopperScreen
capture shows a different pursuit phase at 94%. The reference INTREQR
watch records PC `$02950A`, and its matched DMA disables come from
`$C602DE`. The CopperScreen audio interrupt trace reads INTREQR
from the handler at `$03455A`. The checkpoint, watches and byte-window
comparison are in
`artifacts/challenging-games/robocop-3/winuae-beta24-pursuit-audio/camera-throttle/`.
[WinUAE GDB watchpoint documentation](https://github.com/tonioni/WinUAE/blob/master/README_unix.md#gdb-debugging)

The retimed reference start restores the Officer Lewis briefing.
All 128,000 cockpit pixels match CopperScreen field 15,750, sampled
at native x=258–897 and y=44–243 with WinUAE coordinates
`x - 184` and `2 * y - 51`. The same camera and throttle inputs
then bring both engines to the 94% efficiency crash. The smoke
and explosion captures have different animation phases.

WinUAE reads the channel 2 final word at `$032810` and the reloaded
word at `$05ACA6`, both `$0000`. The handler at `$03455A` reads
INTREQR values `$07C0`, `$0740` and `$0640` once each. It clears
channel 1 DMA at `$0345E6` between the second and third reads, and
then clears channel 2 DMA at `$03462A` and acknowledges its request
at `$03463A`. The corrected CopperScreen trace has the same sequence.
The earlier CopperScreen engine handled `$0740` twice in this passage.

The same reference inputs reproduce the sequence with individual
watchpoint stops in WinUAE field 331. The last three measured intervals,
starting at the channel 1 DMA disable, are 188, 182 and 40 CPU cycles
in both traces. The first two CPU-only intervals differ by two and
four cycles. WinUAE exposes debugger stop cycles, and CopperScreen
records bus-access cycles. The physical DMA-output intervals remain
unverified by these stop timings. The checkpoint alignment, logged
accesses and stop positions are in
`artifacts/challenging-games/robocop-3/winuae-beta24-pursuit-audio/`.

#### Channel 2 loop interrupt probe

The [bootable probe](../../scripts/generate-paula-paired-irq-probe.ps1)
enables channels 1 and 2 and enables only the channel 2 interrupt.
The level 4 handler acknowledges the startup request. At the next
request it disables channel 1 DMA, then stops and masks channel 2.
Generate a boot disk with `-Path <file.adf>` and choose
`-Channel2Length 1` or `-Channel2Length 3`. Boot on PAL OCS with
Kickstart 1.3, 512 KiB Chip RAM and 512 KiB Slow RAM. In CopperScreen,
run through field 350 with the extended boot probe. The 18-byte result
at `$70000` starts with `$5041` and ends with `$600D`.

Stock cycle-exact WinUAE 6.1 beta 24 and both CopperScreen builds read
INTREQR `$0320` on each entry and sample VHPOSR `$6653` in the startup
handler. Their raster samples before enabling DMA differ. The later
measurements are shown below. The final column compares the complete
ordered address and word sequence for the two sample buffers.

| AUD2 words | Engine | Loop handler VHPOSR | VHPOSR after channel 1 DMA off | DMA reads against WinUAE |
| ---: | --- | --- | --- | --- |
| 1 | WinUAE and both CopperScreen builds | `$6A67` | `$6A7F` | All five match |
| 3 | WinUAE and `b9cd777` | `$6D7A` | `$6D92` | All eight match |
| 3 | `443e570` | `$708D` | `$70A5` | Two additional reads |

The old three-word loop reaches the handler 1,400 board cycles later.
Before shutdown it also reads `$7F80` at `$061000` for channel 2 and
`$1005` at `$06000A` for channel 1. The corrected engine and WinUAE
both finish channel 2's block at `$061004` and stop channel 1 after
`$060008`. Instrumented CopperScreen runs reproduce the uninstrumented
field hashes and final Chip RAM. The probe verifies this DMA and guest
interrupt sequence independently of the scene timing. Evidence is
under `artifacts/paula-output-field-probe/paired-channel-irq-fixture/`.

### Protection and pursuit after the Alice refresh change

The `41a11f8` Release engine with Copper68k 1.5.24 replayed the
original SPS 0805 disks on the PAL A500. With the dongle unplugged, the
game showed Access Denied at field 3,000. With the dongle fitted, the
[Movie Adventure replay](../../CopperMod.Amiga.Lightweight.Runner/Workloads/robocop3-sps0805-movie-chase-v1.json)
showed the Delta City introduction at field 4,500, the F8 suspect
camera at 16,000 and the F1 cockpit at 16,500. Both runs completed
with real PCM and no unsupported report.

Sixteen of 35 fitted captures match the earlier `2fa175b` run
pixel for pixel. The introduction and pursuit captures at fields
4,500, 16,000 and 16,500 differ by 29,374, 2,218 and 24,376 RGB
pixels respectively, out of 284,204 per capture. The fitted run ends
with CPU, hardware and output fingerprints `0x76D6550F61D2BFBF`,
`0x8482BC74E3652075` and `0xC81DF26015098CEC`. The two protection
outcomes and observed gameplay controls are retained. The cause of
the capture differences and completion of the pursuit remain open.

## Secondary compatibility checks

### Sly Spy: Secret Agent

The PAL A500 check uses the two original Ocean disks, SPS 1259. The ZIP
SHA-256 is `BB3565CDF20CDDEA1DBF2DFF7B4AE6C4C2FBACDF834A05CC3E07F37248BBD1B4`.
The WinUAE 6.0.3 changelog associates this title with a DDFSTRT update
while the previous value matched.
[WinUAE changelog](https://github.com/tonioni/WinUAE/blob/6ae6fb6b84bb9517e0245a80fc9bdca1a8580dde/od-win32/winuaechangelog.txt#L201-L205)

CopperScreen `3c98591` with Copper68k 1.5.12 passed the credits, briefing
and opening skydiving stage. The replay pulsed port 2 fire for 12 fields
every 450 fields from field 4,050 through 7,650. The game accepted the
default agent number, scrolled the sky and awarded 400 points. At field
8,000 it reported BPLCON0 `$5000`, DDFSTRT `$0038`, DDFSTOP `$00D0`
and no unsupported feature.

An independent cycle-exact WinUAE 6.1 beta 23 capture also showed 400
points in skydiving. All 29,256 RGB samples of the equipment panel matched.
The full HUD matched 58,620 of 58,880 samples with game timer and animation
at different phases. The equipment panel comparison samples CopperScreen
x=580–897, y=207–298 at WinUAE coordinates `x - 198`, `2 * y - 54`.
The source capture SHA-256 hashes are
`4AB3F3545CB7CEA1F26570B129001704B53D4BE1B55EC40A0B4BCD56154836CD`
for CopperScreen and
`EF78228DECE8DB2C001DC0F48F05F1D0AC56C89F5D04C4ABA69725921EFF7E12`
for WinUAE. A longer CopperScreen replay used directional and fire input,
scored 800 and drew the deployed parachute over the city at field 10,400.
The specific rasterline behind the historical report and later stages remain
unverified.

### Katakis

The PAL A500 check uses Rainbow Arts Katakis v1.1, SPS 0347. The archive
SHA-256 is `E305FC1207791952D5E1E0BF28281421C4A2F7F40C4EE004957154CEECB5731E`.
At the title's insert-disk prompt, move disk two to DF0. The replay mounts
it at field 4,200 and reaches the opening gameplay at field 6,800. WinUAE
6.1 beta 23 also boots past the prompt with disk two in DF0.
[UAE changelog on Katakis and exception 3](https://github.com/tonioni/WinUAE/blob/6ae6fb6b84bb9517e0245a80fc9bdca1a8580dde/ChangeLog#L2245-L2248)

The loader executes `TST.L (A6)` at `$0007F016` with the odd address
`$00DFF001`. CopperScreen with Copper68k 1.5.12 fetches vector 3 during
field 4,421 and enters the same `$000000C0` handler as WinUAE. The seven
stack words at `$00C7FFEC` match exactly in both engines:
`4A95 00DF F001 4A96 2004 0007 F018`. They record the fault address,
opcode, status and saved PC `$0007F018`. The comparison reads the stack
words directly; WinUAE's one-line exception log reports `$0007F018` in
its fault-address field for this case.

All 4,851 RGB samples in the high-score panel match the independent
WinUAE capture at CopperScreen x=472–702, y=246–266 and reference
coordinates `x - 198`, `2 * y - 54`. The other gameplay objects were
captured at different times. The address-error route required no code
change. Later stages and physical timing remain open.

### Days of Thunder

The PAL A500 check uses the original Mindscape disk, SPS 0285, with archive
SHA-256 `48073E1FFD0EE3CE79387C8FF620F8446B4F9BF8706C83AA7D627B0DE745AAEB`.
The WinUAE history identifies an incorrect CHK exception return address
in this game. With Copper68k 1.5.12, CopperScreen booted through the
credits to the options screen at field 5,500. All 128,000 RGB samples of
the options screen matched stock cycle-exact WinUAE 6.1 beta 23 over
CopperScreen x=258–897 and y=44–243 using WinUAE coordinates
`x - 198`, `2 * y - 54`.
[WinUAE CHK history](https://github.com/tonioni/WinUAE/blob/6ae6fb6b84bb9517e0245a80fc9bdca1a8580dde/od-win32/winuaechangelog.txt#L19712-L19723)

Selecting Go to Trials reached the qualifying cockpit on both engines.
The CopperScreen replay pulses fire for 15 fields at 2,600, 3,100,
3,600, 4,100, 4,600 and 5,100. In the options menu it presses down for ten
fields at 5,900, 5,960, 6,020 and 6,080, then up over 6,112–6,117 and
fire over 6,140–6,145.
At field 8,200 all 27,520 samples in the upper trim and upper dashboard
match the independent WinUAE capture using the same coordinates. The
regions cover x=258–897 and rows 44–57 and 174–202. Both engines responded
to the gear and throttle inputs in qualifying.
[Days of Thunder manual](https://www.lemonamiga.com/doc/days-of-thunder/435)

The [bootable 68000 probe](../../scripts/generate-68000-chk-probe.ps1)
checks `CHK.W #5,D0` with operands −1, 6 and 5. The first two take vector 6.
Each writes the saved SR, saved PC and expected resume PC to Chip RAM at
`$00070000`. The third resumes without another exception and writes the
`$BEEF` completion marker. Read 22 bytes in the CopperScreen Chip RAM
capture or run `DBG m 70000 2` in WinUAE. Both produced the same records:

| Operand | Saved SR | Saved PC | Expected PC |
| --- | --- | --- | --- |
| −1 | `$2708` | `$0000158C` | `$0000158C` |
| 6 | `$2700` | `$00001596` | `$00001596` |

The probe requires no CPU correction. The original game's CHK stack frame
and progression from qualifying to the full race remain open.

### Spindizzy Worlds

The PAL A500 check uses the Electric Dreams disk, SPS 1179, with archive
SHA-256 `8E9DB60BCEEB7EF9BF3D7935ECF97DC2B5A4B016378AADB9E018302061612000`.
The WinUAE history groups this title with P.P. Hammer in its blitter
timing changes. Both cycle-exact WinUAE 6.1 beta 23 and CopperScreen
entered the Easy cluster's Ramp Run world. Cluster selection requires
holding the direction through the fire-button release.
[WinUAE blitter changelog](https://github.com/tonioni/WinUAE/blob/6ae6fb6b84bb9517e0245a80fc9bdca1a8580dde/od-win32/winuaechangelog.txt#L19208-L19211)
· [Spindizzy Worlds manual](https://www.lemonamiga.com/doc/spindizzy-worlds/1516)

The replay pulses port 2 fire for 12 fields at 2,400, 3,000, 3,600, 4,200
and 4,800. It holds left at 6,550, adds fire at 6,570, releases fire at
6,600 and releases left at 6,640. A fire pulse at 6,800 enters Ramp Run.
Holding down for 30 fields from 7,220 moves GERALD down the ramp and
scrolls the scenery. The space bar at 7,270 brakes the movement.

At field 7,220, the landscape matched 69,590 of 69,696 RGB samples in
the reference capture. All 106 differences lie within GERALD's animated
sprite area at x=724–751, y=120–134. The right clue panel also matches all
3,131 samples. The comparison uses CopperScreen landscape coordinates
x=290–865, y=92–212 and clue panel coordinates x=760–860, y=215–245,
mapped by `x - 198`, `2 * y - 54`.

The Release replay reproduced the starting and scrolled captures byte for
byte through field 7,360 and reported no unsupported feature. This checks
the opening terrain redraw. Further worlds and independent measurements of
the title's blitter activity remain open.

### Alien Breed 3D

The original Team 17 AGA release, SPS 0624, uses two disks. Its archive
SHA-256 is `A7AFF0D799FB1D0C31483F370B871E2D42F779106EA99A0758D6C3C6028A0E03`.
Both engines use a stock PAL A1200 with 2 MiB Chip RAM and Kickstart
3.0 revision 39.106. The boot disk starts in DF0 and the level disk in DF1.
The guest waits for the level disk in DF0 before asking for the printed code.

On `2bd3ac3`, the original loader remained in its fade at field 8,250.
The loop at `$94B8A` reads bit 5 of the low byte of `INTREQR`, explicitly
acknowledges VERTB, and updates the palette. CopperScreen entered the
level-3 handler early enough for it to clear VERTB before almost every
foreground read. WinUAE 6.1 beta 23 advanced 14 fade steps between adjacent
register captures about 0.31 seconds apart. Its DMA trace shows the
foreground read of `$DFF01F` with bit 5 set before interrupt entry.
[WinUAE 020 interrupt dispatch](https://github.com/tonioni/WinUAE/blob/ee784914c8d61bb503d137e358b22fcc4758a294/newcpu.cpp#L4864-L4884)

The stock AGA 68EC020 path now qualifies the pin at the motherboard clock
and defers entry through the instruction after the pending sample. A second
check at the same CPU boundary cannot advance recognition. The same window
on A1200 and CD32 uses the canonical board clock. The 68EC020 samples IPL
on consecutive falling edges. The implementation approximates that timing
at instruction boundaries. Physical sampling, short pulses and mask changes
around instruction retirement still need qualification.
[Motorola M68020 User's Manual, section 6.1.9](https://www.nxp.com/docs/en/reference-manual/M68020UM.pdf)

The [bootable VERTB polling probe](../../scripts/generate-ec020-vertb-poll-probe.ps1)
has SHA-256 `407EE938D0E127DFADE8882C35BC20EE06D83B1D2CF4B103A6E3D5C82F21E95F`.
The word at `$70000` counts successful foreground polls and the word at
`$70002` counts handler entries. After 400 fields the baseline reported
`$0001,$00F2`, and the corrected Release reported `$00F2,$00F2`. Running
`DBG m 70000 2` in stock WinUAE after boot also gave equal counts. The
board-level automated regression checks both normal and scalar execution.

The corrected Release replay reached the level-disk prompt by field 4,800.
It mounted disk 2 in DF0 at 5,000 and pulsed the left mouse button for 15
fields at 5,200, 5,500 and 6,000. It entered the three digits from the
original codebook at 7,000, 7,020 and 7,040, pressed Return at 7,060 and
pressed Space at 7,350 and 7,650. Each key was released eight fields later.
The first playable room appears at field 7,950. Up at 8,100–8,140 moves
toward the door and Right at 8,300–8,330 turns the view. The 8,500-field
Release replay reported no unsupported feature.
[Original manual](https://amigaland.de/wp-content/uploads/2024/03/Alien-Breed-3D-Manual-DE-ENG-FR-IT.pdf)
· [Original codebook](https://amigaland.de/wp-content/uploads/2024/03/Alien-Breed-3D-Code-book.pdf)

At the opening position, 59,904 of 59,904 RGB samples in the 3D viewport
and 5,456 of 5,456 samples in the visible right border match WinUAE.
The comparison maps the 720×568 WinUAE capture to the raw CopperScreen
field using `(2*x + 400) mod 1816` and `floor(y/2) + 27`. The viewport
covers reference x=186–569 and even y=38–348. The right border covers
x=698–719 and even y=50–544. The left and right HUD samples match
31,736 of 31,744 and 31,482 of 31,496 respectively. The mismatches are
confined to one horizontal row on the left and the animated ammunition
bar on the right. Later rooms remain open.
[WinUAE far-right sprite changelog](https://github.com/tonioni/WinUAE/blob/6ae6fb6b84bb9517e0245a80fc9bdca1a8580dde/od-win32/winuaechangelog.txt#L6056-L6062)

| Capture | SHA-256 |
| --- | --- |
| CopperScreen opening room, field 7,950 | `4930E1B700D29861FC4BB70EBF40B973A0AACFFFFEC98BB82929DACE38B4CD1E` |
| CopperScreen after walking forward, field 8,250 | `65F3FF6C1B1FE997213DFE36A5016E5965367CC32F914750282F67CD80F85A23` |
| Stock cycle-exact WinUAE opening room | `7BC5B5741FB19BF92EC189E501FA1319BE8F451A67F8D7CF2F454FA67BF4B92D` |

Banshee still reached the first mission with both scoreboard panels. Zool 2
asked for a different code-wheel response and reached the Stage 1 wall
climb after entering that response. PAL and NTSC Sqrxz still reached the
title screen at normal drive speed. The NTSC field-1,425 bitmap matched
the retained replay byte for byte. The Release build passed with zero
warnings and engine diagnostics passed 1,511 tests with seven optional skips.

#### Lisa's far-right sprite output

The [boot-block probe](../../scripts/generate-aga-sprite-wrap-probe.ps1)
programs border sprites at lores positions 0–28, at 100, and at 440 and 448
in all three sprite resolutions. It uses PAL A1200 Kickstart 39.106. Its
`-Ntsc` variant switches BEAMCON0 to standard NTSC timing. Stock cycle-exact
WinUAE 6.1 beta 23 uses extreme overscan and superhires output to expose
the right border with hardware blanking enabled. Sprite positions 0 and
1 precede the counter load. Position 2 displays at the far right. A late
sprite can keep shifting across the Agnus line rollover.
[WinUAE far-right border history](https://github.com/tonioni/WinUAE/blob/6ae6fb6b84bb9517e0245a80fc9bdca1a8580dde/od-win32/winuaechangelog.txt#L6494-L6498)

CopperScreen previously used the OCS horizontal blank interval for Lisa
and discarded the remaining sprite samples at the rollover. The fixed
Lisa raster now applies the measured blank interval and extends the
already latched sprite data across the existing beam boundary. NTSC's
227- and 228-CCK lines show 64 and 56 right-overscan samples respectively
in the following raw row. Full Overscan assembles the two spans into
one visible row. Cropped presentation keeps the standard display window.

All 318,360 sampled RGB values match WinUAE in each of the PAL and NTSC
probes. Reference coordinates are x=88–1603 and even y=76–494. Add 276
to x and map y to `y / 2 + 5`. When x reaches the raw width of that line,
subtract the line width and advance y by one. The raw width is 1,816
samples in PAL and alternates between 1,816 and 1,824 in NTSC. The PAL
baseline matched 300,720 samples, with its differences confined to
the two horizontal blank edges.

The probe bitmaps reproduced byte for byte on the `2a9c1b8` base with
Copper68k 1.5.16. Banshee reached Get Ready at field 8,400 with both
scoreboard panels, then the opening combat at field 10,500. The final
bitmap reproduced byte for byte from the earlier candidate on `5b1aca1`.
Sqrxz reached its title on PAL and NTSC CD32 at normal disc speed. The
Release solution built cleanly, and engine diagnostics passed 1,587
tests with seven optional skips.

Alien Breed 3D reached the opening room and moved forward through field
8,250 on the `5b1aca1` candidate. Its opening and movement checkpoints
retain every RGB sample, Chip RAM byte and PCM sample from the earlier
replay. On the `2a9c1b8` base, the old input route ends at a system request
for volume `ab3d2`. With and without the sprite correction, that route
produces identical CPU and hardware fingerprints, Chip RAM and PCM.
The visible differences are confined to the corrected blanking edges.

The protection screen at field 6,900 asks for table E, row 13, column G.
The earlier input used column H's answer. Entering `270` from the
original codebook at the same keypress times brings the original disk
set into the opening room on `11b66e0`, using the normal Release runner.
It reproduces the earlier candidate's field-7,950 bitmap byte for byte.
At field 8,250 the player has walked forward, with 256 RGB differences
in two viewport rows relative to the earlier movement capture. The
replay completes with no unsupported feature reported. Later rooms
remain open.
[Original codebook](https://amigaland.de/wp-content/uploads/2024/03/Alien-Breed-3D-Code-book.pdf)

| Capture | SHA-256 |
| --- | --- |
| PAL probe ADF | `584194B95B3C8FB0C07EDC913C5C8254E7A23EBA096E5EF86CCEE8680F49324D` |
| NTSC probe ADF | `B6118443190CC0311333618661F64537E04454718115F621DD7A90B53FF748D1` |
| CopperScreen PAL probe, field 400 | `2A2A82E366F1449818A4D31028CA20260AAF98EA8BA9C166CAE7A66EB3D27A7C` |
| WinUAE PAL probe | `E192BCE35D2B4D0BF0677573558E259C92DADD86E54623FBBE513A9BE6C5CC5C` |
| CopperScreen NTSC probe, field 400 | `CFD93E2054B2B9391B5476EF7F082E13C04E267F074C88FEA6D7775FEC2AE2BD` |
| WinUAE NTSC probe | `AA702053A9ABC40A1AB0ABF20B61FD79C18EFC34F7DC7492636E078D76B860D5` |
| Banshee Get Ready, field 8,400 | `1B193EEEAB38FF6E2C8D47A82A7AA693B55C48A7326CA7977C2A0980A43276ED` |
| Banshee combat, field 10,500 | `3566C7CE4D1779EFD35C47E1015037F2452A03B5934C5E1FB0FBFB7ED93970F9` |
| Alien Breed 3D opening on `11b66e0`, field 7,950 | `0A6D8C00B221A810486CFF6164412E4B24074411A59DEFEE451361A7C4333C90` |
| Alien Breed 3D movement on `11b66e0`, field 8,250 | `7BA588140AF1A1F43557539426BC0BB0CCC6B5DEDA6B27E910D33C7D53940C42` |

### Charlie J. Cool

The PAL A1200 check uses the two NRC/Nevada AGA ADFs. Disk 1 SHA-256 is
`82B3539B3F1E662234B141C12F56B6E547671B82DC59B2DE7609F19E35E00504`.
Disk 2 SHA-256 is `58AC029ED8632547AB5E165040343FEB41DFD128A1D01C102B604D90A3418EA4`.
Both engines use Kickstart 3.0 revision 39.106, 2 MiB Chip RAM and disks in
DF0 and DF1. The CopperScreen replay pulses joystick port 2 fire at
1,450–1,465 and 1,720–1,735 to skip the credits and select Start. Both
CopperScreen and stock cycle-exact WinUAE 6.1 beta 23 reach level 1-1.

The historical Alice busy-signal issue is relevant to the observed game
configuration. During gameplay both engines report `BPLCON0=$7000`,
`FMODE=$0000` and `DMACON=$03EF`, which select seven lores planes with
blitter priority clear. A WinUAE DMA capture on raster line `$27` shows
CPU byte reads of the busy flag at `$DFF002` interleaved with A and C
source reads and D writes. The generic final-D and CPU-yield probes in
[Area blitter pipeline](#area-blitter-pipeline) cover the motherboard rule.
[WinUAE Alice busy-signal changelog](https://github.com/tonioni/WinUAE/blob/6ae6fb6b84bb9517e0245a80fc9bdca1a8580dde/od-win32/winuaechangelog.txt#L92-L98)

At field 3,400, all 152,960 playfield RGB samples and all 4,480 scoreboard
samples match the independent WinUAE opening capture. The comparison uses
reference x=58–697 and even rows 60–536 for the playfield and 44–56 for the
scoreboard. CopperScreen coordinates are `2*x + 400`, `floor(y/2) + 27`.
Holding Right at 3,450–3,535 on CopperScreen scrolls past the opening cliff
and onto the platform with the crates. WinUAE also scrolls to that platform.
CopperScreen produces audio and reports no unsupported feature at these
checkpoints. The Release replay reproduced both CopperScreen captures byte
for byte. Later levels and a paired game DMA timeline remain open.

| Capture | SHA-256 |
| --- | --- |
| CopperScreen opening, field 3,400 | `ACB5470F0E283E950F20E4914FEAC7E719F42A8FA0C5FA25A7EB516F068B1DC4` |
| CopperScreen scrolled playfield, field 3,560 | `87491C4346A3A1A14FF5672BF8595C18644D5D402A6CF92871EA1B1CE5101585` |
| Stock cycle-exact WinUAE opening | `E9EAC078CDD36E158B24DBB48E140A881210E876AFE48BA00ED9AD5CB8A99A76` |

### Sierra Soccer: World Challenge Edition

The original SPS 1539 archive has SHA-256
`63085ED808A1284D91BF5DE702B79C84185506B5E8140DE0C95D96A646025C70`.
Both engines use a stock PAL A500 with Kickstart 1.3, 512 KiB Chip RAM
and 512 KiB slow RAM. The Presentation disk reaches the animated title.
Booting the Game disk from DF0 reaches the credits, language selection and
the printed manual's flag check. At field 5,450, 127,968 of 128,000 RGB
samples match stock cycle-exact WinUAE 6.1 beta 23. All 32 differences
are inside the printed page number, which was 39 on CopperScreen and 32
on WinUAE. Both engines accept the flag sequence from the corresponding
page of the original manual. [Archived Sierra Soccer manual](https://web.archive.org/web/20250413170545/https://retro-commodore.eu/files/downloads/Game%20Manuals/Amiga/Sierra%20Soccer%20-%20World%20Challenge%20Edition%20(1994)(Sierra)(M3)%5b600dpi%5d%5bocr%5d.pdf)

The original Game disk reaches the USA versus Brazil friendly on both
engines. Start with Game in DF0 and Presentation in DF1. On CopperScreen,
pulse port 2 fire at field 4,800 and the left mouse button at 5,100 to select
English. For the page 39 prompt, choose Canada, Tanzania and England.
Choose Friendly and Play, then select the USA and Brazil and exit each
roster. The field-10,400 center-circle kickoff matches 142,666 of 142,720
RGB samples in the same region used for the demo below. The 54 differences
are in the referee at reference x=348–361, y=138–158, and around the ball
at x=382–385, y=266–270. Port 2 fire at 10,418–10,430 followed by Right
through 10,465 starts play and scrolls the pitch. WinUAE also responds to
kickoff and movement. CopperScreen reaches 01:56 at field 10,640, with
962 stereo sample frames and nonzero output on both channels at both
checkpoints. The ordinary Release runner reproduces both bitmaps byte for
byte and reports no unsupported feature.

The published Amiga Action #57 disk 1 demo opens an England versus Holland
match on the same PAL A500 profile. The ADF SHA-256 is
`9B8FA4FD8FF8D9AA0FAF2B4910454F64E55893B774D49C4D22D39AB9C06B274C`.
The replay uses joystick port 2 for England. It pulses fire at
5,200–5,215, Right at 5,520–5,527 to select Exit on the team-selection
screen, and fire at 5,540–5,555 to load the pitch. Fire at 6,220–6,230
kicks off. Right remains held from 6,230 to 6,265.
[Amiga Action demo disk record](https://gamesdb.launchbox-app.com/publishers/games/16032-europress-interactive)

The demo menu at field 5,000 matches all 128,000 RGB samples. The
field-6,150 kickoff capture matches 142,566 of 142,720 samples against
WinUAE. All differences are within the two match officials at reference
x=350–385, y=138–166. The comparison samples reference x=60–699 and even
rows 66–464 for the menu and 46–490 for kickoff, with CopperScreen
coordinates `x + 198`, `floor(y/2) + 27`. Both engines respond to kickoff
and movement. CopperScreen reaches 00:56 on the match clock at field
6,460. The Release replay reproduced the kickoff and active-match bitmaps
byte for byte and reported no unsupported feature.

The Release captures contain 962 stereo sample frames at kickoff and
961 during the active match, with nonzero output on both channels. The
initial WinUAE Presentation recording is invalid for a timing comparison.
Its 2,600 recorded PAL fields yielded 5,442,217 stereo sample frames in
a stream labelled 48 kHz, more than twice the samples expected for that
interval. Exact audio timing and play through the final whistle remain open.

| Capture | SHA-256 |
| --- | --- |
| CopperScreen original flag check, field 5,450 | `58ABB7B16EA1A702B55D7786BE45DD67E3AEC5829BCC0E5F7DE8C8A2160F415B` |
| CopperScreen original kickoff, field 10,400 | `EAC1894A824271E79C87126F303AEFEF9F2324A9645E4D24D4B3D6054A285ACC` |
| CopperScreen active original match, field 10,640 | `8BAA1A90252FDCCF61C93437B24E54854973D884B923B02017E5BA9F2CD0CF36` |
| Stock cycle-exact WinUAE original kickoff | `67FBABC2F168269F7BB6E7A4E51DF79F3D0EBDD25E09853ED7599AA006FB41A0` |
| CopperScreen demo kickoff, field 6,150 | `D8C7C69EE49C3966AA3D1C0FE2B3B27C8314E6E491404D207F7AC56A12324D52` |
| CopperScreen active demo match, field 6,460 | `84C1751EF6EEF78AE754B874E2433213DB2E3CC80C2FBA99C954C31DEC28DC25` |
| Stock cycle-exact WinUAE demo kickoff | `F8E8061BA117B983EB975500F3E6B336C491473F59D779CD824D5F73815806DB` |
