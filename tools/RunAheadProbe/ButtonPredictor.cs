using CopperMod.Amiga.Lightweight;

// Only the two digital controls on the signal disk. No trace, field number,
// future sample, or emulated state is available to this predictor.
internal sealed class ButtonPredictor(bool adaptive)
{
    private sealed class Button
    {
        private readonly int[] duration = new int[2], matches = new int[2];
        private int age;
        private bool level, observedEdge;

        internal bool Observe(bool down)
        {
            if (down != level)
            {
                int previous = level ? 1 : 0;
                if (observedEdge)
                {
                    if (duration[previous] != age)
                    {
                        // A changed rhythm invalidates both learned spans.
                        Array.Clear(matches);
                        duration[previous] = age;
                    }
                    matches[previous]++;
                }
                observedEdge = true;
                level = down;
                age = 0;
            }
            age++;
            int current = level ? 1 : 0;
            if (age > duration[current] && matches[current] != 0)
                Array.Clear(matches);
            return matches[current] >= 2 && age == duration[current] ? !level : level;
        }
    }

    private readonly Button mouse = new(), fire = new();

    internal LightweightInputState Next(LightweightInputState actual) => !adaptive ? actual : actual with
    {
        MouseButtons = (byte)(mouse.Observe(actual.MouseButtons != 0) ? 1 : 0),
        JoystickPort1 = (byte)(fire.Observe(actual.JoystickPort1 != 0) ? 16 : 0)
    };
}
