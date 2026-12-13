using CopperPad;

namespace CopperScreen;

// Parse names when loading or editing a profile, not on every controller update.
// A direction may have both a digital and an analog input.
internal sealed class CopperScreenGamepadMap
{
    private readonly record struct Signal(ControllerElement Element, bool Negative)
    {
        public bool Active(CopperControllerSnapshot pad)
            => (int)Element >= (int)ControllerElement.LeftStickX
                ? (Negative ? -1 : 1) * pad.GetAxis(Element) > 0.5
                : pad.IsPressed(Element);

        public static Signal Parse(string value)
        {
            var negative = value.StartsWith('-');
            var name = value.TrimStart('-', '+');
            if (!Enum.TryParse<ControllerElement>(name, true, out var element) || !Enum.IsDefined(element)
                || (negative && (int)element is < (int)ControllerElement.LeftStickX or > (int)ControllerElement.RightStickY))
                throw new InvalidOperationException($"Unknown controller input '{value}'.");
            return new(element, negative);
        }
    }

    private readonly Signal[][] _signals;
    public string[] Bindings { get; }

    internal static CopperScreenGamepadMap Standard { get; } = new(
    [
        "DPadUp,+LeftStickY", "DPadDown,-LeftStickY", "DPadLeft,-LeftStickX", "DPadRight,+LeftStickX",
        "South,RightTrigger", "East,LeftTrigger", "West", "North", "Start", "LeftShoulder", "RightShoulder"
    ]);

    internal CopperScreenGamepadMap(string[] bindings)
    {
        if (bindings.Length != CopperScreenJoystickKeyMap.Actions.Length ||
            bindings.Any(b => string.IsNullOrWhiteSpace(b) || b.Length > 128))
            throw new InvalidOperationException("The controller mapping is incomplete.");
        Bindings = [.. bindings];
        _signals = bindings.Select(b => b.Split(',', StringSplitOptions.TrimEntries).Select(Signal.Parse).ToArray()).ToArray();
    }

    internal CopperScreenGamepadMap Bind(int index, string signal)
    {
        var next = (string[])Bindings.Clone();
        next[index] = signal;
        return new(next);
    }

    internal static string? PressedInput(CopperControllerSnapshot pad)
    {
        if (!pad.IsConnected) return null;
        foreach (var (element, value) in pad.Elements)
        {
            if (value.IsPressed) return element.ToString();
            if ((int)element >= (int)ControllerElement.LeftStickX && Math.Abs(value.Value) > 0.65)
                return (value.Value < 0 ? "-" : "+") + element;
        }
        return null;
    }

    internal CopperScreenJoystickActions GetActions(CopperControllerSnapshot pad)
    {
        var result = CopperScreenJoystickActions.None;
        if (!pad.IsConnected) return result;
        for (var i = 0; i < _signals.Length; i++)
            foreach (var signal in _signals[i])
                if (signal.Active(pad))
                {
                    result |= (CopperScreenJoystickActions)(1 << i);
                    break;
                }
        return result;
    }
}
