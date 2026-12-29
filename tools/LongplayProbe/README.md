# Autonomous feedback runs

Use [Longplay → New longplay → Autonomous](../../docs/AI_LONGPLAY.md#autonomous-play)
for normal play. The desktop and this diagnostic probe use the same
GPT-6 Luna driver, observations and joystick verifier. The probe takes
a playable opening and produces a separate input recording and diagnostic
files. The desktop stores the same type of recording inside its own
checkpoint and can prepare an opening directly from media.

## Build the probe

Use the .NET SDK and stage the filesystem service as described in the
[build guide](../../README.md#build-and-run). NuGet restores the pinned
[CopperPlay 0.6.1](https://www.nuget.org/packages/CopperPlay/0.6.1) package.

```powershell
dotnet restore tools/LongplayProbe --locked-mode
dotnet build tools/LongplayProbe -c Release --no-restore
$probe = "tools/LongplayProbe/bin/Release/net10.0/CopperScreen.Benchmarks.dll"
```

## Starting position

Use the lightweight A500 Kickstart 1.3 profile and your own ROM and disk. Start a manual floppy Longplay session. Save a fresh checkpoint without AI requests, learned data or disk swaps. The disk fingerprint is computed on the extracted ADF bytes.

| Disk | Starting position | SHA-256 |
| --- | --- | --- |
| Rainbow Islands | Round 1, player active, before climbing | `B0AD54F6F9412F5EF61C158AD9FE76F5FCA375B71680A819FD2A4C2787A88638` |
| Lotus Turbo Challenge 2 | Forest starting grid, one player, manual gears, Fire for throttle | `82DC1FAF56823653CD3B0B299E179932C1FAE117B03CAE220E121D96AE8B3A06` |

## Desktop verification

The interactive workflow can run from a cold boot with no saved policy or
pre-existing checkpoint. The optional desktop tests select the actual floppy,
cancel setup, prepare the opening and confirm the consent and budget
controls before play. The game tests use a local HTTP responder to pause
during a request, check the debit, restore the opening, play one stage,
restore again and verify the exported guide. These tests do not read an
API key or send a request to OpenAI.

Set `COPPERSCREEN_FEEDBACK_ROM` to a local Kickstart 1.3 ROM. Set
`COPPERSCREEN_FEEDBACK_RAINBOW` and/or `COPPERSCREEN_FEEDBACK_LOTUS`
to the matching disk images. Each missing game is reported as skipped.

```powershell
dotnet test CopperScreen.Desktop.Tests -c Release --filter FullyQualifiedName~AutonomousMedia
```

## Run and verify

Configure the API key in **Settings → CopperPlay**. Set `$opening` to the path of your `.game-longplay` checkpoint, `$rom` and `$disk` to the corresponding media paths, and `$out` to a new folder for this run. The decimal amount sets the maximum estimated USD spend for this invocation. The final number sets the objective. Use 28 for Rainbow Islands or 8 for Lotus. Use 1 for a short test.

```powershell
$goal = 28  # Rainbow Islands. Use 8 for Lotus.
dotnet $probe --feedback $opening $rom $disk $out '0.10' $goal
```

Live play includes verification. To verify the same recording again offline, run the following command with the same paths and goal.

```powershell
dotnet $probe --feedback-replay $opening $rom $disk $out $goal
```

Omitting the goal in live play requests the whole game. In offline replay, a goal requires at least that many completed objectives. Omit it to check reproducibility at any point in a recording, including a failed attempt.

If you stopped after the first objective, you can continue to the second. Set `$next` to a fresh output folder. The driver replays and verifies the previous progress before making any requests. The new invocation has a separate grant.

```powershell
dotnet $probe --feedback $opening $rom $disk $next '0.10' 2 "$out/progress.json"
```

### Files, spending and exit codes

The driver writes a local ledger, policy replies, progress images and an `events.log` with the stage and running totals. Keep these files private. A policy request sends a gameplay preview, the game objective and selected observations to the API. The driver uses [CopperScreen’s pricing table](../../CopperScreen/LongplayPricing.cs) to reserve the estimated cost before sending and reconcile usage when reported.

If a reply hits the output token limit and its usage has settled, the driver can make one shorter request with the same image and the smallest allowed menu. It omits the explanation and keeps all control limits. Incomplete replies never control the game. Inspection and replay require no further requests. Stopping a run does not reverse incurred charges.

* `progress.json` contains the last completed boundary. Use it after an interrupted request or a failed attempt.
* `route.json` contains the final input stream, which may be partial. Each byte describes one PAL field. The five bits are Up, Down, Left, Right and Fire in increasing order.
* Replay checks the media identity, opening state, input legality and the SHA-256 of the entire final machine state. A match establishes reproducibility. The verifier counts objectives independently and prints their field numbers. For Lotus it requires a starting grid and a finish signal for each course. For Rainbow Islands it checks for a live player, a goal and an active player on the next round, except after round 28. Each guardian must reach zero health while still in its slot. Review the result images for the actual game outcome.
* Live exit code 0 requires reaching the requested objective and matching replay. Code 3 means live play or a replay with an explicit target fell short. A malformed recording, divergent replay, unsupported disk or failed request stops the command.

## Control model

Luna selects plans from screen previews and game-specific observations. The emulator adapter reads those observations through the debugger's read-only memory access. It never writes game state to make progress.

The driver tests alternatives on private copies. The accepted path must replay from the original opening with only normal joystick input, without loading intermediate saves. No game files, player snapshots, API keys or input tapes are distributed.

### Driving

Luna sets the driving line, anticipation of turns, steering deadband and shift thresholds. It also chooses when to release the accelerator in sharp turns and how early to steer around obstacles. The controller handles individual joystick samples and preserves shift timing across trials. On Motorway it stays on the left carriageway and measures the margin from that driving line.

A sudden speed loss triggers trials of different approaches from the same recent position. The controller keeps steering while coasting at zero seconds because the next gate can still add time. After a timeout, it can return to an earlier checkpoint and ask Luna for a revised policy.

On Marsh and Storm the driver records bends by distance, including corrections on the chosen route. On a retry it uses a fixed copy of those observations. Luna sets the preview time, the entry offset and a speed floor for cornering. The steering estimate combines successive bends across the preview. The driver discards the profile before the next course.

* On **Marsh** the driver tests all three lanes on the long straight, at tight bends and near the finish. It targets capsules that added seconds during those trials. If a trial runs out of time, the driver can survey the unseen stretch again after collecting more time. Luna chooses when to change lanes and how closely to hold the line. If the driver misses a capsule, it can retry with the accelerator down. It keeps the change only if it collects more capsules and scores higher across the turn. If a jump carries the car off line, trials can revisit takeoff and compare speed after landing.
* On **Storm** the driver looks 64 fields beyond an impact on every attempt to account for the next rock. It can still correct a collision on the approach to the first gate when the clock shows zero and the car is rolling. A refill of the turbo counter signals a boost even at full speed. On a retry the driver can return to the second checkpoint and look for boosts beyond the first gate. After finishing it releases Fire and waits 1,000 fields for the congratulations screen.

The driver weighs both types of reward when comparing passing maneuvers. It checks every field so two consecutive pickups in one maneuver count separately from timing gates.

### Climbing and fighting guardians

Luna orders running, jumping, firing and boss attacks. Short trials compare safe height gains or damage to the guardian. During the opening fade, Luna sees a preview taken 36 fields into the attempt. Only the copy advances to that point.

* The climber can reverse near a jump's apex, stop on a narrow arc or delay movement at an edge. Holding Up across repeated shots lets the player spring off a rainbow. Low jumping trials let a planned apex shot fire before turning.
* As the arena scrolls into view, the driver previews the guardian on a copy and begins reacting at spawn. It tries both tracking the guardian and holding the initial line. When the guardian has four hit points or fewer, the driver can cut a 32-field attack to 12 fields to turn sooner.
* The search avoids repeating the same failed landing or fighting position at the same time. If two maneuvers start with the same inputs through a collision in the first 12 fields, the driver skips the duplicate from that state. If height stalls, it can rewind nine landings after four failed branches and ask Luna to change the approach. A round can be retried twice with different opening timing, including when a transition fails to reach the next round.
* A hit can briefly look like a goal before the death animation starts. The driver saves the arrival state, then tests four neutral fields on the disposable trial. If the player was hit, it tries another move. Only the original arrival is eligible for the accepted route.

## Replay evidence

All runs below used the editions and opening states listed here. The field counts exclude boot and menu time. Reproducing a local run requires its own recording and matching opening.

### Autonomous desktop runs

A headless Avalonia test used the Longplay dialog on Windows with a fresh
PAL A500 Kickstart 1.3 profile per run. It selected the Rainbow Islands ADF
or the single-disk Lotus 2 ZIP, then **Create private run**, **Autonomous**
and **Prepare opening**. The opening took eight local menu actions for
Rainbow Islands and fifteen for Lotus 2. Each **Play full game** run used
live `gpt-6-luna` requests under a USD 0.10 limit, started without a saved
route and reached the game's congratulations screen.

| Game | Desktop revision | Verified stages | Luna requests | Estimated USD | Joystick fields |
| --- | --- | ---: | ---: | ---: | ---: |
| Rainbow Islands | Earlier development build | 28/28 | 64 | 0.0161074 | 68,561 |
| Lotus 2 | Earlier development build | 8/8 | 43 | 0.0091423 | 109,559 |
| Rainbow Islands | `069d9fb` | 28/28 | 71 | 0.0203742 | 69,539 |
| Lotus 2 | `069d9fb` | 8/8 | 47 | 0.0099885 | 109,968 |

The 109,968-field Lotus 2 run resumed after the test host exited during
Desert. The cause was undetermined. Longplay rechecked the first four
courses (54,076 fields) and kept the estimated cost of all 19 requests
against the original spending limit. The totals include the interrupted
attempt.

The [Release build](https://github.com/ilehtoranta/CopperScreen/commit/069d9fb76f8b21fc3528f3e75223e94405ae74ac)
restored all four completed runs without a key and matched their full
machine states. On both earlier checkpoints, **Watch verified replay**
also matched the endings. **Export checked replay** reproduced the original
setup, origin and joystick bytes. Neither operation added requests.

| Game and fields | Data | SHA-256 |
| --- | --- | --- |
| Rainbow Islands (68,561) | Input bytes | `FD110002F2DC60F10AA35396C5B71E1D39874375C5576C696D4EB19C72695916` |
| Rainbow Islands (68,561) | Replayed state | `282061047BBC43DEC1E021A0657F69855C347D810395ED4D4049961191D0C7CB` |
| Lotus 2 (109,559) | Input bytes | `370710665C1936FF0D61138B0C8E560FA98755B879F290D3AF220C3090B13F80` |
| Lotus 2 (109,559) | Replayed state | `EF452B80F570C03541E749CE8D9C3CBCAA58629B09CF19E9815FF6DF3AA3F985` |
| Rainbow Islands (69,539) | Input bytes | `85846053B7BE11A9FD329677D01CEA731C42624464FDC21D0F3EDC555E6053B4` |
| Rainbow Islands (69,539) | Replayed state | `64C74D1656E344F65C0081DEFC785EC8A32EB1D4CCD693E7C724D758BEC081AB` |
| Lotus 2 (109,968) | Input bytes | `86878E2267950FED546C1A8EB836D5192E6E9DC9AC27A9324FE8E63C535FA56D` |
| Lotus 2 (109,968) | Replayed state | `411A2C6C5757761564B5D8C2CA603FB42FBEEF5C224C320CF0F7366733D05308` |

Two more runs used existing playable openings. After a single round or
course, we stopped, reopened the private checkpoint and continued with
the original spending limit. Rainbow Islands finished with 67,169 fields
and Lotus 2 with 109,131. The Lotus run resumed from Forest after an
earlier build failed to decode a private snapshot.

### Desktop merge verification

Both games started from media with a USD 0.10 limit per game. After the test
processes stopped, the desktop build with [CopperPlay 0.6.1-practice.6](https://github.com/ilehtoranta/CopperPlay/commit/7339c6b09c67565c5d499c8d293673f3703b2808)
replayed the checkpoints from [0.6.1-luna.6](https://github.com/ilehtoranta/CopperPlay/commit/303743cc2eeb154d9baf482ba06d27b29349b659).
It checked 15 rounds of Rainbow Islands (29,570 joystick fields) and four
courses of Lotus 2 (53,778 fields) before requesting new plans.

Rainbow Islands paused after round 17 when both the initial reply and its
retry reached the output limit. Longplay discarded the replies, kept the
charges and checked all 36,071 saved fields on resume. Both games reached
their congratulations screens. The totals include interrupted attempts.

| Game | Stages verified | Luna requests | Estimated USD | Joystick fields |
| --- | ---: | ---: | ---: | ---: |
| Rainbow Islands | 28/28 | 71 | 0.0220733 | 65,779 |
| Lotus 2 | 8/8 | 44 | 0.0095485 | 109,747 |

Reopening each checkpoint without a key reproduced its final machine state.
**Export checked replay** repeated the verification and preserved the
initial machine state, setup actions and joystick bytes. Neither step added requests.

| Game | Data | SHA-256 |
| --- | --- | --- |
| Rainbow Islands | Input bytes | `8D08B3ED03DCC7D09E7EF4BB31CD53D59B62608E185ECFF2E80D25E006FCC752` |
| Rainbow Islands | Replayed state | `875B345162804C1811D2FFB1E500D5DA06924B23781466DC3ECB72DC558973F6` |
| Lotus 2 | Input bytes | `C84F5A484312279D79124C9D92FAA2535AA2221FFB2E8F9DCAA008DBCF7A4266` |
| Lotus 2 | Replayed state | `7C605D40FF7055B74DDEE2B7F3201A80B83011939CA0E5300D9C2E192B235CA7` |

### CopperPlay 0.6.1 from NuGet

The Release build used [CopperPlay 0.6.1](https://www.nuget.org/packages/CopperPlay/0.6.1)
from NuGet.org. The headless desktop test booted each game from media with
a fresh Kickstart 1.3 profile and selected **Play full game** once.
GPT-6 Luna played both games through to their congratulations screens
without interruption.

| Game | Stages verified | Luna requests | Estimated USD | Joystick fields |
| --- | ---: | ---: | ---: | ---: |
| Rainbow Islands | 28/28 | 73 | 0.0198043 | 69,882 |
| Lotus 2 | 8/8 | 44 | 0.0090750 | 108,999 |

In a new process without an API key, **Restore private run** reproduced
each final machine state. **Export checked replay** verified the runs again
and preserved the original state, setup actions and joystick bytes.
Neither operation made AI requests.

| Game | Data | SHA-256 |
| --- | --- | --- |
| Rainbow Islands | Input bytes | `255EE7DCC31E1EBC8BEBE3DB239DABB1D840A7CF5924E6F3DAED60ED24200664` |
| Rainbow Islands | Replayed state | `B5D823E26BDB87212A6210F384F71ACD07569433381C788B976094C88700F081` |
| Lotus 2 | Input bytes | `6DFB2DCEAE553789CB6839CF1005B7892A4BBED1F7C6A8953C59AB8FCBFF393D` |
| Lotus 2 | Replayed state | `AD15595A850ECEDB7A2D7035701E91F4E213E1E72E1A43739FA52EEA8179EDC1` |

### Selected full runs without resuming

Each row below came from one live `--feedback` invocation, starting at the playable opening with an empty recording. Luna chose the plans without a supplied route or saved policy. The controller tried alternatives locally and could retry failed sections automatically. The verifier then replayed every accepted field from the same opening, checked each objective in order and matched the full final state. Both games displayed their congratulations screens.

Simulated fields include previews and discarded attempts. Replayed fields include the neutral ending. Each USD estimate uses the Luna usage reported for that invocation. The table spans several revisions and excludes failed attempts.

| Game | Probe revision | Objectives | Luna requests | Estimated USD | Simulated fields | Replayed fields |
| --- | --- | ---: | ---: | ---: | ---: | ---: |
| Lotus 2 | [`60be278`](https://github.com/ilehtoranta/CopperScreen/commit/60be2784ea49c4832ab51b2800d44dd0f2e6c657) | 8 | 49 | 0.0101828 | 339,554 | 109,640 |
| Rainbow Islands | [`a02797c`](https://github.com/ilehtoranta/CopperScreen/commit/a02797cc94fd3d732dbb9be8478fe4bae40ffe51) | 28 | 54 | 0.0148828 | 259,165 | 67,493 |
| Lotus 2 | [`279b572`](https://github.com/ilehtoranta/CopperScreen/commit/279b572501555aad1db7e9ddc78c138571e7e363) | 8 | 49 | 0.0100138 | 333,516 | 109,005 |
| Rainbow Islands | [`b1b175a`](https://github.com/ilehtoranta/CopperScreen/commit/b1b175a85b475ba1ff5550b423a7554553019e6a) | 28 | 61 | 0.0154026 | 318,952 | 72,669 |
| Lotus 2 | [`c437ed3`](https://github.com/ilehtoranta/CopperScreen/commit/c437ed380dbf328a380b35cb95b7704808b3ae85) | 8 | 45 | 0.0096143 | 291,767 | 109,448 |

* **Rainbow Islands** ended with 790,500 points in the 67,493-field run and 725,820 points in the 72,669-field run. Both used local rewinds and cleared all seven guardians without restarting a round.
* **Lotus 2** retried Marsh once in each run. The first two runs also retried Storm. The 109,005-field run had three seconds left at the line. In the 109,448-field run the car crossed on its first Storm attempt with the clock at zero. The next capture, 150 fields later, showed `LEVEL COMPLETED`. The congratulations screen followed.

| Run | Check | SHA-256 |
| --- | --- | --- |
| Lotus 2 (109,640) | Input bytes | `DF572C292A9221576D10917C6D7B75616B16370FA0DB61319AE8EFE9A6DC0274` |
| Lotus 2 (109,640) | Replayed state | `E1AE8D52B2ABEEEE2CAC2F1F83D41C365FF7B8D65EDA69967F1A9AC6A2C8A330` |
| Rainbow Islands (67,493) | Input bytes | `C24D40852874DDDF38FD83DC77CCEFD315D739E2A3AA001ED89CB299EDFC9CC0` |
| Rainbow Islands (67,493) | Replayed state | `F86600AFD3D47BE4396C9B270B6694FA8C95BC0F37E4E4C151E24ED48F394199` |
| Lotus 2 (109,005) | Input bytes | `F7154C154DB2F5EC3D933641BA44386E20B7D27BD0BD217047CF8417AC747D93` |
| Lotus 2 (109,005) | Replayed state | `2C5E0D564732A0D51509830881113057F9F7B2F7CC1F22C127A12BBB0D02B24A` |
| Rainbow Islands (72,669) | Input bytes | `50379567F1D1CAEE8A915FB0674491A7E3DE5D065F867D76AC69162907390848` |
| Rainbow Islands (72,669) | Replayed state | `337F2CA14CF4260FE465DBAADB8643BCD3A513740DC2E0174042C357695D87F7` |
| Lotus 2 (109,448) | Input bytes | `184CB60C74537A3BF15754F255D95F4DE01C99DA3A7E85F903FAF6952D05FB4F` |
| Lotus 2 (109,448) | Replayed state | `1FF32B533CF70E13E4BA77B43F9CE38AB748A7612B5AC9E84EDBD57DF650C267` |

### Recovering two failed runs

Both checks kept the inputs through the last completed stage. The verifier then replayed the new route from the original opening and matched all objectives and the full final state.

* **Lotus 2** started Storm after 98,226 fields. The earlier driver timed out on three attempts. With a fresh Luna plan and the longer lookahead for rock clusters, the car finished on the first attempt at field 109,137. The game counted the finish while the car was still rolling at zero seconds.
* **Rainbow Islands** started round 26 after 57,334 fields. A controlled comparison reused the original Luna plan and reproduced the same 58,887 inputs and machine state on a trial. One field after an apparent goal, the player registered a hit. The new check rejected that move. The accepted path changed after field 58,862 and reached round 27 at field 59,975 without another request. Luna planned the remaining rounds. The seventh guardian fell at field 64,824.

| Game | Input fields | Replayed state SHA-256 |
| --- | ---: | --- |
| Lotus 2 | 110,137 | `691201F451BDAF2A087EE6AAE78257FA88D608C9CC0A111C24A295E852E4B094` |
| Rainbow Islands | 66,624 | `5E6F28EBE006233A5FA8C98C7B5DE4CB071830E3AF08610A254E953DC07F7FA9` |

### Development runs with stage details

The following two runs also reached the congratulations screens. During development the controller sometimes resumed from a previous round or gate. Comparisons could reuse a Luna decision for an identical opening. The verifier replayed the accepted joystick inputs from the playable opening in one pass and checked the complete final machine state.

#### Lotus Turbo Challenge 2

All eight courses finished in order. The car crossed the Storm finish with one second remaining. The recording ends on the congratulations screen after 1,000 neutral fields.

| Course | Finish field |
| --- | ---: |
| Forest | 12,765 |
| Night | 25,938 |
| Fog | 40,579 |
| Snow | 53,756 |
| Desert | 68,879 |
| Motorway | 82,656 |
| Marsh | 97,676 |
| Storm | 109,947 |

| Check | SHA-256 |
| --- | --- |
| Opening state | `8A90F62110CDA93B1E4D0B64715140D6332C6BD9500E7B09DA1E0C1BA05B5CEB` |
| 110,947 input bytes | `20CBAF153F438E0126B95DF6BEDA8FB83B74A579E9DD7F4F06B91DCB04856AB3` |
| Replayed state | `E168524D9C9C96A418E29A014CA39495A739337B6EDE7B507E41952AA75C9C00` |

#### Rainbow Islands

The player cleared seven islands and defeated all seven guardians. The recording ends on the congratulations screen after 1,800 neutral fields.

For rounds 1 through 27, the verifier records the first field with an active player on the next round. For round 28, it records the final guardian reaching zero health while still in its slot. Each row gives the four round completions on one island.

| Island | Rounds | First | Second | Third | Fourth |
| ---: | --- | ---: | ---: | ---: | ---: |
| 1 | 1–4 | 1,169 | 2,552 | 4,112 | 7,566 |
| 2 | 5–8 | 9,144 | 10,992 | 13,729 | 17,883 |
| 3 | 9–12 | 20,378 | 23,419 | 26,723 | 32,064 |
| 4 | 13–16 | 34,883 | 37,840 | 41,426 | 46,922 |
| 5 | 17–20 | 49,743 | 52,049 | 53,222 | 57,553 |
| 6 | 21–24 | 59,174 | 61,306 | 63,188 | 67,130 |
| 7 | 25–28 | 69,620 | 71,946 | 74,311 | 76,513 |

| Check | SHA-256 |
| --- | --- |
| Opening state | `C6EA28C2857EE819F0B46783EC104BC503D7142288C5108253FD74C098400F78` |
| 78,313 input bytes | `1CAC59822EA8402D2C5419BDF2888EA543579F653007168EA22DD78767A75585` |
| Replayed state | `90DC6C8B16EBE3EE5B4D78E872C96BAD3586EC3D2CDDBF9E578B085564752BD3` |
