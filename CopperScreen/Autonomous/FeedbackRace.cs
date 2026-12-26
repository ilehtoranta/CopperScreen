#if COPPERPLAY_FEEDBACK
using CopperPlay;
using static CopperScreen.FeedbackRecording;
using Machine = CopperMod.Amiga.Lightweight.LightweightA500Machine;

namespace CopperScreen;

internal sealed partial class FeedbackDriver
{
    // Keep the readings fixed during the attempt. Every candidate must
    // see exactly the same road, even after rolling back a collision.
    private sealed record CornerPlan(int Preview, int Entry, int Floor, string? Intent = null)
    {
        internal BendProfile? Road { get; init; }

        internal PursuitTarget Aim(Car car, DrivingPlan plan, int target)
        {
            // Sum drift across the steering horizon. Consecutive opposing
            // bends can cancel even when the first one looks very sharp.
            double pace = Math.Max(0, car.Speed) / 65536.0;
            if (Road?.Ahead(car.Distance, 0, 0) == null)
                return new(target - car.Bend * plan.Compensation, plan.LookAhead, plan.Deadband);
            int next = Road.Ahead(car.Distance, pace, Preview) ?? 0;
            int bias = Inside(car.Bend) + Inside(next);
            if (target != plan.Lane) bias /= 3;
            int drift = car.Bend;
            for (int field = 2; field < plan.LookAhead; field += 2)
                drift += Road.Ahead(car.Distance, pace, field) ?? car.Bend;
            // Each sample spans two fields. The measured drift per field
            // is about 0.8 units per bend step, rising to about one
            // unit at the higher speeds of the Storm course.
            int scale = car.Course == 8 && car.Speed > 6500 ? 10 : 8;
            return new(target - drift * scale / 5 - bias, plan.LookAhead * 2, plan.Deadband);

            int Inside(int bend) => Math.Abs(bend) >= 10 ? Math.Sign(bend) * Entry / 2 : 0;
        }
    }

    private async Task<CornerPlan> CornerPolicy(Machine guest, BendProfile? road, string feedback)
    {
        var car = Car.Read(guest);
        using var preview = car.Grid ? LookAhead(guest, 90) : null;
        bool storm = car.Course == 8;
        int maximum = storm ? 6200 : 5200;
        string advice = storm
            ? "Storm. Turbo top speed is about 7750. Try a floor around 5400, preview 23 and entry 100. "
            : "Marsh. Top speed is around 5700. Try preview 24 and entry 108. " +
              (road == null ? "First approach. Only the speed floor applies, try 4300. " : "Try a speed floor around 4550. ");
        var line = await Ask<CornerPlan>(preview ?? guest,
            "Drive Lotus 2, " + advice +
            "Preserve speed through closely spaced bends. Choose the speed floor below which to keep the " +
            "accelerator down unless already well off line. Choose how far ahead to check the previous " +
            "attempt's bends in fields and an inside entry offset in road units. " + feedback,
            Schema(new
            {
                preview = Range(18, 36), entry = Range(70, 130), floor = Range(4000, maximum),
                intent = new { type = "string", maxLength = 180 }
            }));
        if (line.Preview is < 18 or > 36 || line.Entry is < 70 or > 130 || line.Floor < 4000 || line.Floor > maximum)
            throw new InvalidDataException("Invalid corner policy.");
        return line with { Road = road };
    }

    private sealed record DrivingPlan(int Lane, int LookAhead, int Deadband, int Upshift, int Downshift,
        int Offset, int Compensation, int Lead, int Lift, int Sharp, int Cut, string? Intent = null)
    {
        internal CornerPlan? Corners { get; init; }

        internal PickupPlan? Pickups { get; init; }

        internal int Shift(Car car, StepController gears)
        {
            int request = car.Gear < 4 && car.Rpm >= Upshift ? 1 :
                car.Gear > 0 && car.Rpm < Downshift ? -1 : 0;
            return gears.Next(car.Gear, request) switch { > 0 => 1, < 0 => 2, _ => 0 };
        }

        internal int Controls(Car car, StepController gears, int target)
        {
            var pursuit = (target == Lane ? Pickups?.Aim(car, Compensation) : null) ??
                Corners?.Aim(car, this, target) ??
                new PursuitTarget(target - car.Bend * Compensation, LookAhead, Deadband);
            int steer = pursuit.Steer(car.X, car.Steering / 8.0);
            // In a tight turn even full steering can lose ground. Let
            // go of the accelerator while out wide, then power out.
            int outward = Math.Sign(car.Bend) * (car.Course is 6 or 7 ? car.X - Lane : car.X);
            bool slide = Math.Abs(car.Bend) >= Sharp && car.Speed > 2800 && outward > Cut &&
                (Corners == null || car.Speed >= Corners.Floor || outward > 173);
            return (slide ? 0 : 16) | (steer < 0 ? 4 : steer > 0 ? 8 : 0) | Shift(car, gears);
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
        var (minCut, maxCut) = stage == 7 ? (100, 160) : (55, 120);
        var (minLook, maxLook) = stage == 7 ? (14, 22) : (7, 28);
        bool stormRetry = stage == 8 && feedback.Length > 0;
        string cut = stage == 7 ? "135" : stormRetry ? "110" : "85";
        string surface = stage == 7 ?
            "On Marsh carry speed between hairpins. Try steering lookahead 18, lead 120, aim near zero and keep clear of the verges. " :
            stormRetry ?
            "On Storm watch for groups of rocks and traffic. Try lookahead 15, offset 92 and lead 88. " :
            stage == 8 ?
            "On Storm stay near 0 between traffic and line up for turbo boosts. Try lookahead 20 and lead 120. " :
            stage is 4 or 5 or 6 ?
            "Try lookahead 18 to 24 and lead 110 to 130 to limit sliding. " :
            "Lead 72 and steering lookahead 14 work on a dry road. ";
        // Waiting for 6200 RPM on the Forest getaway repeatedly
        // cost enough time to miss the second checkpoint.
        int maxUpshift = car.Grid && stage == 1 ? 6100 : 6400;
        var plan = await Ask<DrivingPlan>(preview ?? guest,
            $"Drive Lotus Turbo Challenge 2, stage {stage} of 8. Finish on one credit. Grid previews are 90 neutral fields ahead. Manual transmission, " +
            "Fire accelerates, Up and Down shift. Choose lane, steering response and gear timing. " +
            lane + "Compensation 7 aims up to 84 units " +
            "inside sharp bends. Redline 6528 RPM. On the grid try upshifting near 6000. Select a lateral offset and lead in fields to correct a collision. " +
            "When full steering still slides out, releasing Fire reduces drift immediately. Choose the bend " +
            $"magnitude (sharp, usually 8 to 10 on a 0 to 12 scale) and distance from center (cut, about {cut}) " +
            "to ease off until back in control. Lift sets a separate brief release to test when avoiding hazards. " + surface +
            $"Current x={car.X}, gear {car.Gear + 1}, RPM {car.Rpm}, time {car.Time}, " +
            $"position {car.Position}, sudden speed drops {drops}, time extensions {crossings}. {feedback}",
            Schema(new
            {
                lane = Range(minLane, maxLane), compensation = Range(5, 10), lookAhead = Range(minLook, maxLook), deadband = Range(6, 24),
                upshift = Range(4800, maxUpshift), downshift = Range(2200, 3700),
                offset = Range(minOffset, maxOffset), lead = Range(54, 135), lift = Range(10, 30),
                sharp = Range(7, 11), cut = Range(minCut, maxCut),
                intent = new { type = "string", maxLength = 220 }
            }));
        if (plan.Lane < minLane || plan.Lane > maxLane || plan.Compensation is < 5 or > 10 || plan.LookAhead < minLook || plan.LookAhead > maxLook || plan.Deadband is < 6 or > 24 ||
            plan.Upshift < 4800 || plan.Upshift > maxUpshift || plan.Downshift is < 2200 or > 3700 || plan.Offset < minOffset || plan.Offset > maxOffset ||
            plan.Lead is < 54 or > 135 || plan.Lift is < 10 or > 30 ||
            plan.Sharp is < 7 or > 11 || plan.Cut < minCut || plan.Cut > maxCut)
            throw new InvalidDataException("Invalid driving policy.");
        return plan;
    }

    private sealed record Bend(int Field, byte[] State, StepController Gears);
    private sealed record Correction(byte[] Inputs, byte[] State, StepController Gears, double Score,
        CourseEvents Events, (int Position, int Bend)[]? Road);

    // Compare approaches to a speed loss or a missed pickup. Include the original
    // controls among the alternatives and compare exits at equal times.
    private Correction? Avoid(Machine seed, Bend anchor, DrivingPlan plan, int side, int entry, bool departing,
        bool storm, bool missed)
    {
        int length = route.Count - anchor.Field;
        Correction? best = null;
        // A bad line before a jump can still look fast in midair.
        // Include the landing and try different steering release times.
        // Storm's rock clusters can cost several hits in quick succession.
        // Compare holding a passing lane through the group from the first run.
        int observe = departing || missed ? 74 : storm ? 64 : 22;
        if (missed)
        {
            // Lifting in a bend can cancel the drift that would carry
            // the car across a time capsule. Only replace the approach
            // if the trial banks more time and improves the exit score.
            Evaluate(0, 0, 0);
            var baseline = best!;
            Evaluate(0, 0, 0, accelerate: true);
            return best!.Events.Count > baseline.Events.Count ? best : null;
        }
        (int Shift, int Lift, int Hold)[] trials = storm ?
        [
            (side * plan.Offset, 0, -7), (-side * plan.Offset, 0, -7),
            (side * 175, 0, 44), (-side * 175, 0, 44), (0, 0, 0),
            (side * 55, 0, 5), (-side * 55, 0, 5),
            (side * 150, plan.Lift, 3), (-side * 150, plan.Lift, 3),
            (side * 175, 0, -36), (-side * 175, 0, -36)
        ] : departing ?
        [
            (side * 175, 0, -12), (side * plan.Offset, 0, -70), (0, 0, 0),
            (side * 175, 0, -95), (side * 100, 0, -90), (side * 55, 0, -56),
            (side * 175, plan.Lift, -15), (-side * 98, 0, -5)
        ] :
        [
            (side * plan.Offset, 0, -7), (side * 175, 0, 9), (-side * plan.Offset, 0, -7),
            (0, 0, 0), (side * 85, plan.Lift, -15), (side * 55, 0, 3),
            (-side * 175, 0, 9), (side * 175, plan.Lift, 9)
        ];
        foreach (var (shift, lift, hold) in trials)
            if (Evaluate(shift, lift, hold)) break;
        return best!;

        bool Evaluate(int shift, int lift, int hold, bool accelerate = false)
        {
            using var branch = Fork(seed, anchor.State);
            var gears = anchor.Gears.Fork();
            var car = Car.Read(branch);
            double origin = car.Distance;
            bool motorway = car.Course == 6;
            int target = motorway ? Math.Clamp(plan.Lane + shift, -286, -65)
                : Math.Clamp(plan.Lane + shift, -168, 168);
            int minimum = entry, sum = 0, outside = 0, collisions = 0;
            var events = new CourseEvents();
            byte[] inputs = new byte[length + observe];
            var road = car.Course is 7 or 8 ? new (int, int)[inputs.Length] : null;
            for (int i = 0; i < inputs.Length; i++)
            {
                if (road != null) road[i] = (car.Position, car.Bend);
                int input = plan.Controls(car, gears, i < length + hold ? target : plan.Lane);
                if (i < lift) input &= ~16;
                if (accelerate) input |= 16;
                else if (shift == 0 && i < length && input != route[anchor.Field + i])
                    throw new InvalidDataException("Control trial drifted before correction.");
                inputs[i] = (byte)input;
                Step(branch, input);
                var previous = car;
                car = Car.Read(branch);
                events.Observe(previous, car);
                if (storm && previous.Speed - car.Speed >= 200) collisions++;
                if (i < length - 1) continue;
                sum += car.Speed;
                minimum = Math.Min(minimum, car.Speed);
                outside = Math.Max(outside, Math.Abs(car.X - (motorway ? plan.Lane : 0)));
            }
            int reward = car.Course == 8 ? Math.Clamp(car.Turbo, 0, 500) * 4 : events.Count * 5100;
            double score = reward - 180 * collisions + car.Distance * 400
                + sum / (observe + 1.0) + car.Speed * .7 + minimum * .2
                - Math.Max(0, outside - (motorway ? 102 : car.Course == 4 ? 228 : 170)) * 2;
            if (best == null || score > best.Score) best = new(inputs, Snapshot(branch), gears, score, events, road);
            return collisions == 0 && (events.Count > 0 || plan.Pickups?.Between(origin, car.Distance) != true) &&
                car.Speed > entry - 120 && outside < (motorway ? 100 : car.Course == 4 ? 214 : 168);
        }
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
                var road = new List<(int Position, int Bend)>();
                string feedback = "";
                Capture(guest, $"grid-{stage}");
                for (int attempt = 0; ; attempt++)
                {
                    bool storm = stage == 8;
                    var corners = stage == 7 || storm && attempt > 0
                        ? await CornerPolicy(guest, attempt == 0 ? null : new BendProfile(road), feedback)
                        : null;
                    int next = route.Count, nextReport = route.Count + 1000;
                    int depth = 3;
                    var history = new List<Bend>();
                    DrivingPlan? plan = null;
                    PickupPlan? pickups = null;
                    var survey = new PickupSurvey(stage, attempt);
                    while (Car.Read(guest) is { Racing: true } car)
                    {
                        if (stage is 7 or 8) road.Add((car.Position, car.Bend));
                        if (route.Count >= nextReport)
                        {
                            Report($"Course {stage}, position {car.Position}, time {car.Time}, corrections {drops}");
                            nextReport = route.Count + 1000;
                        }
                        if (route.Count - start >= 42000 || car.Course != stage)
                            throw new InvalidDataException("Lost course timing.");
                        if (plan == null || car.Time > 0 && route.Count >= next)
                        {
                            plan = (await DrivingPolicy(guest, stage, drops, gates.Count - 1, feedback))
                                with { Corners = corners, Pickups = pickups };
                            depth = Math.Clamp((plan.Lead + 12) / 24 + (storm ? 0 : attempt), 3, 6);
                            next = route.Count + 3500;
                            history.Clear();
                        }
                        // A new plan must never change a pending control trial.
                        if (survey.Due(car, gates.Count - 1, out int endPosition))
                        {
                            pickups = await SurveyPickups(guest, plan, gears, endPosition, survey);
                            plan = plan with { Pickups = pickups };
                            history.Clear();
                        }
                        // A close pickup can already be in steering range on the
                        // first field after a survey. Preserve that approach.
                        if (route.Count % 24 == 0 || history.Count == 0 && stage == 7 &&
                            plan.Pickups?.Aim(car, plan.Compensation) != null)
                        {
                            history.Add(new(route.Count, Snapshot(guest), gears.Fork()));
                            if (history.Count > (stage == 7 ? 9 : depth)) history.RemoveAt(0);
                        }
                        int input = plan.Controls(car, gears, plan.Lane);
                        Step(guest, input);
                        route.Add((byte)input);
                        var after = Car.Read(guest);
                        // In the air the game can ignore steering while a bend
                        // carries the car off the track. Look back to takeoff.
                        int offset = Math.Abs(after.X - plan.Lane);
                        var events = new CourseEvents();
                        events.Observe(car, after);
                        bool departing = stage == 7 && after.Speed > 2750 &&
                            (offset > 226 || offset >= 173 && Math.Abs(after.Steering) <= 8 && Math.Abs(after.Bend) >= 8);
                        bool hazard = departing || car.Speed - after.Speed >= 220;
                        bool missed = !hazard && stage == 7 && plan.Pickups?.Passed(car.Distance, after.Distance) == true;
                        if ((hazard || missed) && history.Count >= 3 && after.CanCorrect(car, gates.Count - 1))
                        {
                            var anchor = history[departing ? 0 : Math.Max(0, history.Count - depth)];
                            int side = after.X < (stage is 6 or 7 ? plan.Lane : 0) ? 1 : -1;
                            var best = Avoid(seed, anchor, plan, side, car.Speed, departing, storm, missed);
                            if (best != null)
                            {
                                drops++;
                                if (best.Road != null)
                                {
                                    int replaced = route.Count - anchor.Field;
                                    road.RemoveRange(road.Count - replaced, replaced);
                                    road.AddRange(best.Road);
                                }
                                guest.Dispose();
                                guest = Fork(seed, best.State);
                                route.RemoveRange(anchor.Field, route.Count - anchor.Field);
                                route.AddRange(best.Inputs);
                                gears = best.Gears;
                                history.Clear();
                                events = best.Events;
                            }
                        }
                        if ((route.Count & 3) == 0) Show(guest);
                        if (events.Collected != null)
                        {
                            string reward = stage == 8 ? "turbo" : "time capsule";
                            foreach (int position in events.Collected) Report($"Collected {reward} near {position}");
                            history.Clear();
                        }
                        if (events.Gate)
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
                    // Time lost at early hairpins or rock clusters can be
                    // decisive several checkpoints later. Revisit those too.
                    int index = stage switch
                    {
                        7 => attempt == 0 && gates.Count >= 3 ? 1 : 0,
                        8 => attempt == 0 && gates.Count >= 4 ? 2 : 0,
                        _ => Math.Max(0, gates.Count - 2 - attempt)
                    };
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
                    int input = ResultInput(stage, wait);
                    Step(guest, input);
                    route.Add((byte)input);
                    if (wait % 8 == 0) Show(guest);
                    if (wait == 150 || wait % 500 == 0) Capture(guest, $"result-{stage}");
                    if (stage == 8 && wait == EndingFields) break;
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
