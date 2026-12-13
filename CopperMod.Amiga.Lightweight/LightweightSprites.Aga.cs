// Copyright (C) 2026 Ilkka Lehtoranta. SPDX-License-Identifier: MIT
using System.Numerics;

namespace CopperMod.Amiga.Lightweight;

internal sealed partial class LightweightSprites
{
    private const int AgaSpriteSh10 = 1 << 10;
    private readonly bool _aga;
    private readonly AgaChannel[] _agaChannels;
    private readonly byte[] _agaCollisionMatches;
    private ushort _agaCollisionControl, _agaBanks = 0x11;
    private int _agaStep = 4;
    private ulong _agaSpriteShiftMask;
    private bool _agaScanDouble;
    private ulong _agaPendingPayload;

    internal LightweightSprites(bool aga = false, bool ecsDenise = false)
    {
        _aga = aga;
        _ecsDenise = ecsDenise;
        _agaChannels = aga ? new AgaChannel[8] : [];
        _agaCollisionMatches = aga ? new byte[256] : [];
    }

    private void ResetAgaSprites()
    {
        Array.Clear(_agaChannels);
        _agaCollisionControl = 0; _agaBanks = 0x11;
        _agaStep = 4;
        _agaSpriteShiftMask = ~(1UL << 32);
        _agaScanDouble = false;
        _agaPendingPayload = 0;
    }

    internal void ConfigureAga(ushort bplcon0, ushort bplcon3, ushort bplcon4, ushort fmode)
    {
        var mode = bplcon3 >> 6 & 3;
        _agaStep = mode switch { 1 => 4, 2 => 2, 3 => 1,
            _ => (bplcon0 & 0x8040) == 0x40 ? 2 : 4 };
        _agaBanks = bplcon4;
        _agaSpriteShiftMask = (fmode & 12) == 12 ? ulong.MaxValue : ~(1UL << 32);
        var scanDouble = (fmode & 0x8000) != 0;
        if (_agaScanDouble != scanDouble) _dirtyMask |= 255;
        _agaScanDouble = scanDouble;
    }

    internal void OnAgaDmaData(int sprite, bool dataA, ulong value, int bits, long cycle)
    {
        QueueDmaInput(dataA ? PendingInputKind.DmaDataA : PendingInputKind.DmaDataB,
            sprite, (ushort)(value >> (bits - 16)), cycle);
        _agaPendingPayload = LightweightAgaData.ExpandDma(value, bits);
    }

    internal bool OnAgaRegisterWrite(ushort offset, ushort value, long cycle, int mode, ushort busResidue)
    {
        if ((offset & 4) != 0)
            _agaPendingPayload = LightweightAgaData.ExpandRegisterWord(value, mode, busResidue);
        return OnRegisterWrite(offset, value, cycle);
    }

    private void ApplyAgaDmaData(int sprite, bool dataA)
    {
        ref var state = ref _agaChannels[sprite];
        if (dataA) state.DataA = _agaPendingPayload;
        else state.DataB = _agaPendingPayload;
    }

    private void ApplyAgaRegister()
    {
        var relative = _pendingOffset - LightweightRegisters.SpritePosFirst;
        var register = relative & 7;
        if ((register & 4) != 0)
            ApplyAgaDmaData(relative >> 3, register == 4);
    }

    // x is the existing raster position expressed in 35 ns units. Sampling
    // every output subpixel lets sprite and playfield resolutions differ,
    // without adding a device deadline or a second horizontal clock.
    internal int ComposeAgaPixel(int line, int x, int placement, int code)
    {
        if (_outputLine != line || x <= _lastOutputX) BeginAgaLine(line, x);
        else if ((_dirtyMask & 255) != 0) UpdateAgaComparators(x, false);
        if (_nextStart <= x) LatchAgaComparators(x);
        _lastOutputX = x;
        var matches = _agaCollisionMatches[code];
        if ((_dirtyMask & 0x100) != 0 && (matches & 1) != 0)
        { _collisionData |= 1; _dirtyMask &= 255; }
        if (_shiftingMask == 0) return -1;

        Span<int> pixels = stackalloc int[8];
        pixels.Clear();
        var active = (uint)_shiftingMask;
        var groups = 0;
        while (active != 0)
        {
            var sprite = BitOperations.TrailingZeroCount(active);
            active &= active - 1;
            ref var state = ref _agaChannels[sprite];
            var index = (x - state.Start) / state.Step;
            if (index >= 64)
            { _shiftingMask &= (byte)~(1 << sprite); continue; }
            if (index >= state.NextIndex)
            {
                if ((state.ShiftA | state.ShiftB) == 0)
                { _shiftingMask &= (byte)~(1 << sprite); continue; }
                SampleAgaSprite(ref state, index);
            }
            var pixel = state.Pixel;
            pixels[sprite] = pixel;
            if (pixel != 0 && (_collisionSpriteEnable & (1 << sprite)) != 0)
                groups |= 1 << (sprite >> 1);
        }
        if (groups != 0)
        {
            var bits = (int)SpritePairCollisions[groups];
            if ((matches & 2) != 0) bits |= groups << 1;
            if ((matches & 4) != 0) bits |= groups << 5;
            _collisionData |= (ushort)bits;
        }
        for (var even = 0; even < 8; even += 2)
        {
            var odd = even + 1;
            // ATT is a pair control, even before the odd comparator starts or
            // when its data are transparent. The whole pair uses OSPRM.
            var attached = (_channels[odd].Ctl & 0x80) != 0;
            var pixel = attached ? ((_lineArmedMask & (1 << even)) != 0 ?
                pixels[even] | pixels[odd] << 2 : 0) :
                pixels[even] != 0 ? pixels[even] : pixels[odd];
            if (pixel == 0) continue;
            var group = even >> 1;
            if (group >= placement) return -1;
            var bank = attached || pixels[even] == 0 ? _agaBanks & 15 : _agaBanks >> 4 & 15;
            return bank * 16 + (attached ? pixel : group * 4 + pixel);
        }
        return -1;
    }

    private void SampleAgaSprite(ref AgaChannel state, int index)
    {
        var skipped = index - state.NextIndex;
        if (skipped != 0)
        {
            var wide = _agaSpriteShiftMask == ulong.MaxValue;
            state.ShiftA = AdvanceAgaSpriteAcrossGap(state.ShiftA, skipped, wide);
            state.ShiftB = AdvanceAgaSpriteAcrossGap(state.ShiftB, skipped, wide);
        }

        state.Pixel = (int)(state.ShiftA >> 63) | (int)(state.ShiftB >> 63) << 1;
        // Both halves continue shifting. Only the link from the low half
        // into the high half is controlled by the live sprite FMODE.
        state.ShiftA = (state.ShiftA << 1) & _agaSpriteShiftMask;
        state.ShiftB = (state.ShiftB << 1) & _agaSpriteShiftMask;
        state.NextIndex = index + 1;
    }

    private static ulong AdvanceAgaSpriteAcrossGap(ulong data, int clocks, bool wide)
    {
        if (wide) return data << clocks;
        if (clocks >= 32) return 0;
        return ((ulong)((uint)(data >> 32) << clocks) << 32) | ((uint)data << clocks);
    }

    internal void BeginAgaRasterLine(int line, int previousLineSamples)
        => BeginAgaLine(line, 0, previousLineSamples);

    private void BeginAgaLine(int line, int x, int previousLineSamples = 0)
    {
        if (!_collisionPlanesEnabled && _collisionTailLine != line)
        { _dirtyMask &= 255; _collisionTailLine = -1; }
        // Lisa continues shifting across the Agnus line rollover. On a
        // standard raster these early samples are in the right overscan.
        var carry = previousLineSamples != 0 && _outputLine == line - 1 &&
            _lastOutputX == previousLineSamples - 1 ? _shiftingMask : (byte)0;
        var active = (uint)carry;
        while (active != 0)
        {
            var sprite = BitOperations.TrailingZeroCount(active);
            active &= active - 1;
            _agaChannels[sprite].Start -= previousLineSamples;
        }
        _outputLine = line; _lastOutputX = x - 1;
        _upcomingMask = 0;
        _lineArmedMask = _shiftingMask = carry;
        _latchedAttachedMask &= carry;
        UpdateAgaComparators(x, true);
    }

    private int AgaStart(in SpriteChannel state)
        => ((((state.Pos & (_agaScanDouble ? 127 : 255)) << 1) | (state.Ctl & 1)) + 1) * 4 +
            (state.Ctl >> 4 & 1) * 2 + (state.Ctl >> 3 & 1);

    // SSCAN2 makes SH10 a don't-care in Lisa's comparator. Both horizontal
    // positions can latch the same sprite data, independently of Alice's DMA.
    private int NextAgaMatch(int start, int fromX)
    {
        // The first two lores positions precede the horizontal counter load.
        fromX = Math.Max(fromX, 12);
        if (start < fromX && _agaScanDouble) start += AgaSpriteSh10;
        return start >= fromX ? start : int.MaxValue;
    }

    private void UpdateAgaComparators(int x, bool begin)
    {
        var dirty = begin ? 255 : _dirtyMask & 255;
        _dirtyMask &= 0x100;
        for (var sprite = 0; sprite < 8; sprite++)
        {
            var bit = (byte)(1 << sprite);
            if ((dirty & bit) == 0) continue;
            // The position comparator can match again while the old data is latched.
            var wasUpcoming = (_upcomingMask & bit) != 0;
            _upcomingMask &= (byte)~bit;
            // Alice controls vertical DMA. Lisa matches whenever SPRxDATA has armed the channel.
            if ((_armedMask & bit) != 0)
            {
                var start = AgaStart(in _channels[sprite]);
                if (NextAgaMatch(start, x) != int.MaxValue)
                { _lineArmedMask |= bit; _upcomingMask |= bit; }
                if (begin)
                {
                    var visibleStart = NextAgaMatch(start, x - 64 * _agaStep + 1);
                    if (visibleStart < x) { _lineArmedMask |= bit; LatchAgaSprite(sprite, visibleStart); }
                }
            }
            else if (wasUpcoming && (_shiftingMask & bit) == 0) _lineArmedMask &= (byte)~bit;
        }
        RefreshAgaStart(x);
    }

    private void LatchAgaComparators(int x)
    {
        for (var sprite = 0; sprite < 8; sprite++)
        {
            var bit = (byte)(1 << sprite);
            if ((_upcomingMask & bit) == 0) continue;
            var start = AgaStart(in _channels[sprite]);
            if (NextAgaMatch(start, x) != x) continue;
            if (!_agaScanDouble || x != start) _upcomingMask &= (byte)~bit;
            LatchAgaSprite(sprite, x);
        }
        RefreshAgaStart(x + 1);
    }

    private void LatchAgaSprite(int sprite, int start)
    {
        ref var state = ref _agaChannels[sprite];
        state.Start = start; state.Step = _agaStep;
        state.ShiftA = state.DataA; state.ShiftB = state.DataB;
        state.NextIndex = state.Pixel = 0;
        var bit = (byte)(1 << sprite);
        _shiftingMask |= bit;
        if ((_channels[sprite].Ctl & 0x80) != 0) _latchedAttachedMask |= bit;
        else _latchedAttachedMask &= (byte)~bit;
    }

    private void RefreshAgaStart(int fromX)
    {
        _nextStart = int.MaxValue;
        for (var sprite = 0; sprite < 8; sprite++)
            if ((_upcomingMask & (1 << sprite)) != 0)
                _nextStart = Math.Min(_nextStart, NextAgaMatch(AgaStart(in _channels[sprite]), fromX));
    }

    internal void SetAgaCollisionControl(ushort value)
    { _agaCollisionControl = value; UpdateAgaCollisionMatches(); }

    private void UpdateAgaCollisionMatches()
    {
        var enabled = (_collisionControl >> 6 & 63) | (_agaCollisionControl & 0xC0);
        var match = (_collisionControl & 63) | (_agaCollisionControl & 3) << 6;
        for (var code = 0; code < 256; code++)
        {
            var mismatch = (code ^ match) & enabled;
            var odd = (mismatch & 0x55) == 0; var even = (mismatch & 0xAA) == 0;
            _agaCollisionMatches[code] = (byte)((odd && even ? 1 : 0) |
                (odd && (even || _collisionDual) ? 2 : 0) | (even ? 4 : 0));
        }
    }

    private partial struct AgaChannel
    {
        internal ulong DataA, DataB, ShiftA, ShiftB;
        internal int Start, Step, NextIndex, Pixel;
    }
}
