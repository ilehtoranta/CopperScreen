using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using System.Runtime.Intrinsics.X86;

namespace CopperMod.Amiga.Lightweight;

/// <summary>
/// Direct OCS/ECS Denise output for one uncropped field. The completed and
/// rendering arrays are reused and exchanged at the field boundary.
/// </summary>
internal sealed partial class LightweightVideo
{
    internal const int PalRasterWidth =
        LightweightClock.CpuCyclesPerLine / LightweightClock.CpuCyclesPerColorClock * 2;
    internal const int PalRasterHeight = LightweightClock.PalLongFieldLines;
    private const int OcsDeniseLastHorizontalCount = 0x1C7;
    internal const int OcsHorizontalBlankStart = 15;
    internal const int OcsHorizontalBlankStop = 98;
    private const int VisibleRasterYStart = 26;
    private const int VisibleRasterYStop = 312;
    private const int MaxPlanes = 6;
    private const int PaletteColorCount = 64;
    private const ulong PlaneZeroLowMask = 0x1041_0410_4104_1041UL;
    private const uint PlaneZeroHighMask = 0x0410_4104u;

    private enum LowResColorMode : byte { Normal, HamOrDual, PlaneFiveColor }

    private readonly int[] _bufferA;
    private readonly int[] _bufferB;
    private readonly int _outputScale;
    private readonly ushort[] _dataLatches = new ushort[MaxPlanes];
    private readonly ushort[] _intermediate = new ushort[MaxPlanes];
    // Six bits per physical pixel, with the next pixel at bits 90..95.
    // Reloads replace only their plane's sixteen bits; parity timing is unchanged.
    private ulong _pixelShiftersLow;
    private uint _pixelShiftersHigh;
    private readonly int[] _palette = new int[PaletteColorCount];
    private int[] _completed;
    private int[] _rendering;
    private ushort _effectiveBplcon0;
    private ushort _effectiveBplcon1;
    private int _effectiveScrolls;
    private int _hamColor;
    private int _effectiveSpritePlayfieldPlacement;
    private ushort _effectiveBplcon2;
    private LowResColorMode _lowResColorMode;
    // Raw six-plane code -> palette index (low nibble), sprite placement (high).
    // Only the dual path reads this register-derived, 64-byte table.
    private readonly byte[] _dualPlayfieldPixels = new byte[64];
    private ushort _effectiveDiwStart;
    private ushort _effectiveDiwStop;
    private int _effectivePlaneCount;
    private int _effectivePlaneMask;
    private int _effectivePlanePairMask;
    private int _horizontalWindowStart;
    private int _horizontalWindowStop;
    private int _verticalWindowStart;
    private int _verticalWindowStop;
    private ushort _pendingControlValue;
    private ushort _pendingControlOffset;
    private long _pendingControlCycle;
    private ushort _pendingDataValue;
    private int _pendingDataPlane;
    private long _pendingDataCycle;
    private int _pendingReloadParity;
    private int _spriteOutputEnableLine;
    private int _renderLine;
    private int _renderX;
    private int _renderIndex;
    private bool _renderLineVerticallyBlanked;
    private bool _renderLineVerticallyInWindow;
    private bool _renderLineSpriteOutputEnabled;
    private bool _renderCursorInitialized;
    private bool _active;

    internal LightweightVideo(LightweightA500Configuration configuration)
    {
        _aga = configuration.DeniseModel == LightweightDeniseModel.Lisa4203;
        _ecsAgnus = configuration.AgnusModel != LightweightAgnusModel.Mos8371;
        _ecsDenise = configuration.DeniseModel != LightweightDeniseModel.Mos8362;
        _ecsDisplay = _ecsAgnus || _ecsDenise;
        var ntsc = configuration.Cd32Region == LightweightCd32Region.Ntsc;
        _initialEcsLineClocks = ntsc ? 228 : 227;
        _initialEcsHeight = ntsc ? 263 : PalRasterHeight;
        if (configuration.FramebufferWidth != PalRasterWidth && configuration.FramebufferWidth != 2 * PalRasterWidth &&
            !(_ecsDisplay && configuration.FramebufferWidth == 4 * PalRasterWidth) ||
            configuration.FramebufferHeight != _initialEcsHeight)
        {
            throw new ArgumentException(
                $"Output requires a 454/908-pixel PAL-width selection (1816 also available with ECS) and initial height {_initialEcsHeight}.",
                nameof(configuration));
        }
        _outputScale = configuration.FramebufferWidth / PalRasterWidth;
        _agaOutputSampleShift = _outputScale switch { 4 => 0, 2 => 1, _ => 2 };
        var initialPixels = _initialEcsLineClocks * 2 * _outputScale * _initialEcsHeight;
        _bufferA = new int[initialPixels];
        _bufferB = new int[initialPixels];
        _completed = _bufferA;
        _rendering = _bufferB;
        Reset();
    }

    internal ReadOnlyMemory<int> Framebuffer => _completed;
    internal int FramebufferWidth { get; private set; }
    internal int FramebufferHeight { get; private set; }
    internal long NextCycle { get; private set; }
    internal ushort EffectiveBplcon0 => _effectiveBplcon0;
    internal bool Active => _active;
    internal string? UnsupportedActiveFeature { get; private set; }

    // The readonly array and this checked view share the same fixed extent.
    // No palette storage or renderer field layout changes are needed.
    private Span<int> Palette
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => MemoryMarshal.CreateSpan(
            ref MemoryMarshal.GetArrayDataReference(_palette), PaletteColorCount);
    }

    internal void Reset()
    {
        Array.Clear(_bufferA);
        Array.Clear(_bufferB);
        Array.Clear(_dataLatches);
        Array.Clear(_intermediate);
        _pixelShiftersLow = 0;
        _pixelShiftersHigh = 0;
        Array.Fill(_palette, unchecked((int)0xFF000000));
        _completed = _bufferA;
        _rendering = _bufferB;
        _effectiveBplcon0 = 0;
        _effectiveBplcon1 = 0;
        _effectiveScrolls = 0;
        _hamColor = unchecked((int)0xFF000000);
        _effectiveSpritePlayfieldPlacement = 0;
        _effectiveBplcon2 = 0;
        _lowResColorMode = LowResColorMode.Normal;
        UpdateDualPlayfieldPixels();
        _effectiveDiwStart = 0;
        _effectiveDiwStop = 0;
        _effectivePlaneCount = 0;
        _effectivePlaneMask = 0;
        _effectivePlanePairMask = 0;
        UpdateWindowBounds();
        if (!_ecsDisplay) ResolveOcsHorizontalWindow(0, open: false);
        _pendingControlValue = 0;
        _pendingControlOffset = 0;
        _pendingControlCycle = long.MaxValue;
        _pendingDataValue = 0;
        _pendingDataPlane = -1;
        _pendingDataCycle = long.MaxValue;
        _pendingReloadParity = 0;
        _spriteOutputEnableLine = -1;
        _renderLine = 0;
        _renderX = 0;
        _renderIndex = 0;
        _renderLineVerticallyBlanked = true;
        _renderLineVerticallyInWindow = false;
        _renderLineSpriteOutputEnabled = false;
        _renderCursorInitialized = false;
        _active = false;
        NextCycle = long.MaxValue;
        UnsupportedActiveFeature = null;
        ResetEcs();
        ResetAga();
    }

    internal void OnRegisterWrite(ushort offset, ushort value, long cycle)
    {
        if (offset is >= LightweightRegisters.ColorFirst and <= LightweightRegisters.ColorLast)
        {
            if (_aga) WriteAgaColor((offset - LightweightRegisters.ColorFirst) >> 1, value);
            else UpdatePalette((offset - LightweightRegisters.ColorFirst) >> 1, value);
            ActivateAfter(cycle);
            return;
        }
        if (offset is LightweightRegisters.Bplcon0 or LightweightRegisters.Bplcon1 or
            LightweightRegisters.Bplcon2 or LightweightRegisters.Clxcon or
            LightweightRegisters.Diwstrt or LightweightRegisters.Diwstop or LightweightRegisters.Diwhigh or LightweightRegisters.Bplcon3 or LightweightRegisters.Bplcon4 or LightweightRegisters.Fmode or LightweightRegisters.Clxcon2)
        {
            _pendingControlOffset = offset;
            _pendingControlValue = value;
            _pendingControlCycle = cycle + LightweightClock.CpuCyclesPerColorClock;
        }
        else if (offset >= LightweightRegisters.BpldatFirst &&
            offset <= (_aga ? LightweightRegisters.AgaBpldatLast : LightweightRegisters.BpldatLast) &&
            ((offset - LightweightRegisters.BpldatFirst) & 1) == 0)
        {
            AcceptStandardBitplaneWord(
                (offset - LightweightRegisters.BpldatFirst) >> 1,
                value,
                cycle);
        }

        if (offset == LightweightRegisters.DmaconWrite ||
            offset is LightweightRegisters.Bplcon0 or LightweightRegisters.Bplcon1 or
                LightweightRegisters.Bplcon2 or LightweightRegisters.Clxcon or
                LightweightRegisters.Diwstrt or LightweightRegisters.Diwstop or LightweightRegisters.Diwhigh or LightweightRegisters.Bplcon3 or LightweightRegisters.Bplcon4 or LightweightRegisters.Fmode or LightweightRegisters.Clxcon2 ||
            offset >= LightweightRegisters.BpldatFirst && offset <= (_aga ? LightweightRegisters.AgaBpldatLast : LightweightRegisters.BpldatLast))
        {
            ActivateAfter(cycle);
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void AcceptStandardBitplaneWord(int plane, ushort value, long outputCycle)
    {
        if ((uint)plane >= MaxPlanes)
        {
            return;
        }
        _pendingDataPlane = plane;
        _pendingDataValue = value;
        _pendingDataCycle = outputCycle + LightweightClock.CpuCyclesPerColorClock;
        ActivateAfter(outputCycle);
    }

    internal void ActivateForSprite(long cycle)
        => ActivateAfter(cycle);

    [SkipLocalsInit]
    internal void Step<TPath>(long cycle, LightweightA500Machine machine)
        where TPath : struct, ILightweightExecutionPath
    {
        System.Diagnostics.Debug.Assert(
            cycle == NextCycle,
            "Video must advance at its published CCK.");
        RenderPriorPhysicalCck<TPath>(machine);
        ApplyPendingInputs(cycle, machine);
        NextCycle = cycle + LightweightClock.CpuCyclesPerColorClock;
    }

    internal void CompleteFrame(
        long boundaryCycle,
        int completedFieldLines,
        LightweightA500Machine machine)
    {
        if (_ecsDisplay)
        {
            CompleteEcsFrame(boundaryCycle, completedFieldLines, machine);
            return;
        }
        if (_active)
        {
            var finalRow = (completedFieldLines - 1) * PalRasterWidth;
            _renderLine = completedFieldLines - 1;
            CompareOcsVerticalWindow(completedFieldLines);
            UpdateRenderLineState();
            RenderPixelPair(
                completedFieldLines - 1,
                PalRasterWidth - 4,
                finalRow + PalRasterWidth - 4,
                machine);
            _renderX = PalRasterWidth - 2;
            ApplyPendingInputs(boundaryCycle, machine);
            RenderPixelPair(
                completedFieldLines - 1,
                PalRasterWidth - 2,
                finalRow + PalRasterWidth - 2,
                machine);
            BeginOcsHorizontalWindow();
        }

        (_completed, _rendering) = (_rendering, _completed);
        if (completedFieldLines < PalRasterHeight)
        {
            Array.Clear(
                _completed,
                completedFieldLines * PalRasterWidth * _outputScale,
                (PalRasterHeight - completedFieldLines) * PalRasterWidth * _outputScale);
        }
        _spriteOutputEnableLine = -1;
        _renderCursorInitialized = false;
        NextCycle = _active
            ? boundaryCycle + LightweightClock.CpuCyclesPerColorClock
            : long.MaxValue;
    }

    internal void DiscardUnsynchronizedField(long cycle, LightweightA500Machine machine)
    {
        // A fixed PAL framebuffer cannot describe a monitor losing sync.
        // Retain the last complete image and start afresh at the next VSYNC.
        ApplyPendingInputs(cycle, machine);
        Array.Clear(_rendering);
        _renderLineVerticallyInWindow = false;
        _spriteOutputEnableLine = -1;
        _renderCursorInitialized = false;
        NextCycle = _active ? cycle + LightweightClock.CpuCyclesPerColorClock : long.MaxValue;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void ApplyPendingInputs(long cycle, LightweightA500Machine machine)
    {
        if (_pendingControlCycle <= cycle || _pendingDataCycle <= cycle)
            ApplyDueInputs(cycle, machine);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private void ApplyDueInputs(
        long cycle,
        LightweightA500Machine machine)
    {
        var refreshRenderLine = false;
        if (_pendingControlCycle <= cycle)
        {
            switch (_pendingControlOffset)
            {
                case LightweightRegisters.Bplcon0:
                    _effectiveBplcon0 = _pendingControlValue;
                    var ecsSuperHires = !_aga && IsEcsSuperHires;
                    UpdateEffectiveScrolls();
                    _effectivePlaneCount = GetDecodePlaneCount(_effectiveBplcon0);
                    UpdateLowResColorMode();
                    machine.SetCollisionMode(!ecsSuperHires && (_effectiveBplcon0 & 0x0400) != 0, _effectivePlaneCount != 0);
                    // OCS stops reloading disabled planes. Bits already in the
                    // shifters continue through the existing pixel lanes.
                    if (_ecsDisplay || _effectivePlaneCount != 0)
                        _effectivePlaneMask = (1 << _effectivePlaneCount) - 1;
                    _effectivePlanePairMask = _effectivePlaneMask | (_effectivePlaneMask << 6);
                    UpdateUnsupportedMode();
                    if (_aga) machine.ConfigureAgaSprites(_effectiveBplcon0, _ecsBplcon3, _agaBplcon4, _agaFmode);
                    if (_ecsDisplay && !_aga) machine.SetSpriteSuperHires(ecsSuperHires);
                    refreshRenderLine = true;
                    break;
                case LightweightRegisters.Bplcon1:
                    _effectiveBplcon1 = _pendingControlValue;
                    UpdateEffectiveScrolls();
                    break;
                case LightweightRegisters.Clxcon:
                    machine.SetCollisionControl(_pendingControlValue);
                    break;
                case LightweightRegisters.Bplcon2:
                    var agaPriorityChanged = _aga && ((_ecsBplcon2 ^ _pendingControlValue) & 0x7F) != 0;
                    if (_ecsDisplay) _ecsBplcon2 = _pendingControlValue;
                    if ((_effectiveBplcon2 & 0x7F) != (_pendingControlValue & 0x7F))
                    {
                        _effectiveBplcon2 = _pendingControlValue;
                        UpdateDualPlayfieldPixels();
                        UpdateLowResColorMode();
                    }
                    if (agaPriorityChanged) UpdateAgaDualPixels();
                    _effectiveSpritePlayfieldPlacement = Math.Min(
                        (_pendingControlValue >> 3) & 7,
                        4);
                    if (_aga) CheckAgaMode();
                    if ((_effectiveBplcon0 & 0x0400) != 0) UpdateUnsupportedMode();
                    break;
                case LightweightRegisters.Diwstrt:
                    _effectiveDiwStart = _pendingControlValue;
                    _ecsDiwHighValid = false;
                    UpdateWindowBounds();
                    if (!_ecsDisplay)
                    {
                        RefreshOcsHorizontalWindow();
                        CompareOcsVerticalWindow(machine.FieldLines);
                    }
                    break;
                case LightweightRegisters.Diwstop:
                    _effectiveDiwStop = _pendingControlValue;
                    _ecsDiwHighValid = false;
                    UpdateWindowBounds();
                    if (!_ecsDisplay)
                    {
                        RefreshOcsHorizontalWindow();
                        CompareOcsVerticalWindow(machine.FieldLines);
                    }
                    break;
                case LightweightRegisters.Diwhigh:
                    _ecsDiwHigh = _pendingControlValue;
                    _ecsDiwHighValid = true;
                    UpdateWindowBounds();
                    refreshRenderLine = true;
                    break;
                case LightweightRegisters.Bplcon3:
                    var agaOffsetChanged = _aga && ((_ecsBplcon3 ^ _pendingControlValue) & 0x1C00) != 0;
                    _ecsBplcon3 = _pendingControlValue;
                    if (agaOffsetChanged) UpdateAgaDualPixels();
                    if (_aga)
                    {
                        CheckAgaMode();
                        machine.ConfigureAgaSprites(_effectiveBplcon0, _ecsBplcon3, _agaBplcon4, _agaFmode);
                    }
                    break;
                case LightweightRegisters.Bplcon4:
                    _agaBplcon4 = _pendingControlValue;
                    if (_aga) machine.ConfigureAgaSprites(_effectiveBplcon0, _ecsBplcon3, _agaBplcon4, _agaFmode);
                    if (_aga) CheckAgaMode();
                    break;
                case LightweightRegisters.Fmode:
                    _agaFmode = _pendingControlValue;
                    machine.ConfigureAgaSprites(_effectiveBplcon0, _ecsBplcon3, _agaBplcon4, _agaFmode);
                    CheckAgaMode();
                    break;
                case LightweightRegisters.Clxcon2:
                    machine.SetAgaCollisionControl(_pendingControlValue);
                    break;
            }
            _pendingControlCycle = long.MaxValue;
        }

        if (_pendingDataCycle <= cycle)
        {
            var plane = _pendingDataPlane;
            if (_aga) ApplyAgaData(machine);
            else
            {
                _dataLatches[plane] = _pendingDataValue;
                if (plane == 0)
                {
                    _intermediate[0] = _dataLatches[0];
                    _intermediate[1] = _dataLatches[1];
                    _intermediate[2] = _dataLatches[2];
                    _intermediate[3] = _dataLatches[3];
                    _intermediate[4] = _dataLatches[4];
                    _intermediate[5] = _dataLatches[5];
                    _pendingReloadParity = 3;
                    _spriteOutputEnableLine = machine.BeamLine;
                    refreshRenderLine = true;
                }
            }
            _pendingDataCycle = long.MaxValue;
        }

        if (refreshRenderLine && _renderCursorInitialized)
        {
            UpdateRenderLineState();
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void RenderPriorPhysicalCck<TPath>(LightweightA500Machine machine)
        where TPath : struct, ILightweightExecutionPath
    {
        if (TPath.EnhancedDisplay)
        {
            RenderEcsPriorCck<TPath>(machine);
            return;
        }
        if (!_renderCursorInitialized)
        {
            var currentHorizontal = machine.BeamColorClock;
            var previousHorizontal = currentHorizontal == 0
                ? (LightweightClock.CpuCyclesPerLine /
                    LightweightClock.CpuCyclesPerColorClock) - 1
                : currentHorizontal - 1;
            _renderLine = currentHorizontal <= 1
                ? machine.BeamLine - 1
                : machine.BeamLine;
            _renderX = previousHorizontal == 0
                ? PalRasterWidth - 2
                : (previousHorizontal - 1) * 2;
            _renderIndex = (_renderLine * PalRasterWidth) + _renderX;
            _renderCursorInitialized = true;
            UpdateRenderLineState();
        }

        if ((uint)_renderLine < PalRasterHeight)
        {
            RenderPixelPair(
                _renderLine,
                _renderX,
                _renderIndex,
                machine);
        }

        _renderX += 2;
        _renderIndex += 2;
        if (_renderX == PalRasterWidth)
        {
            _renderX = 0;
            // CompleteFrame has already advanced the window past the old field.
            if (++_renderLine > 0) BeginOcsHorizontalWindow();
            CompareOcsVerticalWindow(machine.FieldLines);
            UpdateRenderLineState();
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void RenderPixelPair(
        int line, int x, int index, LightweightA500Machine machine)
    {
        if (_outputScale == 1)
        {
            RenderLowResPair(line, x, index, machine);
            return;
        }
        index *= 2;
        if ((_effectiveBplcon0 & 0x8000) != 0)
        {
            RenderHiresCck(line, x, index, machine);
            return;
        }
        RenderLowResPair(line, x, index, machine, wide: true);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private void RenderHiresCck(int line, int x, int index, LightweightA500Machine machine)
    {
        // No device input occurs between these samples within one CCK.
        // Shift even in blanking/borders, retaining pending reload phases.
        var firstPair = ShiftPlayfieldPair(x * 2);
        var secondPair = ShiftPlayfieldPair(x * 2 + 2);
        if (_renderLineVerticallyBlanked || IsOcsHorizontalBlank(x + 1))
        {
            if (!_renderLineVerticallyBlanked && x == OcsHorizontalBlankStart - 1)
                RenderHiresBoundaryCck(line, x, index, firstPair, secondPair, machine);
            else
                FillHiresCck(index, unchecked((int)0xFF000000));
            return;
        }
        if (!_renderLineVerticallyInWindow || x + 1 < _horizontalWindowStart || x >= _horizontalWindowStop)
        {
            FillHiresCck(index, Palette[0]);
            return;
        }
        if (x >= _horizontalWindowStart && x + 1 < _horizontalWindowStop)
        {
            if (machine.TryAdvanceTransparentHiresSpriteCck(line, x))
            {
                var first = firstPair >> 6;
                var second = firstPair & 63;
                var third = secondPair >> 6;
                var fourth = secondPair & 63;
                if ((_effectiveBplcon0 & 0x0400) != 0)
                {
                    var fields = _dualPlayfieldPixels;
                    first = fields[first] & 15;
                    second = fields[second] & 15;
                    third = fields[third] & 15;
                    fourth = fields[fourth] & 15;
                }
                var palette = Palette;
                ref var destination = ref _rendering[index];
                Vector128.Create(palette[first], palette[second], palette[third], palette[fourth])
                    .StoreUnsafe(ref destination);
                return;
            }

            // No control input occurs between these pairs. Sprite comparison,
            // collision observation and shifting still run at both positions.
            if ((_effectiveBplcon0 & 0x0400) != 0)
            {
                RenderDualHiresVisiblePair(line, x, index, firstPair, machine);
                RenderDualHiresVisiblePair(line, x + 1, index + 2, secondPair, machine);
            }
            else
            {
                RenderSingleHiresVisiblePair(line, x, index, firstPair, machine);
                RenderSingleHiresVisiblePair(line, x + 1, index + 2, secondPair, machine);
            }
            return;
        }
        RenderHiresBoundaryCck(line, x, index, firstPair, secondPair, machine);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void FillHiresCck(int index, int color)
    {
        ref var destination = ref _rendering[index];
        Vector128.Create(color).StoreUnsafe(ref destination);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void RenderHiresVisiblePair(int line, int x, int index, int pair,
        LightweightA500Machine machine)
    {
        if ((_effectiveBplcon0 & 0x0400) != 0)
        {
            RenderDualHiresVisiblePair(line, x, index, pair, machine);
            return;
        }
        RenderSingleHiresVisiblePair(line, x, index, pair, machine);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void RenderSingleHiresVisiblePair(int line, int x, int index, int pair,
        LightweightA500Machine machine)
    {
        var first = pair >> 6;
        var second = pair & 0x3F;
        machine.ComposeHiresSpriteColorIndexes(line, x, first, second,
            _effectiveSpritePlayfieldPlacement, out var sprite1, out var sprite2);
        if (_renderLineSpriteOutputEnabled)
        {
            if (sprite1 >= 0) first = sprite1;
            if (sprite2 >= 0) second = sprite2;
        }
        var palette = Palette;
        _rendering[index] = palette[first];
        _rendering[index + 1] = palette[second];
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private void RenderHiresBoundaryCck(int line, int x, int index, int firstPair,
        int secondPair, LightweightA500Machine machine)
    {
        for (var pixel = 0; pixel < 2; pixel++)
        {
            var lowX = x + pixel;
            var destination = index + pixel * 2;
            var blanked = IsOcsHorizontalBlank(lowX);
            if (!blanked && _renderLineVerticallyInWindow &&
                lowX >= _horizontalWindowStart && lowX < _horizontalWindowStop)
                RenderHiresVisiblePair(line, lowX, destination,
                    pixel == 0 ? firstPair : secondPair, machine);
            else
            {
                var color = blanked ? unchecked((int)0xFF000000) : Palette[0];
                _rendering[destination] = color;
                _rendering[destination + 1] = color;
            }
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    // Both sprite outputs are assigned on every returning compositor path.
    // There is no stackalloc or unchecked initialization in this scope.
    [SkipLocalsInit]
    private void RenderLowResPair(
        int line,
        int x,
        int index,
        LightweightA500Machine machine,
        bool wide = false)
    {
        var playfieldPair = ShiftPlayfieldPair(x);
        if (_lowResColorMode != LowResColorMode.Normal)
        {
            RenderSpecialLowResPair(line, x, index, playfieldPair, machine, wide);
            return;
        }
        RenderSingleLowResPair(line, x, index, playfieldPair, machine, wide, planeFiveColor: false);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void RenderSingleLowResPair(int line, int x, int index, int playfieldPair,
        LightweightA500Machine machine, bool wide, bool planeFiveColor)
    {
        var firstPlayfield = playfieldPair >> 6;
        var secondPlayfield = playfieldPair & 0x3F;

        if (_renderLineVerticallyBlanked || IsOcsHorizontalBlank(x + 1))
        {
            if (!_renderLineVerticallyBlanked && x == OcsHorizontalBlankStart - 1)
                RenderWindowBoundaryPair(line, x, index, firstPlayfield, secondPlayfield,
                    machine, wide, planeFiveColor);
            else
                WriteLowResPair(index, unchecked((int)0xFF000000), unchecked((int)0xFF000000), wide);
            return;
        }

        if (!_renderLineVerticallyInWindow ||
            x + 1 < _horizontalWindowStart ||
            x >= _horizontalWindowStop)
        {
            var border = Palette[0];
            WriteLowResPair(index, border, border, wide);
            return;
        }

        if (x >= _horizontalWindowStart && x + 1 < _horizontalWindowStop)
        {
            machine.ComposeSpriteColorIndexes(
                line,
                x,
                firstPlayfield,
                secondPlayfield,
                _effectiveSpritePlayfieldPlacement,
                out var firstSprite,
                out var secondSprite);
            if (planeFiveColor)
            {
                firstPlayfield = SelectPlaneFiveColor(firstPlayfield);
                secondPlayfield = SelectPlaneFiveColor(secondPlayfield);
            }
            if (_renderLineSpriteOutputEnabled && firstSprite >= 0)
            {
                firstPlayfield = firstSprite;
            }
            if (_renderLineSpriteOutputEnabled && secondSprite >= 0)
            {
                secondPlayfield = secondSprite;
            }

            var palette = Palette;
            WriteLowResPair(index, palette[firstPlayfield], palette[secondPlayfield], wide);
            return;
        }

        RenderWindowBoundaryPair(
            line,
            x,
            index,
            firstPlayfield,
            secondPlayfield,
            machine,
            wide,
            planeFiveColor);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private void RenderSpecialLowResPair(int line, int x, int index, int pair,
        LightweightA500Machine machine, bool wide)
    {
        if (_lowResColorMode == LowResColorMode.PlaneFiveColor)
        {
            RenderSingleLowResPair(line, x, index, pair, machine, wide, planeFiveColor: true);
            return;
        }
        if ((_effectiveBplcon0 & 0x0800) == 0)
        {
            var first = RenderDualLowResPixel(line, x, pair >> 6, machine);
            var second = RenderDualLowResPixel(line, x + 1, pair & 63, machine);
            WriteLowResPair(index, first, second, wide);
            return;
        }
        // HAM still updates its held color in physical pixel order; sprite
        // overlays never feed that hold register.
        var hamFirst = RenderHamPixel(line, x, pair >> 6, machine);
        var hamSecond = RenderHamPixel(line, x + 1, pair & 63, machine);
        WriteLowResPair(index, hamFirst, hamSecond, wide);
    }

    private int RenderDualLowResPixel(int line, int x, int code, LightweightA500Machine machine)
    {
        if (_renderLineVerticallyBlanked || IsOcsHorizontalBlank(x))
            return unchecked((int)0xFF000000);
        if (!_renderLineVerticallyInWindow || x < _horizontalWindowStart || x >= _horizontalWindowStop)
            return Palette[0];
        var pixel = _dualPlayfieldPixels[code];
        var sprite = machine.ComposeSpriteColorIndex(line, x, 1, pixel >> 4, code);
        return Palette[_renderLineSpriteOutputEnabled && sprite >= 0 ? sprite : pixel & 15];
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private void RenderDualHiresVisiblePair(int line, int x, int index, int pair,
        LightweightA500Machine machine)
    {
        var first = _dualPlayfieldPixels[pair >> 6];
        var second = _dualPlayfieldPixels[pair & 63];
        machine.ComposeDualHiresSpriteColorIndexes(line, x, first >> 4, second >> 4, pair >> 6, pair & 63,
            out var sprite1, out var sprite2);
        var palette = Palette;
        _rendering[index] = palette[_renderLineSpriteOutputEnabled && sprite1 >= 0 ? sprite1 : first & 15];
        _rendering[index + 1] = palette[_renderLineSpriteOutputEnabled && sprite2 >= 0 ? sprite2 : second & 15];
    }

    private void UpdateDualPlayfieldPixels()
    {
        var priority1 = _effectiveBplcon2 & 7;
        var priority2 = (_effectiveBplcon2 >> 3) & 7;
        var placement1 = Math.Min(priority1, 4);
        var placement2 = Math.Min(priority2, 4);
        var pf2First = (_effectiveBplcon2 & 0x40) != 0;
        for (var code = 0; code < 64; code++)
        {
            var pf1 = (code & 1) | ((code >> 1) & 2) | ((code >> 2) & 4);
            var pf2 = ((code >> 1) & 1) | ((code >> 2) & 2) | ((code >> 3) & 4);
            var select2 = pf2 != 0 && (pf2First || pf1 == 0);
            var color = select2 ? 8 + pf2 : pf1;
            // Invalid priorities blank the selected field's colour, without
            // making its underlying pixels transparent to the other field.
            if ((select2 ? priority2 : priority1) >= 5) color = 0;
            // HRM ch.7: even an obscured opaque playfield can mask a sprite.
            var placement = Math.Min(pf1 != 0 ? placement1 : 4, pf2 != 0 ? placement2 : 4);
            _dualPlayfieldPixels[code] = (byte)(color | (placement << 4));
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private int RenderHamPixel(int line, int x, int code, LightweightA500Machine machine)
    {
        if (_renderLineVerticallyBlanked || IsOcsHorizontalBlank(x))
        {
            _hamColor = Palette[0];
            return unchecked((int)0xFF000000);
        }
        if (!_renderLineVerticallyInWindow ||
            x < _horizontalWindowStart || x >= _horizontalWindowStop)
            return _hamColor = Palette[0];

        // HRM: plane 6/5 = 00 palette, 01 blue, 10 red, 11 green.
        var dual = (_effectiveBplcon0 & 0x0400) != 0;
        var dualPixel = _dualPlayfieldPixels[code];
        var paletteIndex = dual ? dualPixel & 15 : code & 15;
        var component = paletteIndex * 17;
        var color = (code >> 4) switch
        {
            0 => Palette[paletteIndex],
            1 => (_hamColor & ~0xFF) | component,
            2 => (_hamColor & ~0xFF0000) | (component << 16),
            _ => (_hamColor & ~0xFF00) | (component << 8)
        };
        _hamColor = color;
        var sprite = dual
            ? machine.ComposeSpriteColorIndex(line, x, 1, dualPixel >> 4, code)
            : machine.ComposeSpriteColorIndex(line, x, code, _effectiveSpritePlayfieldPlacement);
        return _renderLineSpriteOutputEnabled && sprite >= 0 ? Palette[sprite] : color;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void WriteLowResPair(int index, int first, int second, bool wide)
    {
        // The caller reserves one physical CCK: two narrow or four wide pixels.
        // Both call sites pass a constant width, so the hot paths specialize.
        ref var destination = ref _rendering[index];
        if (wide)
        {
            var colors = Vector128.CreateScalar(first).WithElement(1, second);
            Vector128.Shuffle(colors, Vector128.Create(0, 0, 1, 1)).StoreUnsafe(ref destination);
        }
        else
        {
            destination = first;
            Unsafe.Add(ref destination, 1) = second;
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private void RenderWindowBoundaryPair(
        int line,
        int x,
        int index,
        int firstPlayfield,
        int secondPlayfield,
        LightweightA500Machine machine,
        bool wide,
        bool planeFiveColor)
    {
        var secondX = x + 1;
        var firstBlanked = IsOcsHorizontalBlank(x);
        var secondBlanked = IsOcsHorizontalBlank(secondX);
        var firstInWindow = _renderLineVerticallyInWindow &&
            x >= _horizontalWindowStart && x < _horizontalWindowStop;
        var secondInWindow = _renderLineVerticallyInWindow &&
            secondX >= _horizontalWindowStart && secondX < _horizontalWindowStop;
        var firstOutput = firstInWindow ? firstPlayfield : 0;
        var secondOutput = secondInWindow ? secondPlayfield : 0;
        if (planeFiveColor)
        {
            firstOutput = SelectPlaneFiveColor(firstOutput);
            secondOutput = SelectPlaneFiveColor(secondOutput);
        }
        var firstSpriteEligible = !firstBlanked && firstInWindow;
        var secondSpriteEligible = !secondBlanked && secondInWindow;
        var spriteOutputEnabled = _renderLineSpriteOutputEnabled;

        if (firstSpriteEligible && secondSpriteEligible)
        {
            machine.ComposeSpriteColorIndexes(
                line,
                x,
                firstPlayfield,
                secondPlayfield,
                _effectiveSpritePlayfieldPlacement,
                out var firstSprite,
                out var secondSprite);
            if (spriteOutputEnabled && firstSprite >= 0)
            {
                firstOutput = firstSprite;
            }
            if (spriteOutputEnabled && secondSprite >= 0)
            {
                secondOutput = secondSprite;
            }
        }
        else
        {
            if (firstSpriteEligible)
            {
                var sprite = machine.ComposeSpriteColorIndex(
                    line,
                    x,
                    firstPlayfield,
                    _effectiveSpritePlayfieldPlacement);
                if (spriteOutputEnabled && sprite >= 0)
                {
                    firstOutput = sprite;
                }
            }
            if (secondSpriteEligible)
            {
                var sprite = machine.ComposeSpriteColorIndex(
                    line,
                    secondX,
                    secondPlayfield,
                    _effectiveSpritePlayfieldPlacement);
                if (spriteOutputEnabled && sprite >= 0)
                {
                    secondOutput = sprite;
                }
            }
        }

        var palette = Palette;
        WriteLowResPair(index,
            firstBlanked ? unchecked((int)0xFF000000) : palette[firstOutput],
            secondBlanked ? unchecked((int)0xFF000000) : palette[secondOutput], wide);
    }

    // The first samples of an Agnus line precede Denise's horizontal blank.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool IsOcsHorizontalBlank(int x)
        => (uint)(x - OcsHorizontalBlankStart) < OcsHorizontalBlankStop - OcsHorizontalBlankStart;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void UpdateRenderLineState()
    {
        var line = _renderLine;
        _renderLineVerticallyBlanked =
            line < VisibleRasterYStart || line >= VisibleRasterYStop;
        _renderLineSpriteOutputEnabled = IsSpriteOutputEnabled(line);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void CompareOcsVerticalWindow(int fieldLines)
    {
        // The render cursor trails Agnus, including the last pixels of a line.
        _renderLineVerticallyInWindow = _renderLine < fieldLines - 1 &&
            LightweightDisplayWindow.CompareVertical(
                _renderLine, _verticalWindowStart, _verticalWindowStop, _renderLineVerticallyInWindow);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private int ShiftPlayfieldPair(int x)
    {
        if (_pendingReloadParity != 0)
        {
            return ShiftPlayfieldPairWithReload(x);
        }

        var pixels = (int)(_pixelShiftersHigh >> 20);
        _pixelShiftersHigh = (_pixelShiftersHigh << 12) | (uint)(_pixelShiftersLow >> 52);
        _pixelShiftersLow <<= 12;
        // Retain the shifter's adjacent six-bit lanes: first pixel above second.
        // This avoids repacking to bytes only for the renderer to unpack them.
        return pixels & _effectivePlanePairMask;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private int ShiftPlayfieldPairWithReload(int x)
    {
        var first = ShiftPlayfieldPixel(x);
        var second = ShiftPlayfieldPixel(x + 1);
        return (first << 6) | second;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private int ShiftPlayfieldPixel(int x)
    {
        var colorIndex = (int)(_pixelShiftersHigh >> 26) & _effectivePlaneMask;
        _pixelShiftersHigh = (_pixelShiftersHigh << 6) | (uint)(_pixelShiftersLow >> 58);
        _pixelShiftersLow <<= 6;

        var pendingReload = _pendingReloadParity;
        if (pendingReload != 0)
        {
            var scrolls = _effectiveScrolls;
            var position = x & 15;
            if ((pendingReload & 1) != 0 && position == (scrolls & 15))
            {
                if (_effectivePlaneCount > 0)
                {
                    ReloadPlane(0, _intermediate[0]);
                }
                if (_effectivePlaneCount > 2)
                {
                    ReloadPlane(2, _intermediate[2]);
                }
                if (_effectivePlaneCount > 4)
                {
                    ReloadPlane(4, _intermediate[4]);
                }
                pendingReload &= ~1;
            }
            if ((pendingReload & 2) != 0 && position == ((scrolls >> 4) & 15))
            {
                if (_effectivePlaneCount > 1)
                {
                    ReloadPlane(1, _intermediate[1]);
                }
                if (_effectivePlaneCount > 3)
                {
                    ReloadPlane(3, _intermediate[3]);
                }
                if (_effectivePlaneCount > 5)
                {
                    ReloadPlane(5, _intermediate[5]);
                }
                pendingReload &= ~2;
            }
            _pendingReloadParity = pendingReload;
        }

        return colorIndex;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void ReloadPlane(int plane, ushort word)
    {
        // Plane is constant at every call site. Deposit at reload time instead
        // of gathering six separate lane bits on every output pixel.
        var lowMask = PlaneZeroLowMask << plane;
        var highMask = plane == 0 ? PlaneZeroHighMask :
            (PlaneZeroHighMask << plane) | (uint)(PlaneZeroLowMask >> (64 - plane));
        ulong low;
        uint high;
        if (Bmi2.X64.IsSupported)
        {
            low = Bmi2.X64.ParallelBitDeposit(word, lowMask);
            high = Bmi2.ParallelBitDeposit((uint)word >> (plane < 4 ? 11 : 10), highMask);
        }
        else
        {
            low = SpreadPlaneBits(word) << plane;
            high = (uint)(SpreadPlaneBits((uint)word >> (plane < 4 ? 11 : 10)) <<
                (plane < 4 ? plane + 2 : plane - 4));
        }
        _pixelShiftersLow = (_pixelShiftersLow & ~lowMask) | low;
        _pixelShiftersHigh = (_pixelShiftersHigh & ~highMask) | high;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static ulong SpreadPlaneBits(uint word)
    {
        ulong result = 0;
        for (var bit = 0; bit < 11; bit++)
            result |= (ulong)((word >> bit) & 1) << (bit * 6);
        return result;
    }

    // Decode only when a control becomes effective. Accepted data still sets
    // reload parity/width independently; a later FMODE never rewrites it.
    private void UpdateEffectiveScrolls()
    {
        var scrolls = (int)_effectiveBplcon1;
        if (_aga) UpdateAgaReloadDelays();
        if (_ecsDenise && (_effectiveBplcon0 & 0x8040) == 0x40)
            scrolls = ((scrolls & 0x33) << 2) | 0x33;
        else if ((_effectiveBplcon0 & 0x8000) != 0)
            scrolls = ((scrolls & 0x77) << 1) | 0x11;
        _effectiveScrolls = scrolls;
    }

    private void UpdateLowResColorMode()
    {
        if ((_effectiveBplcon0 & 0x0C00) != 0)
            _lowResColorMode = LowResColorMode.HamOrDual;
        else if (!_aga && _effectivePlaneCount >= 5 && (_effectiveBplcon2 & 0x0038) >= 0x0028)
            _lowResColorMode = LowResColorMode.PlaneFiveColor;
        else
            _lowResColorMode = LowResColorMode.Normal;
    }

    // OCS/ECS invalid PF2 priority makes plane five select COLOR16 by itself.
    // The raw bitplane code still drives sprite opacity and collision detection.
    private static int SelectPlaneFiveColor(int code) => (code & 16) != 0 ? 16 : code;

    private void UpdateWindowBounds()
    {
        if (_ecsDisplay)
        {
            var window = LightweightDisplayWindow.Decode(_effectiveDiwStart, _effectiveDiwStop,
                (ushort)(_ecsDiwHigh & 0x2727), _ecsDenise && _ecsDiwHighValid);
            _horizontalWindowStart = window.HorizontalStart;
            _horizontalWindowStop = window.HorizontalStop;
            _verticalWindowStart = window.VerticalStart;
            _verticalWindowStop = window.VerticalStop;
            return;
        }
        _verticalWindowStart = _effectiveDiwStart >> 8;
        _verticalWindowStop = LightweightDisplayWindow.DecodeOcsVerticalStop(_effectiveDiwStop);
    }

    // Denise compares $1C6 and $1C7 before rollover, beyond the output buffer.
    private void BeginOcsHorizontalWindow()
        => ResolveOcsHorizontalWindow(0, _horizontalWindowStart < PalRasterWidth &&
            _horizontalWindowStop > OcsDeniseLastHorizontalCount);

    private void RefreshOcsHorizontalWindow()
    {
        var previousX = _renderX - 1;
        ResolveOcsHorizontalWindow(_renderX,
            previousX >= _horizontalWindowStart && previousX < _horizontalWindowStop);
    }

    private void ResolveOcsHorizontalWindow(int x, bool open)
    {
        // OCS HSTART is in the first half of the counter and HSTOP in the
        // second. The remaining open interval accounts for both comparisons
        // without checking the latch again at every pixel.
        var start = _effectiveDiwStart & 0xFF;
        var stop = (_effectiveDiwStop & 0xFF) + 0x100;
        _horizontalWindowStart = open ? -1 : start >= x ? start : PalRasterWidth;
        _horizontalWindowStop = stop >= x ? stop : int.MaxValue;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private bool IsSpriteOutputEnabled(int line)
    {
        var requestedPlanes = _aga ? _effectivePlaneCount : (_effectiveBplcon0 >> 12) & 7;
        return requestedPlanes == 0
            ? (_effectiveBplcon0 & 0x0200) == 0
            : _spriteOutputEnableLine == line;
    }

    private void UpdatePalette(int colorIndex, ushort encoded)
    {
        var palette = Palette;
        palette[colorIndex] = DecodePaletteColor(encoded);
        palette[colorIndex + 32] = DecodePaletteColor((encoded >> 1) & 0x0777);
        if (_ecsDisplay) _ecsColors[colorIndex] = encoded;
    }

    private static int DecodePaletteColor(int encoded)
    {
        var r = ((encoded >> 8) & 0x0F) * 17;
        var g = ((encoded >> 4) & 0x0F) * 17;
        var b = (encoded & 0x0F) * 17;
        return unchecked((int)(0xFF000000u |
            ((uint)r << 16) | ((uint)g << 8) | (uint)b));
    }

    private void UpdateUnsupportedMode()
    {
        if (_aga) CheckAgaMode();
        var hires = (_effectiveBplcon0 & 0x8000) != 0;
        var super = _ecsDenise && (_effectiveBplcon0 & 0x8040) == 0x40;
        var feature = super && _outputScale < 4 ? "ECS SuperHires output (select 1816 pixels)" : hires && _outputScale < 2
            ? "OCS hires output"
            : null;
        if (feature is not null)
        {
            UnsupportedActiveFeature = feature;
        }
    }

    private void ActivateAfter(long cycle)
    {
        if (!_active)
        {
            Array.Clear(_rendering);
            _active = true;
        }
        var next = LightweightBusArbiter.AlignToSlot(cycle + 1);
        NextCycle = Math.Min(NextCycle, next);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private int GetDecodePlaneCount(ushort bplcon0)
    {
        var count = (bplcon0 >> 12) & 7;
        if (_aga) return Math.Min(8, count | ((bplcon0 & 16) >> 1));
        if (_ecsDenise && (bplcon0 & 0x8040) == 0x40) return Math.Min(count, 2);
        if ((bplcon0 & 0x8000) != 0) return count <= 4 ? count : 0;
        return Math.Min(count, MaxPlanes);
    }
}
