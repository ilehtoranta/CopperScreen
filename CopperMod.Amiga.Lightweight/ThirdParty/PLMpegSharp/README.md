# PLMpegSharp decoder

The CD32 Full Motion Video expansion uses the MPEG-1 video and MPEG-1 Layer II
audio elementary stream decoders from
[PLMpegSharp](https://github.com/Justin113D/PLMpegSharp/tree/036a8acbd1ee684d11a1bafce15fbb26e1acbd94).
See [LICENSE](LICENSE) for the MIT notice. The high-level player, file demuxer,
packet type and unused delegates are omitted. The remaining types are internal.
The cartridge supplies bounded stream input, timing and presentation.

Local changes include streaming buffer bounds, incomplete frame checks, draining
the final prediction reference, association of presentation timestamps before
frame reordering, and checkpoint transfer of decoder history. Bidirectional
macroblocks average both predictions with separate half-pel rounding. Motion
vectors are bounded in both dimensions and the decoder writes blocks directly
into the existing planes without per-block callbacks. Audio changes cover
Layer I, Layer II amplitude and joint stereo reconstruction, frame boundaries,
and exposing the protected and ancillary bit ranges for the L64111. No host
audio, wall clock, display service or disc reader runs in these tables or decoders.
The surrounding timing, register interface and board integration live in
`LightweightCd32Fmv.*`.
