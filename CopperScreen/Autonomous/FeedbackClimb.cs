#if COPPERPLAY_FEEDBACK
using CopperPlay;
using static CopperScreen.FeedbackRecording;
using Machine = CopperMod.Amiga.Lightweight.LightweightA500Machine;

namespace CopperScreen;

internal sealed partial class FeedbackDriver
{
    private sealed record ClimbPlan(int Left, int Right, string Direction, Maneuver[] Moves, string? Intent = null);
    private readonly record struct Pose(int Field, int X, int Y, int Mode);
    private sealed record Landing(byte[] State, int Facing, byte[] Inputs, int Top, int Stale, Actor Player)
    {
        // A stored state must keep its menu indices if the next attempt
        // changes the policy. Only new landings inherit the revised plan.
        internal ClimbPlan? Menu { get; set; }
        internal Dictionary<int, Pose> Destinations { get; } = [];
        internal List<byte[]> Fatal { get; } = [];
    }

    private async Task<ClimbPlan> ClimbingPolicy(Machine guest, int round, int elapsed, Landing? stuck = null)
    {
        int delay = ClimbPreview(elapsed);
        using var preview = delay > 0 ? LookAhead(guest, delay) : null;
        string context = stuck == null
            ? $"Preview is {delay} neutral fields ahead. Put sustained jump shots first, jumping immediately and firing at fields 0 or 12. " +
              "In a crowded field consider starting left and turning inward early. "
            : $"The last plan stalled near x={stuck.Player.X}, y={stuck.Player.Y}, top={stuck.Top}. " +
              (delay > 0 ? $"The preview is {delay} neutral fields after this position. " : "Inspect the current image. ") +
              "Vary shot timing, try a short delayed jump, and use both directions. " +
              "Include a sustained jump firing at 0, and a delayed shot at 12. The search can turn at the apex, " +
              "wait for a shot to form or stop briefly on a narrow arc. Include a shot around field 19. ";
        var policy = await Ask<ClimbPlan>(preview ?? guest,
            $"Play Amiga Rainbow Islands round {round}. " + context + "Reach the goal alive. Plan a library of climbing and " +
            "attack maneuvers. Keep holding Up while repeatedly firing every 10 fields to spring off the next rainbow. " +
            "This can gain up to 2 vertical units per PAL field. Try an immediate jumping attack and then a shot after 12 fields. " +
            "Give distinct timings, include a running shot. JumpAt -1 means run, 0 holds Up now. FireAt delays the first shot. " +
            "Period includes release. Choose reversal boundaries for x range 0..300. " +
            "With triple rainbows try reversing near x=108 and x=182 to leave space to shoot. " +
            "Local trials will test both directions with immediate and delayed movement and reject unsafe landings.",
            Schema(new
            {
                left = Range(65, 120), right = Range(168, 235), direction = Choice("left", "right"),
                intent = new { type = "string", maxLength = 220 },
                moves = new
                {
                    type = "array", minItems = 5, maxItems = 7,
                    items = Schema(new { jumpAt = Range(-1, 20), fireAt = Range(0, 22), period = Range(8, 28) })
                }
            }));
        if (policy.Left is < 65 or > 120 || policy.Right is < 168 or > 235 ||
            policy.Direction is not ("left" or "right") || policy.Moves is not { Length: >= 5 and <= 7 } ||
            policy.Moves.Any(p => p == null || p.JumpAt is < -1 or > 20 || p.FireAt is < 0 or > 22 || p.Period is < 8 or > 28))
            throw new InvalidDataException("Invalid maneuver library.");
        return policy with { Moves = policy.Moves.Distinct().ToArray() };
    }

    private Rollout<Landing>? TryClimb(Machine seed, int player, ClimbPlan plan, Landing origin, int index,
        HashSet<Pose> blocked)
    {
        // A retained node has a stable menu. Skip a known bad destination
        // without repeating all the fields that led to it.
        if (origin.Destinations.TryGetValue(index, out var previous) && blocked.Contains(previous)) return null;
        var before = origin.Player;
        int facing = before.X <= plan.Left ? 8 : before.X >= plan.Right ? 4 : origin.Facing;
        if (index % 2 != 0) facing = 12 - facing;
        if (facing == 4 && before.X < 40 || facing == 8 && before.X > 260) return null;
        var move = plan.Moves[index / 2 % plan.Moves.Length];
        var approach = (Approach)(index / (plan.Moves.Length * 2));
        bool spring = move.Sustained(approach);
        int length = move.Length(approach);
        foreach (var crash in origin.Fatal)
            if (move.Repeats(approach, facing, crash)) return null;
        using var trial = Fork(seed, origin.State);
        Show(trial);
        var inputs = new List<byte>(length);
        var after = before;
        for (int i = 0; i < length; i++)
        {
            int buttons = move.Buttons(approach, facing, i);
            Step(trial, buttons);
            inputs.Add((byte)buttons);
            after = Actor.Read(trial, player);
            if (after.Hit || after.Flags is not (256 or 768) || after.X is < -32 or > 340)
            {
                if (inputs.Count <= Maneuver.ShortFields) origin.Fatal.Add(inputs.ToArray());
                return null;
            }
            if (after.Transition) break;
            // A sustained jump can gain several platforms in one run.
            // Reassess the heading every 40 units without releasing Up.
            // For a low jump finish the planned shot before turning.
            if (spring && i >= move.JumpAt + 19 && after.Mode == 3 && after.Y <= before.Y - 40) break;
            if (!spring && move.JumpAt >= 0 && i >= move.JumpAt + 14 && after.Mode is 3 or 4 && after.Y < before.Y - 32 &&
                i >= move.FireAt + move.Period / 2)
                break;
            if (i > 20 && after.Mode == 5 && after.Y > before.Y + 50) return null;
            if (i >= 16 && (move.JumpAt < 0 || i > move.JumpAt + 17) &&
                after.Mode is 1 or 2 or 6 && after.Y <= before.Y - 26) break;
            if (i > move.JumpAt + 32 && after.Mode is 1 or 2) break;
        }

        // Different fire timings often lead to the same failed landing.
        // Match time too, since the hazards move independently.
        if (!after.Transition)
        {
            var destination = new Pose(route.Count + inputs.Count, after.X, after.Y, after.Mode);
            origin.Destinations[index] = destination;
            if (blocked.Contains(destination)) return null;
        }
        double score = before.Y - after.Y - (after.Supported || after.Mode == 3 && spring ? 0 : 22)
            + Math.Min(45, Math.Abs(after.X - before.X)) * .06 -
            (after.X is < 24 or > 270 ? 75 : after.X is < 48 or > 250 ? 14 : 0);
        if (!after.Transition && score < -40) return null;
        // A sixth consecutive move without height gain has no legal
        // continuation under this search budget. Eliminate it before
        // committing, so it cannot waste a rewind or displace good history.
        int stale = after.Y < origin.Top ? 0 : origin.Stale + 1;
        if (stale > 5 && !after.Transition) return null;
        // A goal and a hit can produce the same first reading. Preserve
        // the exact state at arrival, then test only the disposable copy.
        byte[] state = Snapshot(trial);
        if (after.Transition && !CheckArrival(trial, player, after)) return null;
        return new(new(state, facing, inputs.ToArray(), Math.Min(origin.Top, after.Y), stale, after),
            score, after.Transition);
    }

    private bool CheckArrival(Machine trial, int player, Actor arrival) =>
        arrival.SurvivesTransition(() =>
        {
            Step(trial, 0);
            return Actor.Read(trial, player);
        });

    private async Task<(byte[] State, bool Cleared)> Ascent(Machine seed, Machine initial, int round, int player)
    {
        int opening = route.Count;
        var plan = await ClimbingPolicy(initial, round, 0);
        var first = Actor.Read(initial, player);
        int nextReport = simulated + 2000, reviseAt = 4, high = first.Y, depth = 9;
        var blocked = new HashSet<Pose>();
        var search = new RolloutSearch<Landing>(
            new(Snapshot(initial), plan.Direction == "left" ? 4 : 8, [], first.Y, 0, first), 20);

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
                reviseAt = search.Rewinds + 4;
                depth = 9;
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
                plan = await ClimbingPolicy(start, round, route.Count - opening, search.Current);
                reviseAt = search.Rewinds + 4;
                depth = Math.Min(20, depth * 2);
            }
            var menu = search.Current.Menu ??= plan;
            int stale = search.Current.Stale;
            // When normal approaches fail, allow a shorter run and
            // release before committing to a long exposed traverse.
            int variants = search.Rewinds >= 12 ? 8 : search.Rewinds >= 4 ? 6 : 4;
            if (search.Advance(variants * menu.Moves.Length,
                (origin, index) => TryClimb(seed, player, menu, origin, index, blocked),
                (tested, score) => score >= 20 || tested >= 2 && score >= -3 && stale < 2 ||
                    tested >= 4 && score >= -5 && stale < 4 || tested >= 10 && score >= 1, cancel))
                route.AddRange(search.Current.Inputs);
            else if (!Back()) return (search.Current.State, false);
        }
        return (search.Current.State, true);
    }

    private (byte[] State, bool Cleared) FinishRound(Machine seed, byte[] arrival, int round)
    {
        using var transition = Fork(seed, arrival);
        int limit = round % 4 == 0 ? 4400 : 2000;
        for (int i = 1; i <= limit; i++)
        {
            Step(transition, 0);
            route.Add(0);
            if (i % 8 == 0) Show(transition);
            if (i % 300 == 0) Capture(transition, $"transition-{round}");
            if (round == 28 ? i == FinalRainbowFields :
                i > 200 && RoundNumber(transition) == round + 1 && Player(transition) >= 0)
                return (Snapshot(transition), true);
        }
        // If the game restarted this round, use the same bounded retry
        // as a failed climb. No intermediate state becomes a checkpoint.
        return (Snapshot(transition), false);
    }

    private async Task<byte[]> Climb(Machine seed, int firstRound)
    {
        var state = Snapshot(seed);
        for (int round = firstRound; round <= through; round++)
        {
            int boundary = route.Count;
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
                if (result.Cleared) result = FinishRound(seed, result.State, round);
                if (result.Cleared)
                {
                    state = result.State;
                    Advance(round, state);
                    break;
                }
                if (attempt == 2) return result.State;
                Report($"Retrying round {round}");
                route.RemoveRange(boundary, route.Count - boundary);
            }
        }
        return state;
    }
}
#endif
