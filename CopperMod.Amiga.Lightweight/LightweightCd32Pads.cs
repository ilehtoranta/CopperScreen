namespace CopperMod.Amiga.Lightweight;

[Flags]
public enum LightweightCd32Buttons : byte
{
    None = 0, Play = 1, Reverse = 2, Forward = 4, Green = 8,
    Yellow = 16, Blue = 32, Red = 64
}

internal sealed partial class LightweightCd32Pads
{
    private readonly Port[] _ports = new Port[2];

    internal LightweightCd32Buttons? Buttons(int port) => _ports[port].Buttons;
    internal bool IsConnected(int port) => _ports[port].Buttons.HasValue;

    internal void SetButtons(int port, LightweightCd32Buttons? buttons, ushort potgo)
    {
        ref var state = ref _ports[port];
        if (state.Buttons.HasValue != buttons.HasValue)
        {
            state = new Port { Serial = IsSerial(port, potgo), Bit = 8, Latched = SerialData(buttons) };
        }
        state.Buttons = buttons;
    }

    internal void Reset(bool cold)
    {
        for (var port = 0; port < _ports.Length; port++)
        {
            var buttons = _ports[port].Buttons;
            _ports[port] = new Port { Buttons = cold && buttons.HasValue ? LightweightCd32Buttons.None : buttons, Bit = 8 };
        }
    }

    internal void WritePotgo(ushort value)
    {
        for (var port = 0; port < _ports.Length; port++)
        {
            ref var state = ref _ports[port];
            var serial = IsSerial(port, value);
            if (serial && !state.Serial) state.Latched = SerialData(state.Buttons);
            if (!serial || !state.Serial) state.Bit = 8;
            state.Serial = serial;
        }
    }

    internal void WriteCiaPort(byte latch, byte output)
    {
        for (var port = 0; port < _ports.Length; port++)
        {
            ref var state = ref _ports[port];
            var pin = 0x40 << port;
            var clockHigh = (latch & output & pin) != 0;
            if (state.Serial && state.ClockHigh && (output & pin) != 0 && !clockHigh && state.Bit > 0)
                state.Bit--;
            state.ClockHigh = clockHigh;
        }
    }

    internal byte FirePins(byte pins)
    {
        for (var port = 0; port < _ports.Length; port++)
        {
            var state = _ports[port];
            if (state.Buttons is not { } buttons) continue;
            if (state.Serial) pins |= (byte)(0x40 << port);
            else if ((buttons & LightweightCd32Buttons.Red) != 0) pins &= (byte)~(0x40 << port);
        }
        return pins;
    }

    // CD32 lowlevel.library shifts blue, red, yellow, green, forward, reverse,
    // play. Keep the public button flags (and existing input recordings) stable.
    private static byte SerialData(LightweightCd32Buttons? buttons)
    {
        var b = (byte)(buttons ?? LightweightCd32Buttons.None);
        return (byte)((b & 31) | ((b & 32) << 1) | ((b & 64) >> 1));
    }

    internal ushort PotPins(ushort pins, ushort potgo)
    {
        for (var port = 0; port < _ports.Length; port++)
        {
            var state = _ports[port];
            if (state.Buttons is not { } buttons) continue;
            var data = (ushort)(0x0400 << (port * 4));
            if (state.Serial)
            {
                // In shift mode the register owns POT-Y. A simultaneously
                // reported joystick button cannot hold all nine samples low.
                if ((potgo & (data << 1)) == 0 || (potgo & data) != 0) pins |= data;
                if (state.Bit == 0 || (state.Bit >= 2 && (state.Latched & (1 << (state.Bit - 2))) != 0))
                    pins &= (ushort)~data;
            }
            else if ((buttons & LightweightCd32Buttons.Blue) != 0) pins &= (ushort)~data;
        }
        return pins;
    }

    private static bool IsSerial(int port, ushort potgo)
        => ((potgo >> (port * 4)) & 0x0300) == 0x0200;

    private partial struct Port
    {
        internal LightweightCd32Buttons? Buttons;
        internal bool Serial;
        internal bool ClockHigh;
        internal byte Latched;
        internal int Bit;
    }
}
