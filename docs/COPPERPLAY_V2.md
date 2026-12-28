# .copperplay version 2

This is an open, implementation-independent Amiga input replay format.
Anyone may implement readers and writers. The specification and example are
available under the repository's MIT license. No CopperScreen library, account,
machine snapshot or network connection is required. The file does not grant
rights to any game or ROM.

## Encoding and hardware

Use one UTF-8 JSON object, at most 800,000 bytes, maximum nesting depth 8.
Names are case sensitive. Reject duplicate or unknown members, missing required
members, nulls, invalid ranges and unsupported versions before booting.
Numbers are integers. Object order has no meaning. The two optional members
are `Requests` and each check's `MaxWait`, both defaulting to zero.

| Member | Meaning |
| --- | --- |
| Version | 2 |
| Machine | Hardware descriptor below |
| RomSha256 | 64 uppercase hexadecimal characters for the raw Kickstart ROM |
| DiskSha256 | Same encoding for the uncompressed ADF bytes |
| Opening | Array of physical setup actions |
| Inputs | Standard padded Base64, one decoded byte per PAL field |
| Chapters | Increasing logical field offsets, first 0, last less than decoded length |
| Checks | Increasing field checks, including field 0 and the decoded length |
| Requests | Optional nonnegative 32-bit signed count for display only |

The initial hardware profile is a cold power-on PAL Amiga 500 with a stock
68000, OCS, Kickstart 1.3, no fast RAM, no RTC and one normal-speed,
write-protected DD drive. Use the exact machine descriptor shown below.
RAM sizes are KiB. Chip RAM begins at zero. Slow RAM starts at 0xC00000.
Mount the hash-matched floppy in DF0 before reset. Reject unsupported
hardware or media. Never interpret any file value as a local path or code.

## Input and time

Apply inputs at the start of a video field. Advance to the next vertical
blank using the guest clock. A field is one refresh interval, including in
interlaced modes. Never round to wall-clock milliseconds or skip a field.

1. For each of 1–256 opening actions hold `Input` for exactly `Fields` fields,
   then release everything for **one additional field**, even for `neutral`.
   Total opening length including releases is at most 30,000 fields.
   Supported holds are `neutral` (1–650), `key.Space` and `key.F1` (1–120,
   Amiga raw make codes 0x40 and 0x50), and `joy1.fire` (1–240, second
   physical joystick port). All other controls remain released.
2. Immediately after the last release the logical field is zero. Evaluate
   its check before applying the first joystick byte.
3. For each of 1–500,000 decoded bytes set the complete joystick state on
   port 1 for exactly one field. Bits 0 to 4 mean up, down, left, right and
   fire. Reject opposite directions and nonzero reserved bits. Zero releases
   everything. There is no implicit release between consecutive bytes.
4. After byte index i, evaluate the check at logical field i + 1, if present.
   A chapter refers to that boundary **after** any inserted waits. Seeking
   must reproduce the same state as sequential playback.

## Verification and optional synchronization

Each of 2–256 checks contains a `Field` and 1–16 distinct `Words`. Each
word has an even 24-bit bus `Address` in 0x000000–0x07FFFE or
0xC00000–0xC7FFFE and an unsigned 16-bit `Value`. Use side-effect-free,
big-endian RAM reads. All values must match at the **same** boundary.

Test immediately. On mismatch, if the check has remaining `MaxWait` budget,
release all controls, run one extra field, decrement the budget and retest.
Do not advance the logical field or consume an input. Fail on exhaustion,
reporting the logical field and failing address. Never patch RAM, skip
recorded inputs or silently ignore a failed check. The limit is 600 extra
fields per check, 12,000 total declared, and 500,000 actual fields including
waits after setup. The final check must have zero wait budget. Without
`MaxWait`, a check is a strict assertion. Synchronization can absorb a late
transition. It cannot rewind an early one.

## Synthetic conformance example

The hashes and word values below are placeholders for a decoder test.
Simulate a word at address 0 initially equal to zero and increment it once
per gameplay field, including waits. The expected physical input bytes are
`00 10 08 00 00 00` and the logical boundaries are 0, 1, 2, 3. No game is
needed. The opening lasts two fields.

```json
{
  "Version": 2,
  "Machine": {
    "Model": "A500", "Cpu": "68000", "Video": "PAL", "Chipset": "OCS",
    "ChipKiB": 512, "SlowKiB": 512, "SlowBase": 12582912,
    "Rtc": false, "Drives": 1, "WriteProtected": true
  },
  "RomSha256": "AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA",
  "DiskSha256": "BBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBB",
  "Opening": [{"Input": "neutral", "Fields": 1}],
  "Inputs": "EAgA",
  "Chapters": [0],
  "Checks": [
    {"Field": 0, "Words": [{"Address": 0, "Value": 1}], "MaxWait": 1},
    {"Field": 2, "Words": [{"Address": 0, "Value": 5}], "MaxWait": 2},
    {"Field": 3, "Words": [{"Address": 0, "Value": 6}]}
  ]
}
```

## CopperScreen support

CopperScreen currently accepts its supported Rainbow Islands (28 chapters)
and Lotus 2 (eight chapters) ADF editions. Other implementations may support
other games. CopperScreen independently checks playable chapter positions,
game completion and the ending hold. It writes synchronization checks with
a 150-field allowance at each chapter and a strict final check. A match
verifies the sampled words, not the entire guest state or the author's identity.
These checks do not guarantee that another emulator will stay in sync.

V1 remains available for earlier CopperScreen versions. Its `Profile`, setup
actions, `Tape` and native start/end hashes retain their original semantics.
A v1 recording needs a replay with matching media to generate RAM checks.
Changing its version number alone is insufficient.
