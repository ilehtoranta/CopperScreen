#if COPPERPLAY_FEEDBACK
using CopperPlay;
using CopperScreen;
using static CopperScreen.FeedbackRecording;
using Machine = CopperMod.Amiga.Lightweight.LightweightA500Machine;

internal sealed partial class FeedbackCommand
{
    private readonly record struct Capsule(int Position, int Lane);

    private sealed record PickupPlan(int Acquire, int LookAhead, int Deadband, string? Intent = null)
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

    private sealed class PickupSurvey(int stage, int attempt)
    {
        private int next = stage == 7 ? 700 : 0;

        private bool revisited;

        // A lane with fewer bonuses can run out of time before the
        // straight ends. Revisit the unseen stretch once the accepted
        // route has banked time from several lanes.
        public void ObserveCoverage(int covered)
        {
            if (stage != 7 || next != 880 || revisited || covered >= 815) return;
            next = Math.Clamp(covered - 12, 755, 795);
            revisited = true;
        }

        public bool Due(Car car, int gates, out int end)
        {
            end = 0;
            if (car.Position < next) return false;
            if (stage == 7)
            {
                if (next == 700 && car.Bend != 0) return false;
                // Two clusters on Marsh, separated by a winding section.
                end = next < 880 ? 815 : 930;
                next = next < 880 ? 880 : int.MaxValue;
                return true;
            }
            // On a Storm retry look for boosts beyond the first gate.
            // Overlap the sections to see a pickup before changing lanes.
            if (stage != 8 || gates == 0 || attempt == 0 || car.Position >= 1000) return false;
            next = car.Position + 100;
            end = next + 15;
            return true;
        }
    }

    // Follow each lane on a fresh copy. A capsule can add three seconds,
    // or two net seconds if the clock ticks on the same field. Ordinary
    // checkpoint extensions are larger. Only retain rewards actually seen.
    private async Task<PickupPlan?> SurveyPickups(Machine guest, DrivingPlan plan, StepController gears, int end,
        PickupSurvey survey)
    {
        var entry = Snapshot(guest);
        var current = Car.Read(guest);
        var found = plan.Pickups?.Targets.Where(t => t.Position + .16 >= current.Distance)
            .ToDictionary(t => t.Position, t => t.Lane) ?? [];
        int covered = end;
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
                if (after.CollectedSince(car))
                {
                    int actualLane = car.X < -64 ? -128 : car.X > 64 ? 128 : 0;
                    found.TryAdd(car.Position + 1, actualLane);
                }
                car = after;
            }
            covered = Math.Min(covered, car.Position);
        }
        survey.ObserveCoverage(covered);
        var targets = found.OrderBy(p => p.Key).Select(p => new Capsule(p.Key, p.Value)).ToArray();
        bool storm = current.Course == 8;
        string reward = storm ? "turbo boosts" : "time capsules";
        Report($"Three lane trials found {targets.Length} {(storm ? "turbo" : "time")} " +
            (targets.Length == 1 ? "pickup" : "pickups"));
        if (targets.Length == 0) return null;

        var schedule = string.Join(", ", targets.Select(t => $"{t.Position}/{t.Lane}"));
        var policy = await Ask<PickupPlan>(guest,
            $"Drive Lotus 2, {(storm ? "Storm" : "Marsh")}. Collect {reward} without colliding. " +
            $"Lane trials earned {reward} at these road position/lane pairs: {schedule}. " +
            (storm ? "Peak speed is .118 road units per field. " : "Speed is around .085 road units per field. ") +
            "Lanes are 128 units apart laterally. " +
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
