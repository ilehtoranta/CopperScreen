using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using CopperMod.Amiga.Lightweight;

namespace CopperScreen;

/// <summary>Draws paused inspector data. Pointer positions and markers share the same raster transform.</summary>
internal sealed class CopperScreenDebugPlot : Control
{
    internal const string Overlay = "Copper over picture";
    internal const string Bus = "DMA map";
    internal const string Scope = "Paula waveforms";
    internal const string Colors = "Color swatches";
    internal static readonly string[] Views = [Overlay, Bus, Scope, Colors];
    internal static readonly Color[] Ink = new[] { "#55EACA", "#84AFFF", "#FFA469", "#D8A5FF", "#F8DA68", "#FF789D" }
        .Select(Color.Parse).ToArray();
    private static readonly IBrush[] BrushesByIndex = Ink.Select(c => new SolidColorBrush(c)).ToArray();
    private static readonly Pen Hair = new(new SolidColorBrush(Color.Parse("#BFFFFFFF")), 1);
    private static readonly Pen GridLine = new(new SolidColorBrush(Color.Parse("#364253")), 1);
    private static readonly Pen Outline = new(Brushes.Black, 1);
    private static readonly Pen Shadow = new(Brushes.Black, 2.5);
    private static readonly Pen Selection = new(Brushes.White, 1.5);
    private static readonly IBrush Backdrop = new SolidColorBrush(Color.Parse("#0B1017"));
    private CopperScreenDebugGraphics? _source;
    private WriteableBitmap? _bitmap;
    private string? _view;
    private int _selected;
    private int _zoom = 1;
    private Rect _crop = new(0, 0, 1, 1);
    private const int ClockAspect = 2;

    internal CopperScreenDebugPlot()
    {
        ClipToBounds = true;
        Focusable = true;
        RenderOptions.SetBitmapInterpolationMode(this, BitmapInterpolationMode.None);
        DetachedFromVisualTree += (_, _) => Show(null, null);
    }

    internal event Action? Changed;

    internal void Show(string? view, CopperScreenDebugGraphics? data)
    {
        if (view == _view && data == _source) return;
        _bitmap?.Dispose();
        _bitmap = null;
        _source = data;
        _view = view;
        _selected = view == Scope ? Math.Max(0, Count - 1) : 0;
        _zoom = 1;
        _crop = new(0, 0, 1, 1);
        if (data?.Field is { } field)
        {
            if (view == Overlay) _bitmap = MakeBitmap(field.Width, field.Height, field.Pixels);
            if (view == Bus) _bitmap = MakeBusMap(field);
        }
        Changed?.Invoke();
        InvalidateVisual();
    }

    private static WriteableBitmap MakeBitmap(int width, int height, int[] pixels)
    {
        var bitmap = new WriteableBitmap(new PixelSize(width, height), new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Opaque);
        using var buffer = bitmap.Lock();
        for (var y = 0; y < height; y++)
            Marshal.Copy(pixels, y * width, buffer.Address + y * buffer.RowBytes, width);
        return bitmap;
    }

    private static WriteableBitmap MakeBusMap(CopperScreenDebugField field)
    {
        var width = field.ClocksPerLine;
        var pixels = new int[width * field.Height];
        for (var y = 0; y < field.Height; y++)
        for (var x = 0; x < width; x++)
            pixels[y * width + x] = unchecked((int)((x % 32 == 0 || y % 32 == 0) ? 0xFF2C3948u : 0xFF111923u));
        foreach (var t in field.Transfers)
        {
            var beam = t.Beam;
            if ((uint)beam.ColorClock >= width || (uint)beam.Line >= field.Height) continue;
            pixels[beam.Line * width + beam.ColorClock] = unchecked((int)Ink[(int)t.Owner].ToUInt32());
        }
        return MakeBitmap(width, field.Height, pixels);
    }

    internal int Count => _view switch
    {
        Overlay => _source?.Field?.Copper.Length ?? 0,
        Bus => _source?.Field?.Transfers.Length ?? 0,
        Scope => _source?.Levels.Length ?? 0,
        Colors => _source?.Palette.Length ?? 0,
        _ => 0
    };

    internal string Caption => _view switch
    {
        Overlay or Bus when _source?.Field is { } f => $"Completed field {f.Number:N0}   ·   {f.ClocksPerLine} CCK × {f.Height} lines   ·   {_zoom}×",
        Scope when Count > 0 => $"{(Count - 1) * 64000.0 / _source!.Frequency:F2} ms   ·   64 cycles / sample",
        Colors => $"{Count} colors at pause",
        _ => "Trace"
    };

    internal string Detail()
    {
        if (Count == 0)
        {
            if (_source?.Recording != true) return "Choose Trace and then Frame to record hardware activity.";
            if (_source.Field == null || _view == Scope) return "Advance a frame to collect samples.";
            return _view == Bus ? "No recorded transfers in this field." : "No recorded Copper instructions in this field.";
        }
        var key = $"{_selected + 1:N0} / {Count:N0}   ";
        if (_view == Scope)
        {
            var p = _source!.Levels[_selected];
            return $"{key}Cycle {p.Cycle:N0}  AUD0 {p.Aud0,5}  AUD1 {p.Aud1,5}  AUD2 {p.Aud2,5}  AUD3 {p.Aud3,5}";
        }
        if (_view == Colors)
        {
            var color = Color.FromUInt32((uint)_source!.Palette[_selected] | 0xFF000000);
            return $"COLOR{_selected & 31:D2}   ·   bank {_selected / 32}   ·   index {_selected}   ·   #{color.R:X2}{color.G:X2}{color.B:X2}   ·   RGB {color.R}, {color.G}, {color.B}";
        }
        var field = _source!.Field!;
        var beam = BeamAt(_selected);
        key += $"V{beam.Line:D3}  H{beam.ColorClock:D3}   {beam.Cycle:N0}   ";
        if (_view == Overlay)
        {
            var e = field.Copper[_selected];
            var extra = e.Instruction.IsMove && !e.WroteRegister ? " (inhibited)" :
                PaletteEdge(e) is int x ? $"  x{x * field.PixelsPerClock}" : "";
            return key + e.Instruction + extra;
        }
        var t = field.Transfers[_selected];
        var channel = t.Channel >= 0 ? $" {t.Channel + 1}" : "";
        var address = t.Address is uint a ? $"   ${a:X6}" : "";
        return $"{key}{t.Owner}{channel}{address}" + (t.Bits != 0 ? $"   {t.Bits} bits   ${t.Data:X}" : "");
    }

    // The marker is the bus write. Video renders the prior physical CCK,
    // before DMA output. The next pair that can use a new palette value
    // starts one CCK to the left on this engine's framebuffer. At H=0 it
    // belongs to a previous line whose length can differ, so omit the tick.
    private static int? PaletteEdge(LightweightCopperExecution e) =>
        e.WroteRegister && (e.Instruction.First & 0x1fe) >= 0x180 &&
        (e.Instruction.First & 0x1fe) <= 0x1be && e.Beam.ColorClock > 0
            ? e.Beam.ColorClock - 1 : null;

    private LightweightBeamPosition BeamAt(int i) =>
        _view == Bus ? _source!.Field!.Transfers[i].Beam : _source!.Field!.Copper[i].Beam;

    private int Columns => Count == 32 ? 8 : 16;

    private Point Position(int i)
    {
        if (_view == Scope) return new((i + 0.5) / Count, .5);
        if (_view == Colors) return new((i % Columns + .5) / Columns, (i / Columns + .5) / (Count / Columns));
        var beam = BeamAt(i);
        var field = _source!.Field!;
        return new((beam.ColorClock + .5) / field.ClocksPerLine, (beam.Line + .5) / field.Height);
    }

    private Rect Area()
    {
        var box = new Rect(Bounds.Size);
        if (_view == Scope || _source == null) return box;
        double aspect;
        if (_view == Colors && Count != 0) aspect = Math.Clamp((double)Columns * Columns / Count, 1.5, 5);
        else if (_source.Field is { } field) aspect = (double)field.ClocksPerLine * ClockAspect / field.Height;
        else return box;
        var width = Math.Min(Bounds.Width, Bounds.Height * aspect);
        return new Rect((Bounds.Width - width) / 2, (Bounds.Height - width / aspect) / 2, width, width / aspect);
    }

    private Point InView(Rect box, int i)
    {
        var pos = Position(i);
        return new(box.X + (pos.X - _crop.X) * box.Width * _zoom, box.Y + (pos.Y - _crop.Y) * box.Height * _zoom);
    }

    internal void MoveBy(int direction) => Select(_selected + direction);

    private void Select(int index)
    {
        if (Count == 0) return;
        _selected = Math.Clamp(index, 0, Count - 1);
        if (!_crop.Contains(Position(_selected))) CenterSelection();
        Changed?.Invoke();
        InvalidateVisual();
    }

    private void CenterSelection()
    {
        var at = Position(_selected);
        var extent = 1.0 / _zoom;
        static double Start(double center, double length) => Math.Clamp(center - length / 2, 0, 1 - length);
        _crop = new(Start(at.X, extent), Start(at.Y, extent), extent, extent);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        switch (e.Key)
        {
            case Key.Left: MoveBy(-1); break;
            case Key.Right: MoveBy(1); break;
            case Key.Up: MoveBy(_view == Colors ? -Columns : -10); break;
            case Key.Down: MoveBy(_view == Colors ? Columns : 10); break;
            case Key.Home: Select(0); break;
            case Key.End: Select(Count - 1); break;
            default: return;
        }
        e.Handled = true;
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        Focus();
        SelectAt(e.GetPosition(this));
        e.Handled = true;
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) SelectAt(e.GetPosition(this));
    }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);
        if (_view is not (Overlay or Bus) || Count == 0 || e.Delta.Y == 0) return;
        var box = Area();
        var mouse = e.GetPosition(this);
        if (!box.Contains(mouse) || box.Width <= 0 || box.Height <= 0) return;
        // Hold the beam position below the pointer fixed through zoom changes.
        var next = Math.Clamp(e.Delta.Y > 0 ? _zoom * 2 : _zoom / 2, 1, 16);
        var size = 1.0 / next;
        var dx = (mouse.X - box.X) / box.Width * (_crop.Width - size);
        var dy = (mouse.Y - box.Y) / box.Height * (_crop.Height - size);
        _crop = new(Math.Clamp(_crop.X + dx, 0, 1 - size), Math.Clamp(_crop.Y + dy, 0, 1 - size), size, size);
        _zoom = next;
        e.Handled = true;
        Changed?.Invoke();
        InvalidateVisual();
    }

    internal void SelectAt(Point point)
    {
        var box = Area();
        if (Count == 0 || !box.Contains(point) || box.Width <= 0 || box.Height <= 0) return;
        var x = (point.X - box.X) / box.Width;
        var y = (point.Y - box.Y) / box.Height;
        if (_view == Scope) { Select((int)(x * Count)); return; }
        if (_view == Colors) { Select((int)(y * (Count / Columns)) * Columns + Math.Min(Columns - 1, (int)(x * Columns))); return; }
        var best = double.PositiveInfinity;
        var nearest = -1;
        for (var i = 0; i < Count; i++)
        {
            var p = InView(box, i);
            if (!box.Contains(p)) continue;
            var dx = p.X - point.X;
            var dy = p.Y - point.Y;
            var distance = dx * dx + dy * dy;
            if (distance < best) { nearest = i; best = distance; }
        }
        if (nearest >= 0) Select(nearest);
    }

    public override void Render(DrawingContext context)
    {
        base.Render(context);
        context.FillRectangle(Backdrop, new Rect(Bounds.Size));
        var box = Area();
        if (box.Width < 1 || box.Height < 1 || _source == null) return;
        using var clip = context.PushClip(box);
        if (_bitmap != null)
        {
            var size = _bitmap.Size;
            context.DrawImage(_bitmap, new Rect(_crop.X * size.Width, _crop.Y * size.Height,
                _crop.Width * size.Width, _crop.Height * size.Height), box);
        }
        if (Count == 0) return;
        switch (_view)
        {
            case Scope: RenderLevels(context, box); return;
            case Colors: RenderColors(context, box); return;
            case Overlay:
                foreach (var (i, e) in _source.Field!.Copper.Index())
                {
                    var p = InView(box, i);
                    if (!box.Contains(p)) continue;
                    var ink = BrushesByIndex[e.WroteRegister ? 0 : e.Instruction.IsMove ? 5 : 2];
                    context.DrawEllipse(ink, Outline, p, 2.5, 2.5);
                }
                break;
        }
        var center = InView(box, _selected);
        if (!box.Contains(center)) return;
        foreach (var pen in new[] { Shadow, Hair })
        {
            context.DrawLine(pen, new(box.Left, center.Y), new(box.Right, center.Y));
            context.DrawLine(pen, new(center.X, box.Top), new(center.X, box.Bottom));
            context.DrawEllipse(null, pen, center, 6, 6);
            if (_view == Overlay && _source.Field is { } field && PaletteEdge(field.Copper[_selected]) is int edge)
            {
                var x = box.X + ((double)edge / field.ClocksPerLine - _crop.X) * box.Width * _zoom;
                context.DrawLine(pen, new(x, center.Y - 9), new(x, center.Y + 9));
            }
        }
    }

    private void RenderColors(DrawingContext context, Rect box)
    {
        var width = box.Width / Columns;
        var height = box.Height / (Count / Columns);
        for (var i = 0; i < Count; i++)
        {
            var c = (uint)_source!.Palette[i] | 0xFF000000;
            var swatch = new Rect(box.X + i % Columns * width, box.Y + i / Columns * height, width, height).Deflate(1);
            context.FillRectangle(new SolidColorBrush(Color.FromUInt32(c)), swatch);
            if (i != _selected) continue;
            context.DrawRectangle(Shadow, swatch.Deflate(2));
            context.DrawRectangle(Selection, swatch.Deflate(1));
        }
    }

    private void RenderLevels(DrawingContext context, Rect box)
    {
        var height = box.Height / 4;
        for (var n = 1; n < 10; n++)
        {
            var x = box.Width * n / 10;
            context.DrawLine(GridLine, new(x, 0), new(x, box.Height));
        }
        for (var ch = 0; ch < 4; ch++)
        {
            var mid = (ch + .5) * height;
            context.DrawLine(GridLine, new(0, mid), new(box.Width, mid));
            var geometry = new StreamGeometry();
            using (var path = geometry.Open())
            {
                var y = mid;
                for (var i = 0; i < Count; i++)
                {
                    var x = i * box.Width / Count;
                    var level = _source!.Levels[i][ch];
                    var previous = y;
                    y = mid - level * height * .44 / 8192;
                    if (i == 0) path.BeginFigure(new(0, y), false);
                    else if (previous != y)
                    {
                        path.LineTo(new(x, previous));
                        path.LineTo(new(x, y));
                    }
                }
                path.LineTo(new(box.Width, y));
                path.EndFigure(false);
            }
            context.DrawGeometry(null, new Pen(BrushesByIndex[ch], 1.25), geometry);
        }
        var at = InView(box, _selected).X;
        context.DrawLine(Hair, new(at, 0), new(at, box.Height));
    }
}
