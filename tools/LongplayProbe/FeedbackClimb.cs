#if COPPERPLAY_FEEDBACK
using CopperPlay;
using CopperScreen;
using static CopperScreen.FeedbackRecording;
using Machine = CopperMod.Amiga.Lightweight.LightweightA500Machine;

internal sealed partial class FeedbackCommand
{
    private sealed record Maneuver(int JumpAt, int FireAt, int Period);
    private sealed record ClimbPlan(int Left, int Right, string Direction, Maneuver[] Moves, string Intent);
    private readonly record struct Pose(int Field, int X, int Y, int Mode);
    private sealed record Landing(byte[] State, int Facing, byte[] Inputs, int Top, int Stale, Actor Player)
    {
        // A stored state must keep its menu indices if the next attempt
        // changes the policy. Only new landings inherit the revised plan.
        internal ClimbPlan? Menu { get; set; }
    }

    private async Task<ClimbPlan> ClimbingPolicy(Machine guest, int round, Landing? stuck = null)
    {
        using var preview = stuck == null ? LookAhead(guest, 36) : null;
        string context = stuck == null
            ? "Preview is 36 neutral fields ahead. Prefer three staggered run-only patterns then jumping shots. "
            : $"The last plan stalled near x={stuck.Player.X}, y={stuck.Player.Y}, top={stuck.Top}. " +
              "Inspect the current image. Vary shot timing, try a short delayed jump, and use both directions. " +
              "You may put a jumping attack first. The search can turn at the apex, " +
              "wait for a shot to form or stop briefly on a narrow arc. Include a shot around field 19. ";
        var policy = await Ask<ClimbPlan>(preview ?? guest,
            $"Play Amiga Rainbow Islands round {round}. " + context + "Reach the goal alive. Plan a library of climbing and " +
            "attack maneuvers. Running speed 1.5 units per PAL field. A jump rises 50 units in 20 fields, then falls. " +
            "Walk up successive rainbows by firing every 10 fields. Try a running shot, " +
            "then try an immediate jump with a shot after 12 fields and another at the apex. Give distinct timings. JumpAt -1 means run, 0 jumps now. FireAt delays the first shot. " +
            "Period includes release. Choose early reversal boundaries for x range 0..300. " +
            "Local trials will test both directions with immediate and delayed movement and reject unsafe landings.",
            Schema(new
            {
                left = Range(65, 103), right = Range(190, 235), direction = Choice("left", "right"),
                intent = new { type = "string", maxLength = 220 },
                moves = new
                {
                    type = "array", minItems = 5, maxItems = 7,
                    items = Schema(new { jumpAt = Range(-1, 20), fireAt = Range(0, 22), period = Range(8, 28) })
                }
            }));
        if (policy.Left is < 65 or > 103 || policy.Right is < 190 or > 235 ||
            policy.Direction is not ("left" or "right") || policy.Moves is not { Length: >= 5 and <= 7 } ||
            policy.Moves.Any(p => p == null || p.JumpAt is < -1 or > 20 || p.FireAt is < 0 or > 22 || p.Period is < 8 or > 28))
            throw new InvalidDataException("Invalid maneuver library.");
        return policy with { Moves = policy.Moves.Distinct().ToArray() };
    }

    private Rollout<Landing>? TryClimb(Machine seed, int player, ClimbPlan plan, Landing origin, int index,
        HashSet<Pose> blocked)
    {
        using var trial = Fork(seed, origin.State);
        var before = origin.Player;
        int facing = before.X <= plan.Left ? 8 : before.X >= plan.Right ? 4 : origin.Facing;
        if (index % 2 != 0) facing = 12 - facing;
        if (facing == 4 && before.X < 40 || facing == 8 && before.X > 260) return null;
        var move = plan.Moves[index / 2 % plan.Moves.Length];
        // At the lip of an arc, keep the same shot but let the player
        // rise or the rainbow form before committing to the reversal.
        int variant = index / (plan.Moves.Length * 2);
        int delay = variant == 1 ? (move.JumpAt < 0 ? 5 : 10) : 0;
        bool reverse = variant == 3 && move.JumpAt >= 0;
        int length = variant == 2 ? 12 : move.JumpAt < 0 ? 34 : 42 + move.JumpAt;
        var inputs = new List<byte>(length);
        var after = before;
        for (int i = 0; i < length; i++)
        {
            int buttons = i >= delay && (variant != 2 || i < 5) ? facing : 0;
            if (reverse && i < move.JumpAt + 11) buttons = 12 - facing;
            if (variant == 3 && move.JumpAt < 0 && i > move.FireAt + 6) buttons = 0;
            if (move.JumpAt >= 0 && i >= move.JumpAt && i < move.JumpAt + 12) buttons |= 1;
            if (i >= move.FireAt && (i - move.FireAt) % move.Period < move.Period / 2) buttons |= 16;
            Step(trial, buttons);
            inputs.Add((byte)buttons);
            after = Actor.Read(trial, player);
            if (after.Hit || after.Flags is not (256 or 768) || after.X is < -32 or > 340) return null;
            if (after.Transition) break;
            // Ending every trial after 15 fields discards a planned
            // apex shot. Keep one early-turn variant and let the others
            // finish the first pulse before considering an airborne turn.
            if (move.JumpAt >= 0 && i >= move.JumpAt + 14 && after.Mode is 3 or 4 && after.Y < before.Y - 32 &&
                (variant == 1 || i >= move.FireAt + move.Period / 2))
                break;
            if (i > 20 && after.Mode == 5 && after.Y > before.Y + 50) return null;
            if (i >= 16 && (move.JumpAt < 0 || i > move.JumpAt + 17) &&
                after.Mode is 1 or 2 or 6 && after.Y <= before.Y - 26) break;
            if (i > move.JumpAt + 32 && after.Mode is 1 or 2) break;
        }

        // Different fire timings often lead to the same failed landing.
        // Match time too, since the hazards move independently.
        if (!after.Transition && blocked.Contains(new(route.Count + inputs.Count, after.X, after.Y, after.Mode)))
            return null;
        double score = before.Y - after.Y - (after.Supported ? 0 : 22)
            + Math.Min(45, Math.Abs(after.X - before.X)) * .06 -
            (after.X is < 24 or > 270 ? 75 : after.X is < 48 or > 250 ? 14 : 0);
        if (!after.Transition && score < -40) return null;
        int stale = after.Y < origin.Top ? 0 : origin.Stale + 1;
        return new(new(Snapshot(trial), facing, inputs.ToArray(), Math.Min(origin.Top, after.Y), stale, after),
            score, after.Transition);
    }

    private async Task<(byte[] State, bool Cleared)> Ascent(Machine seed, Machine initial, int round, int player)
    {
        var plan = await ClimbingPolicy(initial, round);
        var first = Actor.Read(initial, player);
        int nextReport = simulated + 2000, reviseAt = 10, high = first.Y, depth = 3;
        var blocked = new HashSet<Pose>();
        var search = new RolloutSearch<Landing>(
            new(Snapshot(initial), plan.Direction == "left" ? 4 : 8, [], first.Y, 0, first), 16);

        bool Back()
        {
            var landing = search.Current;
            if (!search.Rewind()) return false;
            var pose = landing.Player;
            blocked.Add(new(route.Count, pose.X, pose.Y, pose.Mode));
            int undo = landing.Inputs.Length;
            route.RemoveRange(route.Count - undo, undo);
            return true;
        }

        while (!search.Terminal)
        {
            if (simulated >= nextReport)
            {
                Report($"Round {round}, top {search.Current.Top}, {search.Rewinds} rewinds");
                nextReport = simulated + 2000;
            }
            if (search.Rewinds > 110 || search.Trials > 4500)
                return (search.Current.State, false);
            if (search.Current.Top <= high - 36)
            {
                high = search.Current.Top;
                reviseAt = search.Rewinds + 10;
                depth = 3;
            }
            if (search.Rewinds >= reviseAt)
            {
                // A new shot at the same dead end often arrives too late.
                // Reopen the approach and exclude the failed branch. Keep
                // the original menu on retained states for stable indices.
                int count = 0;
                while (count < depth && Back()) count++;
                Report($"Round {round}, replanning {count} landings earlier");
                using var start = Fork(seed, search.Current.State);
                plan = await ClimbingPolicy(start, round, search.Current);
                reviseAt = search.Rewinds + 10;
                depth = Math.Min(12, depth * 2);
            }
            var menu = search.Current.Menu ??= plan;
            int stale = search.Current.Stale;
            // When normal approaches fail, allow a shorter run and
            // release before committing to a long exposed traverse.
            int variants = search.Rewinds >= 10 ? 8 : search.Rewinds >= 5 ? 6 : 4;
            if (stale <= 5 && search.Advance(variants * menu.Moves.Length,
                (origin, index) => TryClimb(seed, player, menu, origin, index, blocked),
                (tested, score) => score >= 20 || tested >= 2 && score >= -3 && stale < 2 ||
                    tested >= 4 && score >= -5 && stale < 4, cancel))
            {
                route.AddRange(search.Current.Inputs);
            }
            else if (!Back()) return (search.Current.State, false);
        }
        return (search.Current.State, true);
    }

    private async Task<byte[]> Climb(Machine seed, int firstRound)
    {
        var state = Snapshot(seed);
        for (int round = firstRound; round <= through; round++)
        {
            int boundary = route.Count;
            byte[] arrival;
            for (int attempt = 0; ; attempt++)
            {
                using var initial = Fork(seed, state);
                // Vary the opening timing to meet moving hazards in a
                // different phase on a retry. Never undo usage or field cost.
                for (int wait = 0; wait < attempt * 7; wait++)
                {
                    Step(initial, 0);
                    route.Add(0);
                }
                int player = Player(initial);
                if (player < 0 || RoundNumber(initial) != round)
                    throw new InvalidDataException("Expected an active climber.");
                Capture(initial, $"round-{round}-try-{attempt + 1}");
                var result = await Ascent(seed, initial, round, player);
                if (result.Cleared && round % 4 == 0) result = await Battle(seed, result.State, player);
                if (result.Cleared)
                {
                    arrival = result.State;
                    break;
                }
                if (attempt == 2) return result.State;
                Report($"Retrying round {round}");
                route.RemoveRange(boundary, route.Count - boundary);
            }

            using var transition = Fork(seed, arrival);
            int limit = round % 4 == 0 ? 4400 : 2000;
            for (int i = 1; i <= limit; i++)
            {
                Step(transition, 0);
                route.Add(0);
                if (i % 300 == 0) Capture(transition, $"transition-{round}");
                if (round == 28)
                {
                    if (i == 1800) break;
                }
                else if (i > 200 && RoundNumber(transition) == round + 1 &&
                    Player(transition) >= 0) break;
                if (i == limit) return Snapshot(transition);
            }
            state = Snapshot(transition);
            Advance(round, state);
        }
        return state;
    }
}
#endif
