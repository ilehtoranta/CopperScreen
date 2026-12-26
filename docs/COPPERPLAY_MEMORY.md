# CopperPlay learning memory boundaries

Navigation uses two different memory stores under the recording library's
CopperPlay.skills directory:

- games/<skill-scope>/navigation-v2.json and content-addressed memory files:
  verified physical control responses, sensory dynamics and recovery experience.
  Explicit new floppy launches derive the scope from the selected disk bytes
  and machine profile. Reopening the exact edition/profile reuses that scope.
  An unknown or multi-title current session, HDF or CD start is isolated by its
  exact private origin snapshot instead of guessing its game identity. A
  compilation floppy can be started from a game-specific current snapshot for
  stricter separation. Changes of edition/profile can create separate memories.
- general-procedures-v1.json: shared abstract outcomes of complete, independent
  omission-controlled practice batches, from known explicit floppy editions.
  Only a title/content hash, a verification hash, procedure category and
  confirmed/not-confirmed result are stored. No physical input names, raw
  pictures, routes, timings or game-specific rules are written here. Different
  machine configurations of the same exact edition share a procedure identity.
  General evidence from unknown current-session identities is not promoted.

The general memory influences only a tie in local exploration ranking,
and requires evidence from at least two other title identities. It cannot
replace measurements of the current game. It does not certify game progress.
The active Navigation contains a frozen copy of general evidence for a
deterministic recording; new verified evidence is available on future starts.

Old unscoped navigation-v1.json data is preserved, not imported into the new
scoped memory. An older in-progress recording can continue using its private
skill snapshot, but will not promote that ambiguous memory to a new game or
general store. Direct semantic/performance memory already uses the exact
origin snapshot; this change does not broaden that sharing.

Offline integration smoke (two different legally available floppy images and
a compatible local ROM):

    dotnet run --project tools/LongplayProbe/LongplayProbe.csproj -c Release -- --offline-game-memory <ROM> <disk A> <disk B> <new directory>

The marker is synthetic and establishes storage isolation, not game skills
or gameplay success. It verifies same-game reopen, other-game cold start,
separate shared procedural evidence and checkpoint key persistence. It makes
no remote requests.

The app, desktop tests and offline probe enable scoped memory when the
CopperPlay package declares CopperPlaySupportsScopedMemory. The original
0.5.0 package retains its previous unscoped behavior.

## Automatic sequence discovery and review

The CopperPlaySupportsSequenceReview package capability enables the Direct
practice adapter and the following LongplayProbe command. The pinned package enables it by default.
New Direct sessions start with recall checked. Practice and AI consent remain
opt-in. During continuous practice, recovery can initiate one comparison per
run using a recently observed pair of distinct controls held for equal durations.
The normal visual assessment and spending limits apply. The separate probe
below supports independent reviews of longer sequences.

    --sequence-auto opening recording ROM disk fresh-directory objective safety profile review-USD

Use a zero review budget for local validation. This mode creates no HTTP
client and reads no API key. Identical observations veto a sequence locally.
For differing pictures the offline observer abstains from assigning progress
or safety. Only an explicitly positive budget enables external visual review.
That mode sends the supplied criteria and anonymous guest pictures to the
configured service. Keep the budget at zero for private recordings.

Use an empty opening checkpoint and a Direct journal from the same origin.
The probe replays the journal and reviews up to four candidates or repeated
starts. It mines adjacent holds from recent history, tests alternatives for
the same number of fields and repeats each trial on fresh machine copies.
The guest recording continues with its original inputs. Review never
authorizes input or certifies completion. The desktop play loop does not
automatically start paid reviews.

The practice adapter saves bounded evidence under CopperPlay.skills/games
within the selected library. The probe uses its own fresh report directory.
The objective and safety criterion must match for recall. Promotion requires
safe improvement over the controls at four distinct starts. Agreement
between two differently ordered reviews checks consistency only.

## Persistent Direct lessons

Leave recall enabled and use the same recording library on subsequent runs.
On machines that support private trials, Direct automatically reads
`CopperPlay.skills/games/<skill-scope>/lessons-v1.bin`. It saves a lesson
after a second reading confirms a milestone or the independent goal reviewer
confirms completion. Private replay must match the applied controls, field
counts, picture digests and endpoint state. A reported failure or practice
retry qualifies only when a new death or defeat message is still visible
six fields later on the replay copy. An ambiguous screen, request for help
or interrupted hold alone does not teach a failure.

The planner receives up to four matching input suggestions with success or
failure labels as part of its existing decision request. Matching uses the
game scope, objective, exact opening or checkpoint and every observed hold
and picture since that boundary. A failure applies only to its final hold.
Conflicting suggestions are omitted. Existing verified route replay and
goal checks still govern automatic play. No additional model call is made.

The file contains local control history, fingerprints and short evidence labels.
Keep it private. The host merges changes under an exclusive lock and replaces
the file atomically. If the archive is unreadable, Direct leaves it in place
and continues without that recall. To start over, close the session and move
only that game's lesson file aside. Progress graphs and performances remain
separate. Leaving recall off for a fresh recording disables lesson reads and writes.

## Objective progress and Direct strategy

With a CopperPlay package advertising CopperPlaySupportsProgressGraph,
enable recall in Direct mode. Practice can record intermediate milestones.
A second reading of the candidate image must agree on its label. Counters
require matching readings and completion still requires the separate reviewer.
The local progress-v1.bin file contains input traces and evidence. Keep it
and one-time route selections private alongside the other game memory.

Append `[route: fast score>=1000 lives>=2]` to the objective to prefer shorter
verified paths within those constraints. Alternatives are normal, score,
lives and bonuses. The suffix does not change the stored objective.
The Progress tree allows selecting a specific verified path for one run.
Direct preflights it on a copy, checks every replayed input, then pauses
at the selected endpoint. Automatic recall can continue from a milestone.
Strategy advice reflects the goal, visual change and recent executed inputs.
It does not limit the input menu or count as evidence of success.

The offline probe accepts `--offline-progress ROM disk recording fields`
with additional recording and field-count pairs from the same origin.
Use exact input boundaries. It checks replay and strategy consistency with
synthetic milestone reports, without judging actual game success.
