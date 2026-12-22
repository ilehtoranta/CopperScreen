using CopperMod.Amiga.Lightweight;

// Keep the existing top prediction. Spend additional machines around
// observed transition ages, independently for each button and level.
internal sealed class WindowedPlanner(int pressMargin = 2)
{
    private sealed class History
    {
        private readonly int[] shortest = [int.MaxValue, int.MaxValue];
        private readonly int[] longest = [0, 0];
        private int age, level;
        private bool complete;

        internal bool Observe(int next, int margin = 2)
        {
            if (next != level)
            {
                if (complete)
                {
                    shortest[level] = Math.Min(shortest[level], age);
                    longest[level] = Math.Max(longest[level], age);
                }
                complete = true;
                level = next;
                age = 0;
            }
            age++;
            if (level != 0) margin = 2;
            return longest[level] == 0 ||
                (age >= shortest[level] - margin && age <= longest[level] + margin);
        }
    }

    private readonly ButtonPredictor rhythm = new(true);
    private readonly History mouse = new(), fire = new();

    internal int[] Observe(LightweightInputState input)
    {
        var first = rhythm.Next(input);
        int held = input.MouseButtons | input.JoystickPort1;
        bool m = mouse.Observe(input.MouseButtons & 1, pressMargin);
        bool f = fire.Observe((input.JoystickPort1 >> 4) & 1);
        Span<int> actions = stackalloc int[4];
        actions[0] = first.MouseButtons | first.JoystickPort1;
        int count = 1;
        if (actions[0] != held) actions[count++] = held;
        if (f && actions[0] != (held ^ 16)) actions[count++] = held ^ 16;
        if (m && actions[0] != (held ^ 1)) actions[count++] = held ^ 1;
        if (m && f && actions[0] != (held ^ 17)) actions[count++] = held ^ 17;
        return actions[..count].ToArray();
    }
}
