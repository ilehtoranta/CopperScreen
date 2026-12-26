using CopperScreen;
using Machine = CopperMod.Amiga.Lightweight.LightweightA500Machine;

internal sealed partial class FeedbackCommand
{
    // Read-only observations for the fingerprinted manual transmission edition.
    internal readonly record struct Car(int Course, int Position, int X, int Steering, int Bend, int Speed, int Gear, int Rpm, int Time,
        ushort Fraction, int Turbo, bool Finished)
    {
        internal static Car Read(Machine guest)
        {
            int Read(int offset) => CopperScreenGameLongplay.ObserveSlowWord(guest, offset);
            return new(1 + Read(0xadb8), Read(0xb03e), Read(0xb042), Read(0xafa8), Read(0xb050), Read(0xb04c),
                Read(0xb066), Read(0xb06a), Read(0xb05e),
                unchecked((ushort)Read(0xb040)), Read(0xb0fa), Read(0xb058) == 2 && Read(0xb0fc) == 1);
        }

        // The turbo display counts down at one fifth of the underlying
        // counter. Detect a refill, even when already at maximum speed.
        internal bool CollectedSince(Car before) => Course == before.Course && (Course switch
        {
            7 => Time - before.Time is 2 or 3,
            8 => Turbo > before.Turbo,
            _ => false
        });

        internal double Distance => Position + Fraction / 65536.0;
        internal bool Grid => !Finished && Position is >= 1 and <= 8 && Gear == 0 && Speed == 0 && Time is > 0 and <= 120;
        // Momentum can carry the car through a timing gate after zero.
        // Keep steering while it rolls, until a result or a full stop.
        internal bool Racing => !Finished && Position >= 1 && Gear is >= 0 and <= 4 &&
            (Time is > 0 and <= 120 || Time == 0 && Speed > 0);
    }

    // Score each field, even when accepting a correction that spans many
    // of them. Two time capsules in one maneuver can resemble a checkpoint
    // if we compare the clock only at the beginning and the end.
    internal struct CourseEvents
    {
        internal bool Gate { get; private set; }
        internal List<int>? Collected { get; private set; }
        internal int Count => Collected?.Count ?? 0;

        internal void Observe(Car before, Car after)
        {
            Gate |= after.Course == before.Course && after.Time > before.Time + 3;
            if (after.CollectedSince(before)) (Collected ??= []).Add(after.Position);
        }
    }

    private static int RoundNumber(Machine guest) => CopperScreenGameLongplay.ObserveChipWord(guest, 0x1364) >> 8;

    // Actor slots are reused between rounds. Reacquire from the active
    // movement routine, flags and matching world / screen X coordinates.
    private static int Player(Machine guest)
    {
        int Read(int address) => CopperScreenGameLongplay.ObserveSlowWord(guest, address);
        for (int x = 0x7012a; x < 0x76000; x += 144)
        {
            if (Read(x - 18) == 256 && Read(x + 56) == -30064 && Read(x - 26) is >= 1 and <= 9 &&
                Read(x - 20) != 0 && Read(x) == Read(x + 8)) return x;
        }
        return -1;
    }

    private readonly record struct Actor(int X, int Y, int Mode, int Flags, int Handler)
    {
        internal static Actor Read(Machine m, int player)
        {
            int Word(int delta) => CopperScreenGameLongplay.ObserveSlowWord(m, player + delta);
            return new(Word(0), Word(4), Word(-26), Word(-18), Word(-20));
        }

        // Both a hit and the goal temporarily disable collisions. Never
        // score the ascent of the death animation as a higher landing.
        internal bool Hit => Flags == 768 && Handler == 0;
        internal bool Transition => Flags == 768 && Handler != 0;
        internal bool Supported => Mode is 1 or 2 or 6 or 7;
    }

    private readonly record struct Guardian(int X, int Y, int Health)
    {
        internal static Guardian Read(Machine guest, int slot)
        {
            int Read(int delta) => CopperScreenGameLongplay.ObserveSlowWord(guest, slot + delta);
            // Losing the slot is not evidence of a defeat. The tag is
            // still present on the field that clears the health counter.
            return new(Read(0) + 20, Read(4), Read(-26) == 0x4242 ? Read(-24) & 255 : -1);
        }

        internal static int Find(Machine guest)
        {
            for (int x = 0x7012a; x < 0x76000; x += 144)
                if (Read(guest, x).Health is > 0 and < 100) return x;
            return -1;
        }
    }

    // Count the objectives again from the input-only replay. Neither
    // policy replies nor the live search's progress log are trusted here.
    private sealed class Progress(bool racing)
    {
        private bool grid;
        private int player = -1, guardian = -1;
        private bool goal, defeated;
        private readonly List<int> fields = [];

        internal int Count => fields.Count;
        internal string Crossings => string.Join(", ", fields);

        internal void Observe(Machine guest, int at)
        {
            int stage = Count + 1;
            if (racing)
            {
                if (stage > 8) return;
                var car = Car.Read(guest);
                if (car.Course != stage) return;
                if (car.Grid) grid = true;
                if (grid && car.Finished)
                {
                    fields.Add(at);
                    grid = false;
                }
                return;
            }

            if (stage > 28) return;
            int round = RoundNumber(guest);
            if (player < 0)
            {
                if (round == stage) player = Player(guest);
                return;
            }
            if (!goal)
            {
                var actor = Actor.Read(guest, player);
                if (actor.Hit) player = -1;
                if (round == stage && actor.Transition) goal = true;
                return;
            }
            if (stage % 4 == 0 && !defeated)
            {
                if (Actor.Read(guest, player).Hit)
                {
                    player = guardian = -1;
                    goal = false;
                    return;
                }
                if (guardian < 0)
                {
                    guardian = Guardian.Find(guest);
                    return;
                }
                if (Guardian.Read(guest, guardian).Health != 0) return;
                defeated = true;
            }
            if (stage != 28)
            {
                if (round != stage + 1) return;
                int next = Player(guest);
                if (next < 0) return;
                player = next;
            }
            fields.Add(at);
            goal = defeated = false;
            guardian = -1;
        }
    }
}
