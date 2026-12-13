// Copyright (C) 2026 Ilkka Lehtoranta. SPDX-License-Identifier: MIT
// ECS color-pair and window semantics adapted from Legacy, retaining this engine's CCK pipeline.
using System.Runtime.CompilerServices;

namespace CopperMod.Amiga.Lightweight;

internal sealed partial class LightweightVideo
{
    private readonly bool _ecsAgnus, _ecsDenise, _ecsDisplay;
    private readonly ushort[] _ecsColors = new ushort[32];
    private ushort _ecsBplcon2, _ecsBplcon3, _ecsDiwHigh;
    private bool _ecsDiwHighValid;
    private int _ecsLineClocks = 227, _ecsHeight = 313;
    private readonly int _initialEcsLineClocks, _initialEcsHeight;
    private bool _externalBlank;
    private bool _ecsHorizontalStrobeMasked, _ecsHorizontalWindowOpen;
    private int _ecsHorizontalWindowOffset;

    private bool IsEcsSuperHires => _ecsDenise && (_effectiveBplcon0 & 0x8040) == 0x40;

    internal void SetExternalBlank(bool blank) => _externalBlank = blank;
    internal void MaskEcsHorizontalStrobe() => _ecsHorizontalStrobeMasked = true;

    private void ResetEcs()
    {
        Array.Clear(_ecsColors);
        _ecsBplcon2 = _ecsBplcon3 = _ecsDiwHigh = 0;
        _ecsDiwHighValid = _externalBlank = false;
        _ecsHorizontalStrobeMasked = _ecsHorizontalWindowOpen = false;
        _ecsHorizontalWindowOffset = -1;
        _ecsLineClocks = _initialEcsLineClocks;
        _ecsHeight = _initialEcsHeight;
        FramebufferWidth = _ecsLineClocks * 2 * _outputScale;
        FramebufferHeight = _ecsHeight;
    }

    private void PrepareEcsField(LightweightA500Machine machine)
    {
        _ecsLineClocks = machine.MaximumLineColorClocks;
        var beam = machine.GetCustomRegister(LightweightRegisters.Beamcon0);
        _ecsHeight = (beam & 0x80) != 0
            ? machine.GetCustomRegister(LightweightRegisters.Vtotal) + 1 + (machine.InterlaceEnabled ? 1 : 0)
            : (beam & 0x20) != 0 || !_ecsAgnus ? 313 : 263;
        var length = _ecsLineClocks * 2 * _outputScale * _ecsHeight;
        if (_rendering.Length != length) _rendering = new int[length];
        else Array.Clear(_rendering);
    }

    private void CompleteEcsFrame(long boundary, int lines, LightweightA500Machine machine)
    {
        if (_active && lines > 0)
        {
            RenderEcsCck(lines - 1, (machine.PreviousLineColorClocks - 2) * 2, previousLine: true, machine);
            ApplyPendingInputs(boundary, machine);
            RenderEcsCck(lines - 1, (machine.PreviousLineColorClocks - 1) * 2, previousLine: true, machine);
        }
        (_completed, _rendering) = (_rendering, _completed);
        FramebufferWidth = _ecsLineClocks * 2 * _outputScale;
        FramebufferHeight = _ecsHeight;
        PrepareEcsField(machine);
        _spriteOutputEnableLine = -1;
        _renderCursorInitialized = false;
        NextCycle = _active ? boundary + 2 : long.MaxValue;
    }

    private void RenderEcsPriorCck<TPath>(LightweightA500Machine machine)
        where TPath : struct, ILightweightExecutionPath
    {
        var horizontal = machine.BeamColorClock - 2;
        var line = machine.BeamLine;
        var previousLine = horizontal < 0;
        if (previousLine) { horizontal += machine.PreviousLineColorClocks; line--; }
        RenderEcsCck<TPath>(line, horizontal * 2, previousLine, machine);
    }

    private void RenderEcsCck(int line, int x, bool previousLine, LightweightA500Machine machine)
    {
        if (machine.FmvInstalled) RenderEcsCck<FmvExecutionPath>(line, x, previousLine, machine);
        else if (_aga) RenderEcsCck<AgaExecutionPath>(line, x, previousLine, machine);
        else RenderEcsCck<EcsExecutionPath>(line, x, previousLine, machine);
    }

    private bool InEcsWindow(int line, int x)
        => InEcsVerticalWindow(line) && InEcsHorizontalWindow(x);

    // A bitplane display on ECS Denise and Lisa opens at the same first
    // BPL1DAT load as ordinary sprites. Keep the existing zero-plane mode.
    // The comparator, shifters and explicit border sprites keep running.
    private bool InEcsVerticalWindow(int line)
        => (!_ecsDenise || IsSpriteOutputEnabled(line)) &&
            (line >= _verticalWindowStart && line < _verticalWindowStop ||
             _verticalWindowStop > 4096 && line < _verticalWindowStop - 4096);

    private bool InEcsHorizontalWindow(int x)
        => x >= _horizontalWindowStart && x < _horizontalWindowStop ||
            _horizontalWindowStop > 512 && x < _horizontalWindowStop - 512;

    // A masked STRHOR leaves Denise's 9-bit counter running through the
    // line boundary. The next strobe resets the counter but the DIW latch
    // continues until a comparator fires.
    private int GetEcsWindowAfterMaskedStrobe(int x, LightweightA500Machine machine)
    {
        if (x == 0)
        {
            if (_ecsHorizontalStrobeMasked)
            {
                var previousWidth = machine.PreviousLineColorClocks * 2;
                if (_ecsHorizontalWindowOffset < 0)
                {
                    _ecsHorizontalWindowOpen = InEcsHorizontalWindow(previousWidth - 1);
                    _ecsHorizontalWindowOffset = 0;
                }
                _ecsHorizontalWindowOffset = (_ecsHorizontalWindowOffset + previousWidth) & 511;
                _ecsHorizontalStrobeMasked = false;
            }
            else if (_ecsHorizontalWindowOffset >= 0)
                _ecsHorizontalWindowOffset = 0;
        }

        if (_ecsHorizontalWindowOffset < 0) return -1;

        var window = 0;
        for (var sample = 0; sample < 2; sample++)
        {
            var counter = (x + sample + _ecsHorizontalWindowOffset) & 511;
            if (counter == _horizontalWindowStart) _ecsHorizontalWindowOpen = true;
            if (counter == (_horizontalWindowStop & 511)) _ecsHorizontalWindowOpen = false;
            if (_ecsHorizontalWindowOpen) window |= 1 << sample;
        }
        if (_ecsHorizontalWindowOffset == 0 && _ecsHorizontalWindowOpen == InEcsHorizontalWindow(x + 1))
            _ecsHorizontalWindowOffset = -1;
        return window;
    }

    private bool InEcsWindow(int line, int x, int horizontalWindow)
        => horizontalWindow < 0 ? InEcsWindow(line, x) :
            (horizontalWindow & (1 << (x & 1))) != 0 && InEcsVerticalWindow(line);

    [MethodImpl(MethodImplOptions.NoInlining)]
    private void RenderEcsCck<TPath>(int line, int x, bool previousLine, LightweightA500Machine machine)
        where TPath : struct, ILightweightExecutionPath
    {
        if (line < 0 || line >= _ecsHeight || x < 0 || x + 1 >= _ecsLineClocks * 2) return;
        if (TPath.Fmv) { RenderAgaCck<FmvExecutionPath>(line, x, machine); return; }
        if (TPath.Aga) { RenderAgaCck<AgaExecutionPath>(line, x, machine); return; }
        var horizontalWindow = _ecsHorizontalWindowOffset >= 0 || _ecsHorizontalStrobeMasked && x == 0
            ? GetEcsWindowAfterMaskedStrobe(x, machine) : -1;
        if (IsEcsSuperHires)
        {
            var longLine = previousLine ? machine.PreviousRasterLineWasLong : machine.IsLongRasterLine;
            RenderEcsSuperHiresCck<TPath>(line, x, longLine, horizontalWindow, machine);
            return;
        }
        var hires = (_effectiveBplcon0 & 0x8000) != 0;
        var resolution = hires ? 2 : 1;
        var enabled = _ecsDenise && (_effectiveBplcon0 & 1) != 0;
        var dual = (_effectiveBplcon0 & 0x400) != 0;
        var ham = (_effectiveBplcon0 & 0x800) != 0;
        var planeFiveColor = _lowResColorMode == LowResColorMode.PlaneFiveColor;
        var outputIndex = (line * _ecsLineClocks * 2 + x) * _outputScale;
        Span<int> codes = stackalloc int[4];
        Span<int> sprites = stackalloc int[4];
        sprites.Fill(-1);
        for (var i = 0; i < resolution * 2; i++) codes[i] = ShiftPlayfieldPixel(x * resolution + i);
        for (var i = 0; i < resolution * 2; i += resolution)
        {
            var lowX = x + i / resolution;
            if (machine.IsRasterBlanked<TPath>(line, lowX) ||
                !InEcsWindow(line, lowX, horizontalWindow) && !(enabled && (_ecsBplcon3 & 2) != 0)) continue;
            var showSprite = IsSpriteOutputEnabled(line) || enabled && (_ecsBplcon3 & 2) != 0;
            if (hires)
            {
                var a = dual ? _dualPlayfieldPixels[codes[i]] : 0;
                var b = dual ? _dualPlayfieldPixels[codes[i + 1]] : 0;
                if (dual)
                    machine.ComposeDualHiresSpriteColorIndexes(line, lowX, a >> 4, b >> 4, codes[i], codes[i + 1],
                        out sprites[i], out sprites[i + 1]);
                else
                    machine.ComposeHiresSpriteColorIndexes(line, lowX,
                        codes[i], codes[i + 1], _effectiveSpritePlayfieldPlacement, out sprites[i], out sprites[i + 1]);
            }
            else
            {
                var pixel = _dualPlayfieldPixels[codes[i]];
                sprites[i] = dual ? machine.ComposeSpriteColorIndex(line, lowX, 1, pixel >> 4, codes[i]) :
                    machine.ComposeSpriteColorIndex(line, lowX, codes[i], _effectiveSpritePlayfieldPlacement);
            }
            if (!showSprite) { sprites[i] = -1; if (hires) sprites[i + 1] = -1; }
        }
        for (var i = 0; i < resolution * 2; i++)
        {
            var lowX = x + i / resolution;
            var blank = machine.IsRasterBlanked<TPath>(line, lowX) || enabled && (_ecsBplcon3 & 1) != 0 && _externalBlank;
            var inside = InEcsWindow(line, lowX, horizontalWindow);
            var code = codes[i];
            var index = dual ? _dualPlayfieldPixels[code] & 15 : code;
            if (planeFiveColor) index = SelectPlaneFiveColor(index);
            var sprite = sprites[i];
            var colorRegister = (sprite >= 0 ? sprite : index) & 31;
            if (!inside && !(enabled && (_ecsBplcon3 & 2) != 0)) sprite = -1;
            int color;
            if (ham && inside)
            {
                var component = (index & 15) * 17;
                _hamColor = (code >> 4) switch
                {
                    0 => Palette[index & 15], 1 => (_hamColor & ~255) | component,
                    2 => (_hamColor & ~0xFF0000) | (component << 16),
                    _ => (_hamColor & ~0xFF00) | (component << 8)
                };
                color = sprite >= 0 ? Palette[sprite] : _hamColor;
            }
            else color = Palette[sprite >= 0 ? sprite : (_ecsDenise && (_ecsBplcon2 & 0x200) != 0 ? index & 31 : index)];
            if (!inside && sprite < 0)
            {
                _hamColor = Palette[0];
                color = enabled && (_ecsBplcon3 & 0x20) != 0 ? unchecked((int)0xFF000000) : Palette[0];
                if (enabled && (_ecsBplcon3 & 0x10) == 0) color &= 0x00FFFFFF;
            }
            else if (enabled && ((_ecsBplcon2 & 0x800) != 0 && (code & (1 << ((_ecsBplcon2 >> 12) & 7))) != 0 ||
                ((_ecsBplcon2 & 0x400) != 0 ? (_ecsColors[colorRegister] & 0x8000) != 0 : colorRegister == 0) ||
                (_ecsBplcon3 & 2) != 0 && _externalBlank))
                color &= 0x00FFFFFF;
            if (blank) color = enabled && (_ecsBplcon3 & 2) != 0 && _externalBlank && !machine.IsRasterBlanked<TPath>(line, lowX)
                ? 0 : unchecked((int)0xFF000000);
            var repeats = Math.Max(1, _outputScale / resolution);
            if (_outputScale >= resolution)
                for (var j = 0; j < repeats; j++) _rendering[outputIndex + i * repeats + j] = color;
            else if (i % (resolution / _outputScale) == 0)
                _rendering[outputIndex + i / (resolution / _outputScale)] = color;
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private void RenderEcsSuperHiresCck<TPath>(int line, int x, bool longLine, int horizontalWindow,
        LightweightA500Machine machine)
        where TPath : struct, ILightweightExecutionPath
    {
        var enabled = (_effectiveBplcon0 & 1) != 0;
        var borderSprites = enabled && (_ecsBplcon3 & 2) != 0;
        var blankInput = enabled && (_ecsBplcon3 & 1) != 0 && _externalBlank;
        // STRLONG delays Denise's output by one lores sample. Composition
        // and collision sampling still use the original beam coordinates.
        var rowWidth = _ecsLineClocks * 2;
        var outputIndex = (line * rowWidth + x + (longLine ? 1 : 0)) * _outputScale;
        var outputEnd = (line + 1) * rowWidth * _outputScale;
        const int black = unchecked((int)0xFF000000);
        if (longLine && x == 0) _rendering.AsSpan(outputIndex - _outputScale, _outputScale).Fill(black);

        for (var lowX = x; lowX < x + 2; lowX++, outputIndex += _outputScale)
        {
            var first = ShiftPlayfieldPixel(lowX * 4);
            var second = ShiftPlayfieldPixel(lowX * 4 + 1);
            var third = ShiftPlayfieldPixel(lowX * 4 + 2);
            var fourth = ShiftPlayfieldPixel(lowX * 4 + 3);
            var inside = InEcsWindow(line, lowX, horizontalWindow);
            var rasterBlank = machine.IsRasterBlanked<TPath>(line, lowX);
            var visibleWindow = !rasterBlank && (inside || borderSprites);
            var spriteRegister = machine.ComposeEcsSuperHiresSprites(line, lowX * 2, first, second, third, fourth,
                _effectiveSpritePlayfieldPlacement, visibleWindow,
                visibleWindow && (borderSprites || IsSpriteOutputEnabled(line)), out var sprites, out var clearedPlayfield);
            if (!inside && sprites != 15) _hamColor = Palette[0];

            if (outputIndex >= outputEnd) continue;
            if (rasterBlank || blankInput)
            {
                var blankColor = borderSprites && !rasterBlank ? 0 : black;
                _rendering.AsSpan(outputIndex, _outputScale).Fill(blankColor);
                continue;
            }

            var clearRight = (clearedPlayfield & 12) != 0;
            var clearLeft = clearedPlayfield != 0;
            var index02 = inside ? (clearRight ? 0 : (third & 3) << 2) | (clearLeft ? 0 : first & 3) : -1;
            var index13 = inside ? (clearRight ? 0 : (fourth & 3) << 2) | (clearLeft ? 0 : second & 3) : -1;

            _rendering[outputIndex] = DecodeEcsSuperHiresPixel(first, (sprites & 1) != 0 ? spriteRegister : index02,
                high: true, enabled);
            if (_outputScale >= 2)
                _rendering[outputIndex + _outputScale / 2] = DecodeEcsSuperHiresPixel(third,
                    (sprites & 4) != 0 ? spriteRegister : index02, high: false, enabled);
            if (_outputScale == 4)
            {
                _rendering[outputIndex + 1] = DecodeEcsSuperHiresPixel(second,
                    (sprites & 2) != 0 ? spriteRegister : index13, high: true, enabled);
                _rendering[outputIndex + 3] = DecodeEcsSuperHiresPixel(fourth,
                    (sprites & 8) != 0 ? spriteRegister : index13, high: false, enabled);
            }
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private int DecodeEcsSuperHiresPixel(int code, int colorRegister, bool high, bool enabled)
    {
        if (colorRegister < 0)
        {
            var border = enabled && (_ecsBplcon3 & 0x20) != 0 ? unchecked((int)0xFF000000) : Palette[0];
            return enabled && (_ecsBplcon3 & 0x10) == 0 ? border & 0x00FFFFFF : border;
        }

        var encoded = _ecsColors[colorRegister];
        var color = SuperHiresColor(encoded, high);
        if (enabled && ((_ecsBplcon2 & 0x800) != 0 && (code & (1 << ((_ecsBplcon2 >> 12) & 7))) != 0 ||
            ((_ecsBplcon2 & 0x400) != 0 ? (encoded & 0x8000) != 0 : colorRegister == 0) ||
            (_ecsBplcon3 & 2) != 0 && _externalBlank))
            color &= 0x00FFFFFF;
        return color;
    }

    // One register supplies two 35 ns samples within the four-pixel group.
    private static int SuperHiresColor(ushort encoded, bool high)
    {
        var shift = high ? 2 : 0;
        var r = (encoded >> (8 + shift) & 3) * 85;
        var g = (encoded >> (4 + shift) & 3) * 85;
        var b = (encoded >> shift & 3) * 85;
        return unchecked((int)0xFF000000) | r << 16 | g << 8 | b;
    }
}
