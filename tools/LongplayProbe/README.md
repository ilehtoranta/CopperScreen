# Autonomous feedback runs

`LongplayProbe` has an experimental GPT-6 Luna driver for two English Amiga floppy editions. It needs a private, playable Longplay opening. It can start at the first playable screen, plan a route, and verify the resulting joystick stream offline. Results depend on the opening, the responses and the game's timing.

This is a tool for testing autonomous play. The interactive Longplay UI retains its existing recording limits. Live driving requires a development build with the CopperPlay feedback APIs. Offline replay also works in a probe built against the pinned package.

## Build the probe

Use the .NET SDK, filesystem service and local feeds described in the [build guide](../../README.md#build-and-run). Use a disposable checkout for the staging build because a different package version will update local NuGet lock files. Keep the published pins for production builds.

In a PowerShell session with `$feed` set to an absolute path for a private package feed, run this in the CopperPlay checkout containing the [control changes](https://github.com/ilehtoranta/CopperPlay/commit/3c17a00bb1e38fd36c5a9c7d69c0b103ddab4adc).

```powershell
dotnet pack CopperPlay/CopperPlay.csproj -c Release -o $feed -p:PackageVersion=0.6.1-luna.4
```

From the CopperScreen checkout, use the same staged version.

```powershell
dotnet build tools/LongplayProbe -c Release `
  -p:RestoreAdditionalProjectSources="$feed" -p:CopperPlayBoundaryVersion=0.6.1-luna.4 `
  -p:CopperPlayColdSearch=true -p:CopperPlayProgress=true `
  -p:CopperPlayAdaptiveRecovery=true -p:CopperPlayColdProgress=true
$probe = "tools/LongplayProbe/bin/Release/net10.0/CopperScreen.Benchmarks.dll"
```

## Starting position

Use the lightweight A500 Kickstart 1.3 profile and your own ROM and disk. Start a manual floppy Longplay session. Save a fresh checkpoint without AI requests, learned data or disk swaps. The disk fingerprint is computed on the extracted ADF bytes.

| Disk | Starting position | SHA-256 |
| --- | --- | --- |
| Rainbow Islands | Round 1, player active, before climbing | `B0AD54F6F9412F5EF61C158AD9FE76F5FCA375B71680A819FD2A4C2787A88638` |
| Lotus Turbo Challenge 2 | Forest starting grid, one player, manual gears, Fire for throttle | `82DC1FAF56823653CD3B0B299E179932C1FAE117B03CAE220E121D96AE8B3A06` |

## Run and verify

Configure the CopperScreen API key under Settings. Choose an empty output folder. Use a decimal point for the maximum estimated USD spend in this invocation. The optional last number is an inclusive objective limit, up to 28 rounds or eight courses. Omit it to try the whole game.

```powershell
dotnet $probe --feedback $opening $rom $disk $out 0.10 1
dotnet $probe --feedback-replay $opening $rom $disk $out 1
```

With a number after the replay folder, verification requires at least that many completed objectives. Use 28 for Rainbow Islands or 8 for Lotus. Omit the number to check reproducibility at any point in a recording, including a failed attempt.

A new invocation can replay the last completed boundary and try further objectives. Supply a fresh output directory and a separate grant. The previous grant stays in its original ledger.

```powershell
dotnet $probe --feedback $opening $rom $disk $next 0.10 2 "$out/progress.json"
```

The driver writes a local ledger, policy replies, progress images and an `events.log` with the stage and running totals. Keep these files private. A policy request sends a gameplay preview, the game objective and selected observations to the API. The existing budget code reserves the estimated cost before sending and reconciles usage when reported. If a reply hits the output token limit and its usage has settled, the driver can make one shorter request with the same image and the smallest allowed menu. It omits the explanation and keeps all control limits. Incomplete replies never control the game. Inspection and replay require no further requests. Stopping a run does not reverse incurred charges.

* `progress.json` contains the last completed boundary. Use it after an interrupted request or a failed attempt.
* `route.json` contains the final input stream, which may be partial. Each byte describes one PAL field. The five bits are Up, Down, Left, Right and Fire in increasing order.
* Replay checks the media identity, opening state, input legality and the SHA-256 of the entire final machine state. A match establishes reproducibility. The replay counts objectives independently, in order, and prints their field numbers. It looks for a starting grid and a positive finish signal, or a live climber, a goal, each applicable guardian's defeat and the next round where applicable. A guardian must still occupy its slot when its health reaches zero. Review the result images for the actual game outcome.
* Live exit code 0 requires reaching the requested objective and matching replay. Code 3 means live play or a replay with an explicit target fell short. A malformed recording, divergent replay, unsupported disk or failed request stops the command.

## Control model

Luna selects plans from screen previews and bounded telemetry. At a fade-in the driver can render a brief neutral trial on a copy. If Rainbow Islands rewinds into the opening fade, Luna sees a preview of the playfield 36 fields after the start of the attempt. Only the copy advances to that point. The emulator adapter reads game-specific observations through the debugger's read-only memory access. It never writes game state to make progress.

* On Lotus the model sets the driving line, anticipation of turns, steering deadband and shift thresholds. The controller handles individual joystick samples and preserves shift timing across trials. Luna chooses when to release the accelerator in sharp turns to reduce drift. It also sets the lead time and optional throttle lift for avoidance. On Motorway the driver keeps to the left carriageway and measures the margin from that driving line. A sudden speed loss triggers trials of different approaches from the same recent position. The driver continues steering while coasting at zero seconds because the next gate can still add time. A missed gate can trigger a revised policy from an earlier checkpoint. On Marsh and Storm the driver records bends by distance and freezes those observations for the next attempt. It keeps the bends from the selected corrections. On Storm the driver looks 64 fields beyond an impact from the first attempt so it can account for the next rock. It can still correct a collision on the approach to the first gate when the clock shows zero and the car is rolling. A retry can reopen the second checkpoint. Luna sets the preview time, the entry offset and a speed floor for cornering. The steering estimate combines successive bends across the preview. If a jump carries the car off line, trials can revisit takeoff and compare speed after landing. The driver discards the profile before the next course.
* The driver tests all three lanes on the long Marsh straight, at the tight bends and on the approach to the finish. It only targets capsules that actually added seconds in those trials. Luna chooses how soon to start changing lanes and how closely to hold the line. When a capsule is already close, the driver preserves the first steering decision after the survey. If it passes the target without collecting the bonus, it can compare holding the accelerator against the original approach. It keeps the change only if it collects more capsules and scores higher across the turn. On Storm a refill of the turbo counter signals a boost, even if the car is already at full speed. On a retry the driver searches for these boosts beyond the first gate. If a trial runs out of time before the end of the Marsh straight, the driver surveys the unseen stretch again after picking up more time. The driver weighs both types of reward when comparing passing maneuvers. It checks every field so two consecutive pickups in one maneuver count separately from timing gates. After finishing Storm the driver releases Fire and waits 1,000 fields for the congratulations screen.
* On Rainbow Islands the model orders running, jumping, firing and boss attacks. Short trials compare safe height gains or damage to the guardian. When an arena starts scrolling into view the driver previews the guardian on a copy and begins reacting at spawn. The search can reverse near a jump's apex, stop on a narrow arc or delay movement at an edge. The driver can hold Up across repeated shots and spring off a rainbow without releasing between direction changes. A low jumping trial lets a planned apex shot fire before turning. During a fight the driver tries both tracking the guardian and holding the initial line. When the guardian has four hit points or fewer, the driver can cut a 32-field attack to 12 fields to turn sooner. It avoids repeating the same failed landing or fighting position at the same time. If two maneuvers start with the same inputs through a collision in the first 12 fields, the driver skips the duplicate from that state. If height stalls, it can rewind nine landings after four failed branches and ask Luna to change the approach. A hit can briefly look like a goal before the death animation starts. The driver saves the arrival state, then tests four neutral fields on the disposable trial. If the player was hit, it tries another move. Only the original arrival is eligible for the accepted route. A round can be retried twice with different opening timing, including when a transition fails to reach the next round.
* All exploration occurs on private copies. The accepted path must replay from the original opening with only normal joystick input, without loading intermediate saves. No game files, player snapshots, API keys or input tapes are distributed.

## Replay evidence

These measurements come from private development runs on the disk editions above. GPT-6 Luna proposed policies from gameplay images. The controller evaluated alternatives on private copies, sometimes resuming from a previous round or gate while developing the search. Comparisons could reuse the same Luna decision for an identical opening. A new live run can take a different path.

The verifier started at the playable opening, sent only the accepted joystick inputs and checked the complete final machine state. The field counts exclude boot and menu time, discarded branches and time spent waiting for the API. The fingerprints identify the tested runs. Replaying a local run requires its own recording and matching opening.

### Lotus Turbo Challenge 2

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

### Rainbow Islands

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
