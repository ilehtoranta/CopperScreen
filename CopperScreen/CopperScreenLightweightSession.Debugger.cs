using System.Globalization;
using System.Text;
using Copper68k;
using CopperMod.Amiga.Lightweight;

namespace CopperScreen;

internal sealed partial class CopperScreenRuntime
{
    internal Task<CopperScreenCommandResult> DebugAsync(string command = "")
        => EnqueueAsync(session =>
        {
            if (session is not CopperScreenLightweightSession emulation)
                return new(false, "Start a Lightweight session to open the debugger.", CurrentState);
            var success = emulation.Debug(command, out var message, _recording == null ? null : RecordDebuggerField);
            _audio?.SetPaused(session.IsPaused);
            return new(success, message, CaptureState(0, _audio?.QueuedBufferCount ?? 0));
        });
}

internal sealed partial class CopperScreenLightweightSession
{
    private LightweightDebugger? _debugger;
    private CopperScreenDebugField? _lastTraceField;
    private uint? _disassemblyAddress, _memoryAddress, _copperAddress;
    private uint? _runToAddress;

    // A one-shot stop can share a target with a user breakpoint. Own only
    // the stop we inserted and remove it on any intervening pause or reset.
    private void CancelRunTo()
    {
        if (_runToAddress is not { } address) return;
        _debugger!.SetBreakpoint(address, false);
        _runToAddress = null;
    }

    internal bool Debug(string command, out string message, Action<CopperScreenLightweightSession>? recordField = null)
    {
        var words = command.ToLowerInvariant().Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        var op = words.Length == 0 ? "" : words[0];
        static uint Hex(string text)
        {
            var digits = text.StartsWith("0x") ? text[2..] : text.TrimStart('$');
            if (!uint.TryParse(digits, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var value))
                throw new FormatException("Enter a hexadecimal address or value.");
            return value;
        }
        uint InstructionAddress(string text)
        {
            var address = _machine.NormalizeCpuAddress(Hex(text));
            if ((address & 1) != 0) throw new FormatException("Instruction addresses must be even.");
            return address;
        }
        if (words.Length == 1 && op is "close" or "run")
        {
            if (op == "close") DetachDebugger();
            if (!_faulted) IsPaused = false;
            _audioAvailable = false;
            DebugSnapshot = null;
            message = _faulted ? StatusText : op == "run" && _debugger?.HasStops == true ?
                "Running with breakpoints" : "Running";
            return !_faulted;
        }
        if (_faulted && op is "step" or "over" or "out" or "frame" or "until")
        {
            message = "Reset the halted session before stepping.";
            return false;
        }
        var debugger = _debugger ??= _machine.OpenDebugger();
        CancelRunTo();
        IsPaused = true;
        _audioAvailable = false;
        message = "Paused";
        var success = true;
        LightweightDebugStop? executionStop = null;
        var registersEdited = false;
        try
        {
            if (words.Length > 1 && op is "step" or "over" or "out" or "frame" or "trace" or "pause" or "clear")
                throw new FormatException($"The {op} command takes no arguments.");
            switch (op)
            {
                case "": case "pause": break;
                case "step": case "over": case "out": case "frame":
                    var action = op switch { "step" => LightweightDebugCommand.StepInto,
                        "over" => LightweightDebugCommand.StepOver, "out" => LightweightDebugCommand.StepOut,
                        _ => LightweightDebugCommand.Frame };
                    _disassemblyAddress = null;
                    var field = _machine.IsLongField ? 0 : 1;
                    var stop = debugger.Run(action, PreparePendingDisks, () =>
                    {
                        CompleteField(Framebuffer, field);
                        field = _machine.IsLongField ? 0 : 1;
                        recordField?.Invoke(this);
                        _audioAvailable = false;
                    });
                    executionStop = stop;
                    message = stop == LightweightDebugStop.Limit ? "Instruction limit reached" : stop.ToString();
                    break;
                case "until" when words.Length == 2:
                    var target = InstructionAddress(words[1]);
                    if (!debugger.Breakpoints.Contains(target))
                    {
                        debugger.SetBreakpoint(target, true);
                        _runToAddress = target;
                    }
                    _disassemblyAddress = null;
                    message = $"Running to ${target:X8}";
                    IsPaused = false;
                    DebugSnapshot = null;
                    return true;
                case "break" when words.Length == 2:
                    var pc = InstructionAddress(words[1]);
                    var add = !debugger.Breakpoints.Contains(pc);
                    debugger.SetBreakpoint(pc, add);
                    message = add ? $"Breakpoint added at ${pc:X8}" : $"Breakpoint removed at ${pc:X8}";
                    break;
                case "watch" when words.Length is 3 or 4:
                    var kind = words[1] switch { "r" => LightweightWatchKind.Read, "w" => LightweightWatchKind.Write,
                        "rw" => LightweightWatchKind.Both, _ => throw new FormatException("Use watch r, watch w or watch rw.") };
                    var watch = new LightweightWatchpoint(_machine.NormalizeCpuAddress(Hex(words[2])), words.Length == 4 ? checked((int)Hex(words[3])) : 1, kind);
                    var list = debugger.Watchpoints.ToList();
                    if (list.Remove(watch)) message = "Watchpoint removed";
                    else { list.Add(watch); message = "Watchpoint added"; }
                    debugger.SetWatchpoints(list.ToArray());
                    break;
                case "clear":
                    foreach (var address in debugger.Breakpoints) debugger.SetBreakpoint(address, false);
                    debugger.SetWatchpoints([]);
                    message = "All breakpoints and watchpoints cleared";
                    break;
                case "d" when words.Length <= 2: _disassemblyAddress = words.Length == 2 ? InstructionAddress(words[1]) : null; break;
                case "m" when words.Length <= 2: _memoryAddress = words.Length == 2 ? _machine.NormalizeCpuAddress(Hex(words[1])) & ~1u : null; break;
                case "cop" when words.Length <= 2: _copperAddress = words.Length == 2 ? Hex(words[1]) : null; break;
                case "set" when words.Length == 3 && words[1].Length == 2 &&
                    words[1][0] is 'a' or 'd' && words[1][1] is >= '0' and <= '7':
                    var bank = words[1][0] == 'a' ? _machine.Cpu.A : _machine.Cpu.D;
                    bank[words[1][1] - '0'] = Hex(words[2]);
                    registersEdited = true;
                    message = "Register updated";
                    break;
                case "trace":
                    debugger.RecordTrace(debugger.Recording ? 0 : 8192, dmaCapacity: 131072);
                    _lastTraceField = null;
                    message = debugger.Recording ? "Tracing CPU, Copper, DMA and Paula. Choose Frame to inspect a completed field." : "Trace stopped and cleared";
                    break;
                default: throw new FormatException("Unknown command or missing arguments. See the Commands view.");
            }
        }
        catch (Exception ex) when (ex is FormatException or ArgumentException or OverflowException)
        {
            message = ex.Message;
            success = false;
        }
        PauseForDebugger(message, executionStop, registersEdited);
        return success;
    }

    private void DetachDebugger()
    {
        _runToAddress = null;
        _debugger?.Dispose();
        _debugger = null;
        _lastTraceField = null;
        _disassemblyAddress = _memoryAddress = _copperAddress = null;
        DebugSnapshot = null;
    }

    private void PauseForDebugger(string reason, LightweightDebugStop? executionStop = null, bool registersEdited = false)
    {
        CancelRunTo();
        IsPaused = true;
        _audioAvailable = false;
        var debugger = _debugger!;
        var beam = debugger.Beam;
        var state = _machine.Cpu;
        var advanced = _machine.CpuModel is not (M68kCpuModel.M68000 or M68kCpuModel.M68010);
        var fpu = _machine.CpuModel is M68kCpuModel.M68040 or M68kCpuModel.M68060;
        var a = fpu ? _machine.InspectAdvancedCpu() : default;
        var bank = debugger.StackBank(state.StatusRegister);
        var cpu = new CopperScreenDebugCpuSnapshot(state.ProgramCounter, state.LastInstructionProgramCounter,
            state.LastOpcode, state.StatusRegister, bank == 0 ? state.A[7] : state.UserStackPointer,
            bank == M68kCpuState.Supervisor ? state.A[7] : state.SupervisorStackPointer, state.Cycles,
            state.Halted, state.Stopped, state.D.ToArray(), state.A.ToArray(), advanced, state.NativeCycles, state.VectorBaseRegister,
            state.SourceFunctionCode, state.DestinationFunctionCode, state.CacheControlRegister, state.CacheAddressRegister,
            bank == 0x3000 ? state.A[7] : state.MasterStackPointer, fpu, a.Fpcr, a.Fpsr, a.Fpiar, a.Tc, a.Srp, a.Urp, a.Itt0, a.Itt1, a.Dtt0, a.Dtt1, a.Status,
            _machine.CpuModel == M68kCpuModel.M68010);
        var drives = new CopperScreenDriveState[4];
        CaptureDriveStates(drives);
        var title = $"Field {beam.Field:N0}   ·   line {beam.Line}   ·   CCK {beam.ColorClock}   ·   cycle {beam.Cycle:N0}";
        if (debugger.Recording) title += "   ·   Trace on";
        if (debugger.LastBusHit is { } hit)
            title += $"   ·   ${hit.Pc:X8}  {hit.Kind} {hit.Bytes}B ${hit.Value:X} at ${hit.Address:X8}";
        var diagnostics = debugger.Breakpoints.Select(x => $"Break  ${x:X8}")
            .Concat(debugger.Watchpoints.Select(x => $"Watch  {x.Kind} ${x.Address:X8} +${x.Length:X}")).ToArray();
        var rows = new List<string>();
        var addresses = new List<uint>();
        var current = _machine.NormalizeCpuAddress(state.ProgramCounter);
        var pc = _disassemblyAddress ?? current;
        var breaks = debugger.Breakpoints;
        for (var i = 0; i < 32; i++)
        {
            var instruction = debugger.Disassemble(pc);
            addresses.Add(pc);
            rows.Add($"{(pc == current ? ">" : " ")}{(breaks.Contains(pc) ? "●" : " ")} {pc:X8}   {instruction?.ToString() ?? "— unmapped —"}");
            if (instruction == null) break;
            pc = _machine.NormalizeCpuAddress(unchecked(pc + (uint)instruction.Value.Length));
        }
        var stack = MemoryRows(debugger, state.A[7], 12, 4);
        var chip = debugger.InspectChipset();
        var panes = BuildInspector(debugger, chip, _memoryAddress ?? current & ~1u, _copperAddress);
        // Changing a view or breakpoint must not replace the cause of the existing stop.
        // Never reuse an earlier watch hit for a manual pause or an edited register.
        var stopContext = executionStop == null && !registersEdited ? DebugSnapshot?.StopContext : null;
        if (stopContext == null)
        {
            var nearby = new List<string>(6);
            var cursor = current;
            for (var i = 0; i < 6; i++)
            {
                var instruction = debugger.Disassemble(cursor);
                nearby.Add($"${cursor:X8}  {instruction?.ToString() ?? "- unmapped -"}");
                if (instruction == null) break;
                cursor = _machine.NormalizeCpuAddress(unchecked(cursor + (uint)instruction.Value.Length));
            }
            var access = executionStop == LightweightDebugStop.Watchpoint && debugger.LastBusHit is { } bus
                ? new CopperScreenDebugStopAccess(bus.Pc, bus.Address, bus.Bytes, bus.Kind) : null;
            stopContext = new(executionStop, registersEdited, beam, access, nearby.AsReadOnly());
        }
        if (chip.Cd32 is { } cd32) panes["CD32"] = FormatCd32(cd32);
        if (fpu) panes["FPU"] = string.Join(Environment.NewLine, a.FloatingRegisters.Select((value, i) => $"FP{i}  {value}"));
        DebugSnapshot = new(DateTimeOffset.Now, reason, title, ProfileName, _machine.CpuModel.ToString(), DiskName, DiskPath,
            _machine.CompletedFrames, cpu, drives, diagnostics, rows.ToArray(), stack)
        {
            Inspector = panes,
            StopContext = stopContext,
            InstructionAddresses = addresses.ToArray(),
            Graphics = new(chip.Palette, _machine.MotherboardClockHz, debugger.Recording,
                debugger.RecentPaula(), CaptureTraceField(debugger, beam.Field - 1))
        };
    }

    private CopperScreenDebugField? CaptureTraceField(LightweightDebugger debugger, long number)
    {
        if (!debugger.Recording || number < 0) return null;
        // A step can cross a field boundary. Only the completed buffer corresponds
        // to the preceding field. Reuse it for further single steps within this one.
        if (_lastTraceField?.Number != number)
            _lastTraceField = new(number, _machine.FramebufferWidth, _machine.FramebufferHeight,
                debugger.PixelsPerColorClock, _machine.Framebuffer.ToArray(),
                debugger.CopperInField(number), debugger.TransfersInField(number));
        return _lastTraceField;
    }

    private string[] MemoryRows(LightweightDebugger debugger, uint start, int count, int columns)
    {
        var records = new string[count];
        for (var row = 0; row < count; row++)
        {
            start = _machine.NormalizeCpuAddress(start);
            var bytes = new StringBuilder($"{start:X8}  ");
            var text = new StringBuilder();
            for (var i = 0; i < columns; i++, start = unchecked(start + 2))
            {
                var valid = debugger.TryPeekWord(start, out var word);
                bytes.Append(valid ? $"{word:X4} " : "---- ");
                for (var shift = 8; shift >= 0; shift -= 8)
                {
                    var c = (byte)(word >> shift);
                    text.Append(valid && c is >= 32 and < 127 ? (char)c : '.');
                }
            }
            records[row] = bytes.Append("  ").Append(text).ToString();
        }
        return records;
    }

    private static string FormatCd32(LightweightCd32View cd)
    {
        static int Pin(bool asserted) => asserted ? 1 : 0;
        static string Cycle(long next) => next == long.MaxValue ? "idle" : next.ToString();
        static string Pad(LightweightCd32PadView p) => p.Buttons is not { } buttons ? "no CD32 pad" :
            p.Serial ? $"serial    latch {p.Latched:X2}  bit {p.Bit}  clock {Pin(p.ClockHigh)}  live {buttons}" :
                $"parallel  live {buttons}";

        var text = new StringBuilder();
        var disc = cd.Tracks == 0 ? "No disc" : $"{cd.Tracks} {(cd.Tracks == 1 ? "track" : "tracks")}   {cd.Sectors} sectors";
        text.AppendLine($"Akiko   {disc}   LED {Pin(cd.Led)}   change {Pin(cd.MediaChange)}");
        text.AppendLine($"  IRQ {cd.Requests:X8}   mask {cd.Mask:X8}   control {cd.Control:X8}");
        text.AppendLine($"  Data {cd.Data:X6}   rings {cd.Rings:X6}   TX {cd.Tx:X2}/{cd.TxEnd:X2}   RX {cd.Rx:X2}/{cd.RxEnd:X2}");
        text.AppendLine($"  Command {cd.Command:X2} +{cd.Received}   reply {cd.Response:X2} +{cd.Reply}   next cycle {Cycle(cd.NextDriveCycle)}");
        var slot = cd.Slot < 0 ? "idle" : $"{cd.Slot} +{cd.Position}";
        var dataRate = cd.SectorRate == 0 ? "idle" : $"{cd.SectorRate} sectors/s";
        text.AppendLine($"  Data LBA {cd.Lba}   PBX {cd.Blocks:X4}   slot {slot}   {dataRate}");
        text.AppendLine($"  CD audio {(cd.Audio ? cd.Paused ? "paused" : "playing" : "idle")}   LBA {cd.AudioLba}").AppendLine();
        var e = cd.Eeprom;
        text.AppendLine($"24C08   {e.Phase}   address {e.Address:X3}   pins {e.Pins:X2}   direction {e.Direction:X2}");
        if (e.PendingBytes > 0)
            text.AppendLine($"  Pending bytes {e.PendingBytes}   ready cycle {Cycle(e.ReadyCycle)}");
        text.AppendLine($"Port 1  JOY0  {Pad(cd.Pad0)}");
        text.AppendLine($"Port 2  JOY1  {Pad(cd.Pad1)}").AppendLine();

        if (cd.Fmv is not { } f) return text.Append("FMV     No cartridge").ToString();
        var size = f.Width > 0 ? $"{f.Width} × {f.Height}" : "no picture";
        var pts = f.NextPts < 0 ? "—" : f.NextPts.ToString();
        text.AppendLine($"FMV     base {f.Address:X6}   control {f.Control:X4}   {f.State}");
        text.AppendLine($"CL450   {(f.Running ? "running" : "halted")}   {(f.Ntsc ? "NTSC" : "PAL")}   {size}   blank {Pin(f.Blanked)}");
        text.AppendLine($"  Picture {f.Picture}   SCR {f.Scr}   next PTS {pts}   (90 kHz)");
        text.AppendLine($"  Video {f.Bytes} bytes   FIFO {f.FifoWords}/{f.FifoCapacity} words   commands {f.Commands}/{f.CommandSlots}");
        text.AppendLine($"  IRQ {Pin(f.VideoIrq)}   status {f.Irq:X4}   mask {f.Mask:X4}   pending {f.Pending:X4}");
        text.AppendLine($"L64111  IRQ {Pin(f.AudioIrq)}   status 1 {f.AudioStatus1:X4}   status 2 {f.AudioStatus2:X4}");
        var rate = f.AudioRate == 0 ? "idle" : $"{f.AudioRate} Hz   {f.SamplesPerFrame} samples/frame";
        return text.Append($"  Audio {f.Channels}/{f.AudioCapacity} frames   {rate}").ToString();
    }

    private Dictionary<string, string> BuildInspector(LightweightDebugger debugger, LightweightChipsetView chip,
        uint address, uint? listAddress)
    {
        static string Position(LightweightBeamPosition b) => $"{b.Field,7}  {b.Line,3}:{b.ColorClock,3}  {b.Cycle,12}";
        static string FormatCia(string name, LightweightCiaView cia)
            => $"{name}  ICR {cia.Interrupts:X2}  mask {cia.Mask:X2}  TA {cia.TimerA:X4}  TB {cia.TimerB:X4}  TOD {cia.Tod:X6}" +
               $"\n       PRA {cia.PortA:X2}  DDRA {cia.DirectionA:X2}  PRB {cia.PortB:X2}  DDRB {cia.DirectionB:X2}";
        var display = new StringBuilder();
        display.AppendLine($"DMACON {chip.Read(2):X4}   INTENA {chip.Read(0x1c):X4}   INTREQ {chip.Read(0x1e):X4}   IPL {chip.Ipl}   DSKPT {chip.DiskPointer:X6}");
        display.AppendLine($"VPOSR {chip.Read(4):X4}   VHPOSR {chip.Read(6):X4}   ADKCON {chip.Read(0x10):X4}   DSKBYTR {chip.Read(0x1a):X4}   SERDATR {chip.Read(0x18):X4}");
        display.AppendLine($"JOY0DAT {chip.Read(0xa):X4}   JOY1DAT {chip.Read(0xc):X4}   POT0DAT {chip.Read(0x12):X4}   POT1DAT {chip.Read(0x14):X4}   POTGOR {chip.Read(0x16):X4}");
        display.AppendLine(FormatCia("CIA A", chip.CiaA));
        display.AppendLine(FormatCia("CIA B", chip.CiaB));
        if (chip.Gayle is { } gayle)
        {
            display.AppendLine($"Gayle  status {gayle.CardStatus:X2}  IRQ {gayle.InterruptRequest:X2}  mask {gayle.InterruptEnable:X2}  config {gayle.Configuration:X2}");
            if (gayle.Drive is { } ata)
            {
                display.AppendLine($"ATA master  {(ata.ReadOnly ? "protected" : "writable")}  command {ata.Command:X2}  status {ata.Status:X2}  error {ata.Error:X2}  INTRQ {(ata.Interrupt ? 1 : 0)}");
                display.AppendLine($"Device {ata.Device:X2}  count {ata.Count:X2}  cylinder {ata.CylinderHigh:X2}{ata.CylinderLow:X2}  sector {ata.Sector:X2}");
                if ((ata.Status & 8) != 0) display.AppendLine($"PIO {ata.PioOffset}/{ata.PioLength} bytes");
                if (ata.BufferedWriteBytes != 0) display.AppendLine($"Buffered write {ata.BufferedWriteBytes} bytes");
                if (ata.NextCycle != long.MaxValue) display.AppendLine($"Next drive cycle {ata.NextCycle}");
            }
            else display.AppendLine("IDE empty");
        }
        if (chip.Cd32 is { } cd32)
            display.AppendLine($"Akiko  IRQ {cd32.Requests:X8}  mask {cd32.Mask:X8}  LBA {cd32.Lba}    See CD32 view");
        display.AppendLine($"DIW {chip.Read(0x8e):X4}–{chip.Read(0x90):X4}   DDF {chip.Read(0x92):X4}–{chip.Read(0x94):X4}   FMODE {chip.Read(0x1fc):X4}");
        display.AppendLine($"BPLCON  {chip.Read(0x100):X4}  {chip.Read(0x102):X4}  {chip.Read(0x104):X4}  {chip.Read(0x106):X4}  {chip.Read(0x10c):X4}");
        display.AppendLine($"Modulo  {(short)chip.Read(0x108)} / {(short)chip.Read(0x10a)}    CLXDAT {chip.Read(0xe):X4}").AppendLine();
        for (var i = 0; i < chip.Planes.Length; i++)
            display.AppendLine($"BPL{i + 1}  {chip.Planes[i].Pointer:X6}  DAT {chip.Planes[i].Data:X4}  {Convert.ToString(chip.Planes[i].Data, 2).PadLeft(16, '0')}");
        var sprites = new StringBuilder("       Pointer   POS    CTL    DATA   DATB   DMA\n");
        for (var i = 0; i < chip.Sprites.Length; i++)
        {
            var s = chip.Sprites[i];
            sprites.AppendLine($"SPR{i}   {s.Pointer:X6}    {s.Pos:X4}   {s.Ctl:X4}   {s.DataA:X4}   {s.DataB:X4}   {(s.Active ? "active" : "off")}");
        }
        var audio = new StringBuilder();
        for (var i = 0; i < chip.Audio.Length; i++)
        {
            var ch = chip.Audio[i];
            audio.AppendLine($"AUD{i}  {(ch.Enabled ? "DMA" : "off")}  {ch.State}  sample {ch.Sample}");
            audio.AppendLine($"      Start {ch.Location:X6}  next {ch.Address:X6}  words {ch.Remaining}/{ch.Length}");
            audio.AppendLine($"      Period {ch.Period}  volume {ch.Volume}  next sample {ch.NextSample}  DMA cycle {ch.DmaOutputCycle}").AppendLine();
        }
        var blitter = new StringBuilder($"Blitter {(chip.BlitterBusy ? "busy" : "idle")}    BLTCON0 {chip.Read(0x40):X4}   BLTCON1 {chip.Read(0x42):X4}\n");
        blitter.AppendLine($"BLTSIZE {chip.Read(0x58):X4}   First/last masks {chip.Read(0x44):X4} {chip.Read(0x46):X4}");
        for (var i = 0; i < 4; i++)
            blitter.AppendLine($"Channel {"ABCD"[i]}    {chip.BlitterPointers[i]:X6}    modulo {(short)chip.Read(0x60 + 2 * new[] {2,1,0,3}[i])}");
        if (chip.BlitterBusy) blitter.AppendLine($"Next bus cycle {chip.NextBlitterCycle}");
        var copper = new StringBuilder($"COP1LC {chip.Copper1:X6}    COP2LC {chip.Copper2:X6}\n");
        foreach (var instruction in debugger.ReadCopperList((listAddress ?? chip.Copper1) & ~1u))
            copper.AppendLine(instruction.ToString());
        var palette = new StringBuilder();
        for (var i = 0; i < chip.Palette.Length; i++)
        {
            palette.Append($" {i:D3}  #{chip.Palette[i] & 0xFFFFFF:X6}    ");
            if ((i & 3) == 3) palette.AppendLine();
        }
        const string header = "  Field    V   H         Cycle\n";
        string Trace(IEnumerable<string> lines)
        {
            var body = string.Join(Environment.NewLine, lines);
            return body.Length != 0 ? header + body : debugger.Recording ? "Advance execution to collect events." : "Choose Trace to begin recording.";
        }
        return new()
        {
            ["Memory"] = string.Join(Environment.NewLine, MemoryRows(debugger, address, 64, 8)),
            ["Chipset"] = display.ToString(),
            ["Copper RAM"] = copper.ToString(),
            ["Copper trace"] = Trace(debugger.RecentCopper(512).Reverse().Select(e =>
                $"{Position(e.Beam)}  {e.Instruction}  {(e.Instruction.IsMove && !e.WroteRegister ? "inhibited" : "")}")),
            ["DMA"] = Trace(debugger.RecentTransfers(512).Reverse().Select(t =>
                $"{Position(t.Beam)}  {t.Owner} {(t.Channel >= 0 ? (t.Channel + 1).ToString() : "")}  {t.Address:X6}  {(t.Bits > 0 ? $"{t.Bits}b  {t.Data:X}" : "")}")),
            ["Sprites"] = sprites.ToString(), ["Palette"] = palette.ToString(), ["Paula"] = audio.ToString(),
            ["Blitter"] = blitter.ToString(),
            ["CPU trace"] = Trace(debugger.RecentInstructions(512).Reverse().Select(i =>
                $"{Position(i.Beam)}  {i.Pc:X8}  {i.Opcode:X4}  SR {i.StatusRegister:X4}  +{i.CpuCycles}")),
            ["Commands"] = """
                Use hexadecimal numbers with or without a $ prefix.
                break 1000          Toggle a breakpoint at the instruction address
                until 1000          Run to an instruction once. A pause cancels the stop
                Select an instruction and use F9 for Break or Ctrl+F10 for Run to
                watch rw 2000 10    Toggle a 16-byte watch for CPU data reads and writes
                watch w dff180 2    Watch writes to COLOR00
                clear               Remove all breakpoints and watches
                d f80000            Disassemble at an address. Use d alone to follow PC
                m 2000              Inspect RAM, ROM or device registers
                m bfed00            CIA A interrupt control on the low byte
                m da2000            Gayle IDE data and task file
                cop 4000            Read the Copper list in Chip RAM
                set d1 ffff         Write a data or address register D0–D7 or A0–A7
                trace               Toggle CPU, Copper, DMA and Paula traces
                step / over / out   Step into, over or out of a subroutine
                frame               Advance to the next completed field
                run                 Resume with stops armed
                close               Release all probes and resume

                Choose Trace, then Frame. Click an event on the Copper or DMA map.
                Use the arrow keys to inspect adjacent events or audio samples.
                The picture is the last completed field. Palette shows current colors.
                Each Copper marker shows the beam at instruction output. On a palette
                write the tick and x value mark the first affected framebuffer position.
                Blanking and the active playfield determine whether that color appears.

                Watches stop after the instruction. A breakpoint stops before it runs.
                A dash marks an unavailable read. Memory and disassembly show the
                physical map. The trace shows retired opcodes, including prefetched words.
                """
        };
    }
}
