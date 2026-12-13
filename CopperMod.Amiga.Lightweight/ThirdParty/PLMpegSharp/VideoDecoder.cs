using PLMpegSharp.Container;
using PLMpegSharp.LUT;
using System;
using System.IO;

namespace PLMpegSharp
{
    /// <summary>
    /// MPEG1 video decoder. <br/>
    /// Inspired by Java MPEG-1 Video Decoder and Player by Zoltan Korandi <br/>
    /// https://sourceforge.net/projects/javampeg1video/
    /// </summary>
    internal partial class VideoDecoder
    {
        #region Private fields

        private struct Motion
        {
            public bool fullPX;
            public bool isSet;
            public int rSize;
            public int h;
            public int v;
        }

        private readonly DataBuffer _buffer;
        // The host's packet PTS must follow a reference frame through reordering.
        internal Func<long, long>? TakeTimestamp { get; init; }

        private readonly int[] _dcPredictor;
        private readonly int[] _blockData;
        private readonly byte[] _intraQuantMatrix;
        private readonly byte[] _nonIntraQuantMatrix;

        private double _framerate;
        private double _time;
        private int _framesDecoded;
        internal bool BetweenPictures => _startCode == PacketStartCode.Invalid && !_hasReferenceFrame;
        internal bool Drained => _buffer.HasEnded && !_hasReferenceFrame;
        private int _width;
        private int _height;

        private int _mbWidth;
        private int _mbHeight;
        private int _mbSize;

        private int _lumaWidth;
        private int _lumaHeight;

        private int _chromaWidth;
        private int _chromaHeight;

        private PacketStartCode _startCode;
        private VideoPictureType _pictureType;

        private Motion _motionForward;
        private Motion _motionBackward;

        private bool _hasSequenceHeader;

        private int _quantizerScale;
        private bool _sliceBegin;
        private int _macroblockAddress;

        private int _mbRow;
        private int _mbCol;

        private MacroBlockType _macroblockType;
        private bool _macroblockIntra;

        private Frame? _frameCurrent;
        private Frame? _frameForward;
        private Frame? _frameBackward;

        private bool _hasReferenceFrame;
        private bool _assumeNoBFrames;

        #endregion

        #region Public Properties

        /// <summary>
        /// Whether a sequence header was found and we can accurately report on dimensions and framerate.
        /// </summary>
        public bool HasHeader
            => _hasSequenceHeader;

        /// <summary>
        /// Framerate in frames per second. (FPS)
        /// </summary>
        public double Framerate
            => HasHeader ? _framerate : 0;

        /// <summary>
        /// Display width
        /// </summary>
        public int Width
            => HasHeader ? _width : 0;

        /// <summary>
        /// Display height
        /// </summary>
        public int Height
            => HasHeader ? _height : 0;

        /// <summary>
        /// Whether in "no delay" mode. When enabled, the decoder assumes that the video does
        /// *not* contain any B-Frames. This is useful for reducing lag when streaming. <br/>
        /// The default is false,
        /// </summary>
        public bool NoDelay
        {
            get => _assumeNoBFrames;
            set => _assumeNoBFrames = value;
        }

        /// <summary>
        /// Current internal time in seconds. <br/>
        /// Setting this is only useful when you manipulate the underlying
        /// video buffer and want to enforce a correct timestamps.
        /// </summary>
        public double Time
        {
            get => _time;
            set
            {
                _framesDecoded = (int)(_framerate * value);
                _time = value;
            }
        }

        /// <summary>
        /// Whether the file has ended. This will be cleared on <see cref="Rewind"/>.
        /// </summary>
        public bool HasEnded
            => _buffer.HasEnded;

        #endregion

        #region Constructor

        /// <summary>
        /// Create a video decoder with a <see cref="DataBuffer"/> as source.
        /// </summary>
        /// <param name="buffer"></param>
        public VideoDecoder(DataBuffer buffer)
        {
            _buffer = buffer;
            _dcPredictor = new int[3];
            _blockData = new int[64];
            _intraQuantMatrix = new byte[64];
            _nonIntraQuantMatrix = new byte[64];

            _startCode = PacketStartCode.Invalid;
        }

        #endregion

        #region Private Methods

        private bool DecodeSequenceHeader()
        {
            // Optional quantizer matrices may be absent, even in a complete
            // stream shorter than the maximum header. Test the actual flag
            // positions before consuming any part of an incremental header.
            nuint size = 64;
            if (!_buffer.Has(size)) return false;
            if (_buffer.PeekBit(62)) size += 512;
            if (!_buffer.Has(size)) return false;
            if (_buffer.PeekBit(size - 1)) size += 512;
            if (!_buffer.Has(size)) return false;

            int width = (int)_buffer.Read(12);
            int height = (int)_buffer.Read(12);
            _buffer.Skip(4); // aspect ratio
            int rate = (int)_buffer.Read(4);
            _buffer.Skip(18); // bit rate
            if (_buffer.Read(1) != 1) throw new InvalidDataException("Missing MPEG sequence marker.");
            _buffer.Skip(11); // buffer size, constrained bit
            int flags = 0;

            // Load custom intra quant matrix?
            if (_buffer.Read(1) != 0)
            {
                flags |= 1;
                for (int i = 0; i < 64; i++)
                {
                    _intraQuantMatrix[VideoLUTs.ZigZag[i]] = (byte)_buffer.Read(8);
                }
            }
            else
            {
                Array.Copy(VideoLUTs.IntraQuantMatrix, _intraQuantMatrix, 64);
            }

            // Load custom non intra quant matrix?
            if (_buffer.Read(1) != 0)
            {
                flags |= 2;
                for (int i = 0; i < 64; i++)
                {
                    _nonIntraQuantMatrix[VideoLUTs.ZigZag[i]] = (byte)_buffer.Read(8);
                }
            }
            else
            {
                Array.Copy(VideoLUTs.NonIntraQuantMatrix, _nonIntraQuantMatrix, 64);
            }

            SequenceHeader(width, height, rate, flags);
            return true;
        }

        private void SetSequence(int width, int height, int rate)
        {
            if (width is <= 0 or > 768 || height is <= 0 or > 576)
                throw new InvalidDataException("MPEG sequence dimensions exceed the decoder limits.");
            if (rate is < 1 or > 8) throw new InvalidDataException("Invalid MPEG picture rate.");

            _framerate = VideoLUTs.PictureRate[rate];
            if (_hasSequenceHeader && _width == width && _height == height) return;
            _width = width;
            _height = height;
            _hasReferenceFrame = false;
            _mbWidth = (_width + 15) >> 4;
            _mbHeight = (_height + 15) >> 4;
            _mbSize = _mbWidth * _mbHeight;

            _lumaWidth = _mbWidth << 4;
            _lumaHeight = _mbHeight << 4;

            _chromaWidth = _mbWidth << 3;
            _chromaHeight = _mbHeight << 3;

            _frameBackward = InitFrame();
            _frameCurrent = InitFrame();
            _frameForward = InitFrame();

            _hasSequenceHeader = true;
        }

        private Frame InitFrame()
            => new(_width, _height, _lumaWidth, _lumaHeight, _chromaWidth, _chromaHeight);

        private void DecodeVideoPicture(bool intraOnly)
        {
            long pictureStart = _buffer.BytesRemoved + (long)_buffer.Tell - 4;
            int temporalReference = (int)_buffer.Read(10);
            _pictureType = (VideoPictureType)_buffer.Read(3);
            _buffer.Skip(16); // skip vbv_delay

            // D frames or unknown coding type
            if (_pictureType is not (VideoPictureType.Intra or VideoPictureType.Predictive or VideoPictureType.B))
                throw new InvalidDataException("Invalid MPEG-1 picture type.");

            if (intraOnly && _pictureType != VideoPictureType.Intra)
            {
                // In SCAN there is no need to evaluate motion vectors. Consume
                // the packet timestamp but retain both prediction buffers.
                TakeTimestamp?.Invoke(pictureStart);
                _startCode = PacketStartCode.Invalid;
                return;
            }

            // Forward full_px, f_code
            if (_pictureType is VideoPictureType.Predictive or VideoPictureType.B)
            {
                _motionForward.fullPX = _buffer.Read(1) != 0;
                int fCode = (int)_buffer.Read(3);
                if (fCode == 0)
                    throw new InvalidDataException("Zero MPEG motion vector code.");
                _motionForward.rSize = fCode - 1;
            }

            // Backward full_px, f_code
            if (_pictureType is VideoPictureType.B)
            {
                _motionBackward.fullPX = _buffer.Read(1) != 0;
                int fCode = (int)_buffer.Read(3);
                if (fCode == 0)
                    throw new InvalidDataException("Zero MPEG motion vector code.");
                _motionBackward.rSize = fCode - 1;
            }

            _macroblockAddress = -1;
            Frame? temp = _frameForward;
            if (_pictureType is VideoPictureType.Intra or VideoPictureType.Predictive)
                _frameForward = _frameBackward;

            // Find first slice start code; skip extension and user data
            do
            {
                _startCode = _buffer.NextStartCode();
            }
            while (_startCode is PacketStartCode.Extension or PacketStartCode.UserData);

            // decode all slices
            while (_startCode >= PacketStartCode.SliceFirst && _startCode <= PacketStartCode.SliceLast)
            {
                DecodeSlice((int)_startCode);
                if (_macroblockAddress >= _mbSize - 1)
                    break;
                _startCode = _buffer.NextStartCode();
            }

            if (_macroblockAddress != _mbSize - 1 || _buffer.ReadPastEnd)
                throw new InvalidDataException("Incomplete MPEG picture.");

            // Only commit the packet, header and prediction pointers when
            // the entire picture is available, including the last macroblock.
            _frameCurrent!.StreamOffset = pictureStart;
            _frameCurrent.PresentationTimestamp = TakeTimestamp?.Invoke(pictureStart) ?? -1;
            _frameCurrent.TemporalReference = temporalReference;
            _frameCurrent.Coding = _pictureType;
            PictureHeader(_frameCurrent);

            // If this is a reference picture rotate the prediction pointers
            if (_pictureType is VideoPictureType.Intra or VideoPictureType.Predictive)
            {
                _frameBackward = _frameCurrent;
                _frameCurrent = temp;
            }
        }

        private void DecodeSlice(int slice)
        {
            if (slice > _mbHeight) throw new InvalidDataException("MPEG slice outside picture.");
            _sliceBegin = true;
            _macroblockAddress = (slice - 1) * _mbWidth - 1;

            // Reset motion vectors and DC predictors
            _motionBackward.h = _motionForward.h = 0;
            _motionBackward.v = _motionForward.v = 0;
            Array.Fill(_dcPredictor, 128);

            _quantizerScale = (int)_buffer.Read(5);

            // skip extra
            while (_buffer.Read(1) != 0)
                _buffer.Skip(8);

            do
            {
                nuint previous = _buffer.BitIndex;
                DecodeMacroBlock();
                if (_buffer.BitIndex == previous) throw new InvalidDataException("No MPEG slice progress.");
            }
            while (_macroblockAddress < _mbSize - 1 && _buffer.PeekNonZero(23));
        }

        private void DecodeMacroBlock()
        {
            // Decode increment
            int increment = 0;
            int t = _buffer.ReadVLC(VideoLUTs.MacroblockAddressIncrement);

            while (t == 34)
            {
                // macroblock_stuffing
                t = _buffer.ReadVLC(VideoLUTs.MacroblockAddressIncrement);
            }
            while (t == 35)
            {
                // macroblock_escape
                increment += 33;
                t = _buffer.ReadVLC(VideoLUTs.MacroblockAddressIncrement);
            }
            if (t <= 0 || _macroblockAddress + increment + t >= _mbSize)
                throw new InvalidDataException("MPEG macroblock outside picture.");
            increment += t;

            // Process any skipped macroblocks
            if (_sliceBegin)
            {
                // The first increment of each slice is relative to beginning of the
                // previous row, not the previous macroblock
                _sliceBegin = false;
                _macroblockAddress += increment;
            }
            else
            {
                if (increment > 1)
                {
                    // Skipped macroblocks reset DC predictors
                    Array.Fill(_dcPredictor, 128);

                    // Skipped macroblocks in P-pictures reset motion vectors
                    if (_pictureType is VideoPictureType.Predictive)
                    {
                        _motionForward.h = 0;
                        _motionForward.v = 0;
                    }
                }

                // Predict skipped macroblocks
                while (increment > 1)
                {
                    _macroblockAddress++;
                    _mbRow = _macroblockAddress / _mbWidth;
                    _mbCol = _macroblockAddress % _mbWidth;

                    PredictMacroblock();
                    increment--;
                }
                _macroblockAddress++;
            }

            _mbRow = _macroblockAddress / _mbWidth;
            _mbCol = _macroblockAddress % _mbWidth;

            _macroblockType = (MacroBlockType)_buffer.ReadVLC(VideoLUTs.MacroblockType[_pictureType] ?? throw new InvalidDataException($"Invalid picture type: {_pictureType}"));

            _macroblockIntra = _macroblockType.HasFlag(MacroBlockType.Intra);
            _motionForward.isSet = _macroblockType.HasFlag(MacroBlockType.Forward);
            _motionBackward.isSet = _macroblockType.HasFlag(MacroBlockType.Backward);

            // Quantizer scale
            if (_macroblockType.HasFlag(MacroBlockType.HasQuantizer))
            {
                _quantizerScale = (int)_buffer.Read(5);
            }

            if (_macroblockIntra)
            {
                // Intra-coded macroblocks reset motion vectors
                _motionBackward.h = _motionForward.h = 0;
                _motionBackward.v = _motionForward.v = 0;
            }
            else
            {
                // Non-intra macroblocks reset DC predictors
                Array.Fill(_dcPredictor, 128);

                DecodeMotionVectors();
                PredictMacroblock();
            }

            // Decode blocks
            int cbp = _macroblockType.HasFlag(MacroBlockType.CodeBlockPattern)
                ? _buffer.ReadVLC(VideoLUTs.CodeBlockPattern)
                : (_macroblockIntra ? 0x3F : 0);

            for (int block = 0, mask = 0x20; block < 6; block++, mask >>= 1)
            {
                if ((cbp & mask) != 0)
                {
                    DecodeBlock(block);
                }
            }
        }

        private void DecodeMotionVectors()
        {
            if (_motionForward.isSet)
            {
                _motionForward.h = DecodeMotionVector(_motionForward.rSize, _motionForward.h);
                _motionForward.v = DecodeMotionVector(_motionForward.rSize, _motionForward.v);
            }
            else if (_pictureType is VideoPictureType.Predictive)
            {
                // No motion information in P-picture, reset vectors
                _motionForward.h = 0;
                _motionForward.v = 0;
            }

            if (_motionBackward.isSet)
            {
                _motionBackward.h = DecodeMotionVector(_motionBackward.rSize, _motionBackward.h);
                _motionBackward.v = DecodeMotionVector(_motionBackward.rSize, _motionBackward.v);
            }
        }

        private int DecodeMotionVector(int rSize, int motion)
        {
            int fscale = 1 << rSize;
            int m_code = _buffer.ReadVLC(VideoLUTs.Motion);
            int d;

            if ((m_code != 0) && (fscale != 1))
            {
                int r = (int)_buffer.Read((nuint)rSize);
                d = ((int.Abs(m_code) - 1) << rSize) + r + 1;
                if (m_code < 0)
                {
                    d = -d;
                }
            }
            else
            {
                d = m_code;
            }

            motion += d;
            if (motion > (fscale << 4) - 1)
            {
                motion -= fscale << 5;
            }
            else if (motion < ((-fscale) << 4))
            {
                motion += fscale << 5;
            }

            return motion;
        }

        private void PredictMacroblock()
        {
            int fw_h = _motionForward.h;
            int fw_v = _motionForward.v;

            if (_motionForward.fullPX)
            {
                fw_h <<= 1;
                fw_v <<= 1;
            }

            if (_pictureType is VideoPictureType.B)
            {
                int bw_h = _motionBackward.h;
                int bw_v = _motionBackward.v;

                if (_motionBackward.fullPX)
                {
                    bw_h <<= 1;
                    bw_v <<= 1;
                }

                if (_motionForward.isSet)
                {
                    PredictFrom(_frameForward, fw_h, fw_v);
                    if (_motionBackward.isSet)
                    {
                        PredictFrom(_frameBackward, bw_h, bw_v, average: true);
                    }
                }
                else
                {
                    PredictFrom(_frameBackward, bw_h, bw_v);
                }
            }
            else
            {
                PredictFrom(_frameForward, fw_h, fw_v);
            }
        }

        private void PredictFrom(Frame? frame, int motionH, int motionV, bool average = false)
        {
            if (frame == null || _frameCurrent == null)
                throw new InvalidDataException("Missing MPEG reference frame.");

            ProcessMacroblock(frame.Y, _frameCurrent.Y, motionH, motionV, 16, average);
            ProcessMacroblock(frame.CR, _frameCurrent.CR, motionH / 2, motionV / 2, 8, average);
            ProcessMacroblock(frame.CB, _frameCurrent.CB, motionH / 2, motionV / 2, 8, average);
        }

        private void ProcessMacroblock(Plane source, Plane destination, int motionH, int motionV, int size, bool average)
        {
            int x = _mbCol * size;
            int y = _mbRow * size;
            int sx = x + (motionH >> 1);
            int sy = y + (motionV >> 1);
            int halfX = motionH & 1;
            int halfY = motionV & 1;
            // Each half-sample needs the adjacent sample along that axis.
            // A linear offset check alone admits vectors that wrap into another row.
            if (sx < 0 || sx + size + halfX > source.Width || sy < 0 || sy + size + halfY > source.Height)
                throw new InvalidDataException("MPEG motion vector outside reference picture.");

            int stride = source.Width;
            int si = sy * stride + sx;
            int di = y * stride + x;
            var s = source.Data;
            var d = destination.Data;
            int taps = (halfY << 1) | halfX;
            for (int row = 0; row < size; row++, si += stride, di += stride)
            {
                if (taps == 0 && !average)
                {
                    s.AsSpan(si, size).CopyTo(d.AsSpan(di, size));
                    continue;
                }
                for (int col = 0; col < size; col++)
                {
                    int i = si + col;
                    // Round the half-pel prediction first. Bidirectional B blocks
                    // average it with the already reconstructed forward prediction.
                    int predicted = taps switch
                    {
                        0 => s[i],
                        1 => (s[i] + s[i + 1] + 1) >> 1,
                        2 => (s[i] + s[i + stride] + 1) >> 1,
                        _ => (s[i] + s[i + 1] + s[i + stride] + s[i + stride + 1] + 2) >> 2
                    };
                    d[di + col] = (byte)(average ? (d[di + col] + predicted + 1) >> 1 : predicted);
                }
            }
        }

        private void DecodeBlock(int block)
        {
            if (_frameCurrent == null)
                throw new NullReferenceException("Frames are null");

            int n = 0;
            byte[] quant_matrix;

            // Decode DC coefficient of intra-coded blocks
            if (_macroblockIntra)
            {
                // DC prediction
                int plane_index = block > 3 ? block - 3 : 0;
                int predictor = _dcPredictor[plane_index];
                int dct_size = _buffer.ReadVLC(VideoLUTs.DCTSize[plane_index]);

                // Read DC coeff
                if (dct_size > 0)
                {
                    int differential = (int)_buffer.Read((nuint)dct_size);
                    if ((differential & (1 << (dct_size - 1))) != 0)
                    {
                        _blockData[0] = predictor + differential;
                    }
                    else
                    {
                        _blockData[0] = predictor + (-(1 << dct_size) | (differential + 1));
                    }
                }
                else
                {
                    _blockData[0] = predictor;
                }

                // Save predictor value
                _dcPredictor[plane_index] = _blockData[0];

                // Dequantize + premultiply
                _blockData[0] <<= (3 + 5);

                quant_matrix = _intraQuantMatrix;
                n = 1;
            }
            else
            {
                quant_matrix = _nonIntraQuantMatrix;
            }

            // Decode AC coefficients (+DC for non-intra)
            int level;
            while (true)
            {
                int run;
                ushort coeff = _buffer.ReadUVLC(VideoLUTs.DCTCoefficient);

                if ((coeff == 0x0001) && (n > 0) && (_buffer.Read(1) == 0))
                {
                    // end_of_block
                    break;
                }
                if (coeff == 0xffff)
                {
                    // escape
                    run = (int)_buffer.Read(6);
                    level = (int)_buffer.Read(8);
                    if (level == 0)
                    {
                        level = (int)_buffer.Read(8);
                    }
                    else if (level == 128)
                    {
                        level = (int)_buffer.Read(8) - 256;
                    }
                    else if (level > 128)
                    {
                        level = level - 256;
                    }
                }
                else
                {
                    run = coeff >> 8;
                    level = coeff & 0xff;
                    if (_buffer.Read(1) != 0)
                    {
                        level = -level;
                    }
                }

                n += run;
                if (n < 0 || n >= 64)
                {
                    throw new InvalidDataException("MPEG coefficient run exceeds block.");
                }

                int de_zig_zagged = VideoLUTs.ZigZag[n];
                n++;

                // Dequantize, oddify, clip
                level <<= 1;
                if (!_macroblockIntra)
                {
                    level += (level < 0 ? -1 : 1);
                }
                level = (level * _quantizerScale * quant_matrix[de_zig_zagged]) >> 4;
                if ((level & 1) == 0)
                {
                    level -= level > 0 ? 1 : -1;
                }
                if (level > 2047)
                {
                    level = 2047;
                }
                else if (level < -2048)
                {
                    level = -2048;
                }

                // Save premultiplied coefficient
                _blockData[de_zig_zagged] = level * VideoLUTs.PremultiplierMatrix[de_zig_zagged];
            }

            // Move block to its place
            byte[] d;
            int dw;
            int di;

            if (block < 4)
            {
                d = _frameCurrent.Y.Data;
                dw = _lumaWidth;
                di = (_mbRow * _lumaWidth + _mbCol) << 4;
                if ((block & 1) != 0)
                {
                    di += 8;
                }
                if ((block & 2) != 0)
                {
                    di += _lumaWidth << 3;
                }
            }
            else
            {
                d = (block == 4) ? _frameCurrent.CB.Data : _frameCurrent.CR.Data;
                dw = _chromaWidth;
                di = ((_mbRow * _lumaWidth) << 2) + (_mbCol << 3);
            }

            // This loop runs for every coded block. Keep the two kinds of
            // residual in the decoder's existing workspace, without a delegate
            // and closure for each 8x8 block.
            bool constant = n == 1;
            int dc = (_blockData[0] + 128) >> 8;
            if (!constant) IDCT();
            for (int y = 0; y < 8; y++, di += dw)
            {
                if (constant && _macroblockIntra)
                {
                    d.AsSpan(di, 8).Fill(Util.Clamp(dc));
                    continue;
                }
                for (int x = 0; x < 8; x++)
                {
                    int value = constant ? dc : _blockData[8 * y + x];
                    if (!_macroblockIntra) value += d[di + x];
                    d[di + x] = Util.Clamp(value);
                }
            }
            if (constant) _blockData[0] = 0;
            else Array.Clear(_blockData);
        }

        private void IDCT()
        {
            int b1, b3, b4, b6, b7, tmp1, tmp2, m0,
                x0, x1, x2, x3, x4, y3, y4, y5, y6, y7;

            // Transform columns
            for (int i = 0; i < 8; ++i)
            {
                b1 = _blockData[4 * 8 + i];
                b3 = _blockData[2 * 8 + i] + _blockData[6 * 8 + i];
                b4 = _blockData[5 * 8 + i] - _blockData[3 * 8 + i];
                tmp1 = _blockData[1 * 8 + i] + _blockData[7 * 8 + i];
                tmp2 = _blockData[3 * 8 + i] + _blockData[5 * 8 + i];
                b6 = _blockData[1 * 8 + i] - _blockData[7 * 8 + i];
                b7 = tmp1 + tmp2;
                m0 = _blockData[0 * 8 + i];
                x4 = ((b6 * 473 - b4 * 196 + 128) >> 8) - b7;
                x0 = x4 - (((tmp1 - tmp2) * 362 + 128) >> 8);
                x1 = m0 - b1;
                x2 = (((_blockData[2 * 8 + i] - _blockData[6 * 8 + i]) * 362 + 128) >> 8) - b3;
                x3 = m0 + b1;
                y3 = x1 + x2;
                y4 = x3 + b3;
                y5 = x1 - x2;
                y6 = x3 - b3;
                y7 = -x0 - ((b4 * 473 + b6 * 196 + 128) >> 8);
                _blockData[0 * 8 + i] = b7 + y4;
                _blockData[1 * 8 + i] = x4 + y3;
                _blockData[2 * 8 + i] = y5 - x0;
                _blockData[3 * 8 + i] = y6 - y7;
                _blockData[4 * 8 + i] = y6 + y7;
                _blockData[5 * 8 + i] = x0 + y5;
                _blockData[6 * 8 + i] = y3 - x4;
                _blockData[7 * 8 + i] = y4 - b7;
            }

            // Transform rows
            for (int i = 0; i < 64; i += 8)
            {
                b1 = _blockData[4 + i];
                b3 = _blockData[2 + i] + _blockData[6 + i];
                b4 = _blockData[5 + i] - _blockData[3 + i];
                tmp1 = _blockData[1 + i] + _blockData[7 + i];
                tmp2 = _blockData[3 + i] + _blockData[5 + i];
                b6 = _blockData[1 + i] - _blockData[7 + i];
                b7 = tmp1 + tmp2;
                m0 = _blockData[0 + i];
                x4 = ((b6 * 473 - b4 * 196 + 128) >> 8) - b7;
                x0 = x4 - (((tmp1 - tmp2) * 362 + 128) >> 8);
                x1 = m0 - b1;
                x2 = (((_blockData[2 + i] - _blockData[6 + i]) * 362 + 128) >> 8) - b3;
                x3 = m0 + b1;
                y3 = x1 + x2;
                y4 = x3 + b3;
                y5 = x1 - x2;
                y6 = x3 - b3;
                y7 = -x0 - ((b4 * 473 + b6 * 196 + 128) >> 8);
                _blockData[0 + i] = (b7 + y4 + 128) >> 8;
                _blockData[1 + i] = (x4 + y3 + 128) >> 8;
                _blockData[2 + i] = (y5 - x0 + 128) >> 8;
                _blockData[3 + i] = (y6 - y7 + 128) >> 8;
                _blockData[4 + i] = (y6 + y7 + 128) >> 8;
                _blockData[5 + i] = (x0 + y5 + 128) >> 8;
                _blockData[6 + i] = (y3 - x4 + 128) >> 8;
                _blockData[7 + i] = (y4 - b7 + 128) >> 8;
            }
        }

        #endregion

        #region Public Methods

        /// <summary>
        /// Rewind the internal buffer. See <see cref="DataBuffer.Rewind"/>.
        /// </summary>
        public void Rewind()
        {
            _buffer.Rewind();
            _time = 0;
            _framesDecoded = 0;
            _hasReferenceFrame = _firstInGroup = _firstInSequence = false;
            _filter = 0;
            _startCode = PacketStartCode.Invalid;
        }

        /// <summary>
        /// Decode and return one frame of video and advance the internal time by 1/framerate seconds. <br/>
        /// The returned <see cref="Frame"/> is valid until the next call of <see cref="Decode"/>.
        /// </summary>
        /// <returns></returns>
        /// <exception cref="InvalidDataException">Thrown when data is invalid</exception>
        public Frame? Decode(bool intraOnly = false, bool stalled = false, bool setup = false)
        {
            if (intraOnly) _hasReferenceFrame = false;
            SequenceDecoded = PictureDecoded = false;
            Frame? result = null;
            do
            {
                if (!FindPicture())
                {
                    if (_hasReferenceFrame && !_assumeNoBFrames &&
                        (_buffer.HasEnded || stalled && _startCode == PacketStartCode.Invalid))
                    {
                        _hasReferenceFrame = false;
                        result = _frameBackward;
                        break;
                    }
                    return null;
                }

                // Prefer a complete access unit. A starved stream may have a
                // complete last picture without the sequence_end_code. Try
                // once and retain the input, reference frames and PTS if the
                // final slice is incomplete. Never commit a partial display.
                bool trailing = _buffer.HasStartCode(PacketStartCode.Picture) == PacketStartCode.Invalid &&
                    !_buffer.HasEnded;
                if (trailing && (!stalled || !_buffer.Has(29))) return null;

                _buffer.DiscardReadBytes();
                bool requireIntra = intraOnly || _filter == 0;
                var previous = _frameForward;
                nuint start = _buffer.BitIndex;
                try
                {
                    DecodeVideoPicture(requireIntra);
                }
                catch (InvalidDataException)
                {
                    // A partially decoded picture is never a reference.
                    // Retry a short input intact. For a known error, rescan
                    // from after its start code in case a VLC ate the next
                    // prefix, retaining the two undamaged prediction buffers.
                    bool incomplete = trailing && (_buffer.ReadPastEnd || _startCode == PacketStartCode.Invalid);
                    _frameForward = previous;
                    _buffer.RestartAfterCode(start);
                    Array.Clear(_blockData);
                    if (incomplete)
                    {
                        _startCode = PacketStartCode.Picture;
                        return null;
                    }
                    TakeTimestamp?.Invoke(_buffer.BytesRemoved + (long)_buffer.Tell - 4);
                    if (_pictureType is VideoPictureType.Intra or VideoPictureType.Predictive)
                        _filter = 0;
                    _startCode = PacketStartCode.Invalid;
                    throw;
                }
                if (requireIntra && _pictureType != VideoPictureType.Intra) continue;
                _filter = 3;

                if (intraOnly || _assumeNoBFrames)
                {
                    result = _frameBackward;
                }
                else if (_pictureType == VideoPictureType.B)
                {
                    result = _frameCurrent;
                }
                else if (_hasReferenceFrame)
                {
                    result = _frameForward;
                }
                else
                {
                    _hasReferenceFrame = true;
                    // CL450 PLAY-SETUP can stop after a single decode,
                    // before there is a reordered picture to display.
                    if (setup) return null;
                }
            }
            while (result == null);

            if (result == null)
                throw new InvalidDataException();

            result.Time = _time;
            _framesDecoded++;
            _time = _framesDecoded / _framerate;

            return result;
        }

        #endregion
    }
}
