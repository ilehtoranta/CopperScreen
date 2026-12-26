#if COPPERPLAY_FEEDBACK
using CopperPlay;
using CopperScreen;
using static CopperScreen.FeedbackRecording;
using Machine = CopperMod.Amiga.Lightweight.LightweightA500Machine;

internal sealed partial class FeedbackCommand
{
    private sealed record DrivingPlan(int Lane, int LookAhead, int Deadband, int Upshift, int Downshift,
        int Offset, int Compensation, int Lead, int Lift, int Sharp, int Cut, string Intent)
    {
        internal int Controls(Car car, StepController gears, int target)
        {
            var pursuit = new PursuitTarget(target - car.Bend * Compensation, LookAhead, Deadband);
            int steer = pursuit.Steer(car.X, car.Steering / 8.0);
            int request = car.Gear < 4 && car.Rpm >= Upshift ? 1 :
                car.Gear > 0 && car.Rpm < Downshift ? -1 : 0;
            int shift = gears.Next(car.Gear, request);
            // In a tight turn even full steering can lose ground. Let
            // go of the accelerator while out wide, then power out.
            int edge = car.Course == 6 ? car.X - Lane : car.X;
            bool slide = Math.Abs(car.Bend) >= Sharp && car.Speed > 2800 && Math.Sign(car.Bend) * edge > Cut;
            return (slide ? 0 : 16) | (steer < 0 ? 4 : steer > 0 ? 8 : 0) | (shift > 0 ? 1 : shift < 0 ? 2 : 0);
        }
    }

    private async Task<DrivingPlan> DrivingPolicy(Machine guest, int stage, int drops, int crossings, string feedback)
    {
        var car = Car.Read(guest);
        using var preview = car.Grid ? LookAhead(guest, 90) : null;
        // The middle of the map is a divider on Motorway. Stay on
        // the left carriageway, including during local passing trials.
        bool motorway = stage == 6;
        var (minLane, maxLane) = motorway ? (-198, -148) : (-34, 34);
        var (minOffset, maxOffset) = motorway ? (65, 118) : (75, 170);
        string lane = motorway
            ? "Motorway has oncoming traffic on the right and poles at 0. Drive on the left around -176. "
            : "Stay near road center (0) between traffic lanes ±64. ";
        string surface = stage is 4 or 5 or 6 ?
            "Try lookahead 18 to 24 and lead 110 to 130 to limit sliding. " :
            "Lead 72 and steering lookahead 14 work on a dry road. ";
        var plan = await Ask<DrivingPlan>(preview ?? guest,
            $"Drive Lotus Turbo Challenge 2, stage {stage} of 8. Finish on one credit. Grid previews are 90 neutral fields ahead. Manual transmission, " +
            "Fire accelerates, Up and Down shift. Choose lane, steering response and gear timing. " +
            lane + "Compensation 7 aims up to 84 units " +
            "inside sharp bends. Redline 6528 RPM. Select a lateral offset and lead in fields to correct a collision. " +
            "When full steering still slides out, releasing Fire reduces drift immediately. Choose the bend " +
            "magnitude (sharp, usually 8 to 10 on a 0 to 12 scale) and distance from center (cut, about 85) " +
            "to ease off until back in control. Lift sets a separate brief release to test when avoiding hazards. " + surface +
            $"Current x={car.X}, gear {car.Gear + 1}, RPM {car.Rpm}, time {car.Time}, " +
            $"position {car.Position}, sudden speed drops {drops}, time extensions {crossings}. {feedback}",
            Schema(new
            {
                lane = Range(minLane, maxLane), compensation = Range(5, 10), lookAhead = Range(7, 28), deadband = Range(6, 24),
                upshift = Range(4800, 6400), downshift = Range(2200, 3700),
                offset = Range(minOffset, maxOffset), lead = Range(54, 135), lift = Range(10, 30),
                sharp = Range(7, 11), cut = Range(55, 120),
                intent = new { type = "string", maxLength = 220 }
            }));
        if (plan.Lane < minLane || plan.Lane > maxLane || plan.Compensation is < 5 or > 10 || plan.LookAhead is < 7 or > 28 || plan.Deadband is < 6 or > 24 ||
            plan.Upshift is < 4800 or > 6400 || plan.Downshift is < 2200 or > 3700 || plan.Offset < minOffset || plan.Offset > maxOffset ||
            plan.Lead is < 54 or > 135 || plan.Lift is < 10 or > 30 ||
            plan.Sharp is < 7 or > 11 || plan.Cut is < 55 or > 120)
            throw new InvalidDataException("Invalid driving policy.");
        return plan;
    }

    private sealed record Bend(int Field, byte[] State, StepController Gears);
    private sealed record Correction(byte[] Inputs, byte[] State, StepController Gears, double Score);

    // Score the approach to a sudden speed loss. Include the original
    // controls among the alternatives and compare exits at equal times.
    private Correction Avoid(Machine seed, Bend anchor, DrivingPlan plan, int side, int entry)
    {
        int length = route.Count - anchor.Field;
        Correction? best = null;
        (int Shift, int Lift, int Hold)[] trials =
        [
            (side * plan.Offset, 0, -7), (side * 175, 0, 9), (-side * plan.Offset, 0, -7),
            (0, 0, 0), (side * 85, plan.Lift, -15), (side * 55, 0, 3),
            (-side * 175, 0, 9), (side * 175, plan.Lift, 9)
        ];
        foreach (var (shift, lift, hold) in trials)
        {
            using var branch = Fork(seed, anchor.State);
            var gears = anchor.Gears.Fork();
            var car = Car.Read(branch);
            bool motorway = car.Course == 6;
            int target = motorway ? Math.Clamp(plan.Lane + shift, -286, -65)
                : Math.Clamp(plan.Lane + shift, -168, 168);
            int minimum = entry, sum = 0, outside = 0;
            byte[] inputs = new byte[length + 22];
            for (int i = 0; i < inputs.Length; i++)
            {
                int input = plan.Controls(car, gears, i < length + hold ? target : plan.Lane);
                if (i < lift) input &= ~16;
                if (shift == 0 && i < length && input != route[anchor.Field + i])
                    throw new InvalidDataException("Control trial drifted before correction.");
                inputs[i] = (byte)input;
                Step(branch, input);
                car = Car.Read(branch);
                if (i < length - 1) continue;
                sum += car.Speed;
                minimum = Math.Min(minimum, car.Speed);
                outside = Math.Max(outside, Math.Abs(car.X - (motorway ? plan.Lane : 0)));
            }
            double score = car.Distance * 400 + sum / 23.0 + car.Speed * .7 + minimum * .2
                - Math.Max(0, outside - (motorway ? 102 : car.Course == 4 ? 228 : 170)) * 2;
            if (best == null || score > best.Score) best = new(inputs, Snapshot(branch), gears, score);
            if (car.Speed > entry - 120 && outside < (motorway ? 100 : car.Course == 4 ? 214 : 168)) break;
        }
        return best!;
    }

    private async Task<byte[]> Race(Machine seed, int firstStage)
    {
        var guest = Fork(seed, Snapshot(seed));
        try
        {
            for (int stage = firstStage; stage <= through; stage++)
            {
                var grid = Car.Read(guest);
                if (!grid.Grid || grid.Course != stage)
                    throw new InvalidDataException("Expected a manual starting grid.");

                int start = route.Count, drops = 0;
                var gears = new StepController(16, 8);
                var gates = new List<Bend> { new(start, Snapshot(guest), gears.Fork()) };
                string feedback = "";
                Capture(guest, $"grid-{stage}");
                for (int attempt = 0; ; attempt++)
                {
                    int next = route.Count, nextReport = route.Count + 1000;
                    int depth = 3;
                    var history = new List<Bend>();
                    DrivingPlan? plan = null;
                    while (Car.Read(guest) is { Racing: true } car)
                    {
                        if (route.Count >= nextReport)
                        {
                            Report($"Course {stage}, position {car.Position}, time {car.Time}, corrections {drops}");
                            nextReport = route.Count + 1000;
                        }
                        if (route.Count - start >= 42000 || car.Course != stage)
                            throw new InvalidDataException("Lost course timing.");
                        if (plan == null || car.Time > 0 && route.Count >= next)
                        {
                            plan = await DrivingPolicy(guest, stage, drops, gates.Count - 1, feedback);
                            depth = Math.Clamp((plan.Lead + 12) / 24 + attempt, 3, 6);
                            next = route.Count + 3500;
                            history.Clear();
                        }
                        if (route.Count % 24 == 0)
                        {
                            history.Add(new(route.Count, Snapshot(guest), gears.Fork()));
                            if (history.Count > depth) history.RemoveAt(0);
                        }
                        int input = plan.Controls(car, gears, plan.Lane);
                        Step(guest, input);
                        route.Add((byte)input);
                        var after = Car.Read(guest);
                        if (car.Speed - after.Speed >= 220 && !after.Finished && after.Time > 1 && history.Count >= 3 &&
                            after.Time <= car.Time)
                        {
                            drops++;
                            var anchor = history[0];
                            int side = after.X < (stage == 6 ? plan.Lane : 0) ? 1 : -1;
                            var best = Avoid(seed, anchor, plan, side, car.Speed);
                            guest.Dispose();
                            guest = Fork(seed, best.State);
                            route.RemoveRange(anchor.Field, route.Count - anchor.Field);
                            route.AddRange(best.Inputs);
                            gears = best.Gears;
                            history.Clear();
                            after = Car.Read(guest);
                        }
                        if (after.Time > car.Time + 3)
                        {
                            Capture(guest, $"gate-{stage}-{gates.Count}-try-{attempt + 1}");
                            gates.Add(new(route.Count, Snapshot(guest), gears.Fork()));
                            history.Clear();
                        }
                    }

                    // Course lengths vary. A timeout can precede a finish or
                    // a gate by several fields. Confirm the results state and
                    // win flag together, including during the bonus countdown.
                    var end = Car.Read(guest);
                    for (int i = 0; i < 50 && !end.Finished && end.Time == 0 && end.Speed == 0; i++)
                    {
                        Step(guest, 16);
                        route.Add(16);
                        end = Car.Read(guest);
                    }
                    if (end.Finished)
                    {
                        Capture(guest, $"line-{stage}");
                        break;
                    }
                    Capture(guest, $"timeout-{stage}-try-{attempt + 1}");
                    if (attempt == 2 || end.Course != stage || end.Time != 0) return Snapshot(guest);

                    // Retry a longer approach. Remove every discarded field,
                    // retaining the API ledger and total simulation cost.
                    int index = Math.Max(0, gates.Count - 2 - attempt);
                    var gate = gates[index];
                    gates.RemoveRange(index + 1, gates.Count - index - 1);
                    guest.Dispose();
                    guest = Fork(seed, gate.State);
                    gears = gate.Gears.Fork();
                    route.RemoveRange(gate.Field, route.Count - gate.Field);
                    feedback = $"Timed out at position {end.Position} with lane {plan?.Lane}, " +
                        $"lookahead {plan?.LookAhead}, compensation {plan?.Compensation}. " +
                        "Choose a revised approach. Local trials will steer earlier.";
                }

                // Preserve visible results and require a new course identity.
                for (int wait = 1; wait <= 4500; wait++)
                {
                    int input = wait < 350 || wait % 300 < 30 ? 16 : 0;
                    Step(guest, input);
                    route.Add((byte)input);
                    if (wait == 150 || wait % 500 == 0) Capture(guest, $"result-{stage}");
                    if (stage == 8 && wait == 1500) break;
                    var current = Car.Read(guest);
                    if (wait >= 300 && current.Grid && current.Course == stage + 1) break;
                    if (wait == 4500) return Snapshot(guest);
                }
                Advance(stage, Snapshot(guest));
            }
            return Snapshot(guest);
        }
        finally { guest.Dispose(); }
    }
}
#endif
