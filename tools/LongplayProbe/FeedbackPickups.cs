#if COPPERPLAY_FEEDBACK
using CopperPlay;
using CopperScreen;
using static CopperScreen.FeedbackRecording;
using Machine = CopperMod.Amiga.Lightweight.LightweightA500Machine;

internal sealed partial class FeedbackCommand
{
    private readonly record struct Capsule(int Position, int Lane);

    private sealed record PickupPlan(int Acquire, int LookAhead, int Deadband, string Intent)
    {
        internal Capsule[] Targets { get; init; } = [];

        internal bool Between(double start, double end) =>
            Targets.Any(x => x.Position >= start && x.Position <= end + 1);

        internal PursuitTarget? Aim(Car car, int compensation)
        {
            double ahead = car.Distance + Math.Max(4000, car.Speed) * Acquire / 65536.0;
            foreach (var target in Targets)
            {
                if (car.Distance > target.Position + .16) continue;
                if (ahead < target.Position) break;
                return new(target.Lane - car.Bend * compensation, LookAhead, Deadband);
            }
            return null;
        }
    }

    // Follow each lane on a fresh copy. A capsule can add three seconds,
    // or two net seconds if the clock ticks on the same field. Ordinary
    // checkpoint extensions are larger. Only retain rewards actually seen.
    private async Task<PickupPlan?> TimeCapsules(Machine guest, DrivingPlan plan, StepController gears, int end)
    {
        var entry = Snapshot(guest);
        var found = new Dictionary<int, int>();
        foreach (int lane in new[] { -128, 128, 0 })
        {
            using var branch = Fork(guest, entry);
            var gearbox = gears.Fork();
            var car = Car.Read(branch);
            for (int i = 0; i < 1800 && car.Racing && car.Position < end; i++)
            {
                int steer = new PursuitTarget(lane - car.Bend * 7, 14, 9).Steer(car.X, car.Steering / 8.0);
                int shift = plan.Shift(car, gearbox);
                Step(branch, 16 | (steer < 0 ? 4 : steer > 0 ? 8 : 0) | shift);
                var after = Car.Read(branch);
                if (after.Time - car.Time is 2 or 3)
                {
                    int actualLane = car.X < -64 ? -128 : car.X > 64 ? 128 : 0;
                    found.TryAdd(car.Position + 1, actualLane);
                }
                car = after;
            }
        }
        var targets = found.OrderBy(p => p.Key).Select(p => new Capsule(p.Key, p.Value)).ToArray();
        Report($"Found {targets.Length} time capsules in three lane trials");
        if (targets.Length == 0) return null;

        var schedule = string.Join(", ", targets.Select(t => $"{t.Position}/{t.Lane}"));
        var policy = await Ask<PickupPlan>(guest,
            "Drive Lotus 2, Marsh. Catch the green time capsules without colliding. " +
            $"Lane trials earned extra seconds at these road position/lane pairs: {schedule}. " +
            "Speed is around .085 road units per field. Lanes are 128 units apart laterally. " +
            "Set how far in advance to start changing lanes (acquire, try 70 fields), " +
            "steering lookahead (try 14 fields) and lateral deadband (try 9 units).",
            Schema(new
            {
                acquire = Range(44, 94), lookAhead = Range(10, 20), deadband = Range(5, 14),
                intent = new { type = "string", maxLength = 180 }
            }));
        if (policy.Acquire is < 44 or > 94 || policy.LookAhead is < 10 or > 20 || policy.Deadband is < 5 or > 14)
            throw new InvalidDataException("Invalid capsule policy.");
        return policy with { Targets = targets };
    }
}
#endif
