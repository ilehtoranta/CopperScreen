namespace CopperScreen;

internal sealed partial class FeedbackDriver
{
    // Fire advances the course results. After clearing Storm it can skip
    // the congratulations screen and start another game.
    internal const int EndingFields = 1000;
    internal const int FinalRainbowFields = 1800;
    internal static int ResultInput(int stage, int field) =>
        stage != 8 && (field < 350 || field % 300 < 30) ? 16 : 0;

    // A rewind can return to the opening fade. Show the same point
    // in the fade as the initial preview, then use the live image.
    internal static int ClimbPreview(int elapsed) => Math.Max(0, 36 - elapsed);

    internal enum VolleyMode { Fixed, Delayed, Tracking, Short }

    internal sealed record Attack(string Steer, string Jump, int FirePeriod)
    {
        // Keep the original three groups of menu indices in order. With
        // four hit points or fewer a full volley can carry the player
        // into the guardian. Try turning back after a single short burst.
        internal static int Variants(int health) => health <= 4 ? 4 : 3;
        internal static int Length(VolleyMode mode) => mode == VolleyMode.Short ? 12 : 32;

        internal int Buttons(VolleyMode mode, int field, int side, int gap, int distance)
        {
            int direction = Steer switch
            {
                "away" => -side,
                "hold" => 0,
                "seek" when gap <= distance => 0,
                _ => side
            };
            int input = direction == 0 ? 0 : direction == 1 ? 8 : 4;
            int delay = mode == VolleyMode.Delayed ? 4 : 0;
            if (Jump == "yes" && field >= delay && field < delay + 12) input |= 1;
            if (field >= delay && (field - delay) % FirePeriod < FirePeriod / 2) input |= 16;
            return input;
        }
    }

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
