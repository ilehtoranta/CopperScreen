internal sealed partial class FeedbackCommand
{
    // Fire advances the course results. After clearing Storm it can skip
    // the congratulations screen and start another game.
    internal const int EndingFields = 1000;
    internal static int ResultInput(int stage, int field) =>
        stage != 8 && (field < 350 || field % 300 < 30) ? 16 : 0;

    internal enum Approach { Direct, Pause, Short, Turn }

    // The model supplies one timed sequence. The local search can change
    // direction, delay movement, stop at a ledge or turn during takeoff.
    internal sealed record Maneuver(int JumpAt, int FireAt, int Period)
    {
        // Holding Up through repeated shots lets a rising player spring
        // off a new rainbow. Releasing after 12 fields gives a low jump.
        internal bool Sustained(Approach approach) => JumpAt >= 0 && approach != Approach.Turn;

        // A delayed shot or turn cannot prevent an earlier hit. No
        // ordinary move can end before the end of the short variant.
        internal const int ShortFields = 12;
        internal bool Repeats(Approach approach, int facing, ReadOnlySpan<byte> crash)
        {
            if (crash.Length is 0 or > ShortFields) return false;
            for (int i = 0; i < crash.Length; i++)
                if (Buttons(approach, facing, i) != crash[i]) return false;
            return true;
        }

        internal int Length(Approach approach) => approach switch
        {
            Approach.Short => ShortFields,
            _ when JumpAt < 0 => 34,
            Approach.Turn => 42 + JumpAt,
            _ => 36 + JumpAt
        };

        internal int Buttons(Approach approach, int facing, int field)
        {
            int input = approach switch
            {
                Approach.Pause when field < (JumpAt < 0 ? 5 : 10) => 0,
                Approach.Short when field >= 5 => 0,
                Approach.Turn when JumpAt >= 0 && field < JumpAt + 11 => 12 - facing,
                Approach.Turn when JumpAt < 0 && field > FireAt + 6 => 0,
                _ => facing
            };
            if (JumpAt >= 0 && field >= JumpAt && (Sustained(approach) || field < JumpAt + 12)) input |= 1;
            if (field >= FireAt && (field - FireAt) % Period < Period / 2) input |= 16;
            return input;
        }
    }
}
