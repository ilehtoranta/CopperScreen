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

This development branch consumes a local CopperPlay 0.1.1-dev.2 package
built from the matching standalone feature branch. Its package version and
lock-file hashes must be reconciled with the actual published CopperPlay
package before merging the CopperScreen branch; do not infer publication
from the local package artifact.
