using System.Buffers.Binary;
using CopperMod.Amiga.Lightweight;
using PLMpegSharp.Container;
using PLMpegSharp.LUT;

namespace CopperMod.Amiga.Lightweight
{
    // The addresses in the CL450 manual (§14, appendix A) count DRAM words.
    // These are the same bytes accessed by the host at the RAM aperture.
    internal sealed partial class LightweightCd32Fmv
    {
        internal ushort Dram(int word) => BinaryPrimitives.ReadUInt16BigEndian(_ram.AsSpan(word * 2));
        internal void Dram(int word, ushort value) => BinaryPrimitives.WriteUInt16BigEndian(_ram.AsSpan(word * 2), value);

        private void DefaultSequence()
        {
            if ((Dram(0x11) & 4) != 0) return; // SeqNoDef
            Dram(0x11, (ushort)((Dram(0x11) & 6) | 1));
            Dram(0x12, 352);
            Dram(0x13, 240);
            Dram(0x14, 4);
            Dram(0x15, 0);
        }

        private bool HeadersLocked => Dram(0x10) == 0x4242 || Dram(0x16) == 0x4242;
    }
}

namespace PLMpegSharp
{
    // Handle headers in bitstream order. Attach first-display events to the
    // picture itself so that intervening B pictures cannot take them.
    internal partial class VideoDecoder
    {
        internal LightweightCd32Fmv? Cartridge { get; init; }
        private int _filter;
        internal int ResumeFilter { init => _filter = value; }
        private bool _firstInGroup, _firstInSequence;
        internal bool PictureDecoded { get; private set; }
        internal bool SequenceDecoded { get; private set; }

        internal void ClearReferenceTimestamp()
        {
            if (_hasReferenceFrame) _frameBackward!.PresentationTimestamp = -1;
        }

        private bool FindPicture()
        {
            while (true)
            {
                nuint start = _buffer.BitIndex;
                try
                {
                    switch (_startCode)
                    {
                        case PacketStartCode.SequenceError:
                            throw new InvalidDataException("MPEG sequence error code.");

                        case PacketStartCode.Sequence:
                            if (!DecodeSequenceHeader()) return false;
                            break;

                        case PacketStartCode.GroupOfPictures:
                            if (!_buffer.Has(27)) return false;
                            ushort high = (ushort)_buffer.Read(12);
                            if (_buffer.Read(1) != 1) throw new InvalidDataException("Missing MPEG time code marker.");
                            ushort low = (ushort)_buffer.Read(12);
                            _buffer.Skip(2); // closed_gop and broken_link
                            if (Cartridge is { } board)
                            {
                                board.Dram(0x17, high);
                                board.Dram(0x18, low);
                                if ((board.Dram(0x11) & 1) != 0)
                                {
                                    LoadSequenceFromHost(board);
                                    board.Dram(0x11, (ushort)(board.Dram(0x11) & 6));
                                }
                            }
                            if (_filter == 1) _filter = 0;
                            _firstInGroup = true;
                            break;

                        case PacketStartCode.Picture:
                            if (_filter is 0 or 3)
                            {
                                if (!_hasSequenceHeader && Cartridge != null) LoadSequenceFromHost(Cartridge);
                                if (_hasSequenceHeader) return true;
                            }
                            TakeTimestamp?.Invoke(_buffer.BytesRemoved + (long)_buffer.Tell - 4);
                            break;
                    }
                }
                catch (InvalidDataException)
                {
                    // CL450 §15.2.2. A damaged header does not invalidate
                    // previously decoded references. Without a usable
                    // sequence, wait for the next sequence header.
                    if (!_hasSequenceHeader && _startCode == PacketStartCode.Sequence) _filter = 2;
                    _buffer.RestartAfterCode(start);
                    _startCode = PacketStartCode.Invalid;
                    throw;
                }
                _startCode = _buffer.NextStartCode();
                if (_startCode == PacketStartCode.Invalid) return false;
            }
        }

        private void SequenceHeader(int width, int height, int rate, int flags)
        {
            if (Cartridge is { } board)
            {
                ushort control = board.Dram(0x11);
                if ((control & 2) != 0) // SeqWP
                {
                    LoadSequenceFromHost(board);
                    MarkSequence();
                    return;
                }
                // Validate before overwriting the guest's last usable
                // sequence. CL450 §15.3.1 supports rate codes 1–5 only.
                if (rate is < 1 or > 5) throw new InvalidDataException("Unsupported CL450 picture rate.");
                SetSequence(width, height, rate);
                board.Dram(0x11, (ushort)((control & 6) | 1));
                board.Dram(0x12, (ushort)width);
                board.Dram(0x13, (ushort)height);
                board.Dram(0x14, (ushort)rate);
                board.Dram(0x15, (ushort)flags);
                for (int i = 0; i < 64 && flags != 0; i++)
                {
                    if ((flags & 1) != 0) board.Dram(0x20 + i, _intraQuantMatrix[i]);
                    if ((flags & 2) != 0) board.Dram(0x60 + i, _nonIntraQuantMatrix[i]);
                }
            }
            else SetSequence(width, height, rate);
            MarkSequence();
        }

        private void MarkSequence()
        {
            _firstInSequence = SequenceDecoded = true;
            if (_filter == 2) _filter = 0;
        }

        private void LoadSequenceFromHost(LightweightCd32Fmv board)
        {
            int rate = board.Dram(0x14);
            if (rate is < 1 or > 5) throw new InvalidDataException("Unsupported CL450 picture rate.");
            SetSequence(board.Dram(0x12), board.Dram(0x13), rate);
            int flags = board.Dram(0x15);
            for (int i = 0; i < 64; i++)
            {
                _intraQuantMatrix[i] = (flags & 1) == 0 ? VideoLUTs.IntraQuantMatrix[i] : (byte)board.Dram(0x20 + i);
                _nonIntraQuantMatrix[i] = (flags & 2) == 0 ? VideoLUTs.NonIntraQuantMatrix[i] : (byte)board.Dram(0x60 + i);
            }
        }

        private void PictureHeader(Frame frame)
        {
            PictureDecoded = true;
            Cartridge?.Dram(0x19, (ushort)frame.TemporalReference);
            bool intra = frame.Coding == VideoPictureType.Intra;
            frame.BeginsSequence = intra && _firstInSequence;
            frame.BeginsGroup = intra && _firstInGroup;
            if (intra) _firstInSequence = _firstInGroup = false;
        }
    }
}
