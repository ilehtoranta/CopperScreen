#if COPPERPLAY_FEEDBACK
using CopperPlay;
using CopperScreen;
using static CopperScreen.FeedbackRecording;
using Machine = CopperMod.Amiga.Lightweight.LightweightA500Machine;

internal sealed partial class FeedbackCommand
{
    private sealed record Attack(string Steer, string Jump, int FirePeriod);
    private sealed record BattlePlan(int Distance, int Height, Attack[] Moves, string? Intent = null);
    private readonly record struct BattlePose(int Field, Actor Player, Guardian Enemy);
    private sealed record Volley(byte[] State, byte[] Inputs, BattlePose Pose)
    {
        internal int Health => Pose.Enemy.Health;
        internal BattlePlan? Menu { get; set; }
    }

    private async Task<BattlePlan> BattlePolicy(Machine guest, int? stuck = null)
    {
        string context = stuck == null ? "The preview is 165 neutral fields ahead. Start moving as soon as the guardian spawns. " :
            $"Health has stalled at {stuck}. Review the new image and change approach, direction and shot timing. ";
        var policy = await Ask<BattlePlan>(guest,
            "Defeat the Rainbow Islands guardian without losing a life. Aim rainbows and avoid contact. " + context +
            "Favor rapid fire at period 8 to 12, three different running shots, jumps, retreat and seek. Select a firing distance, vertical offset (positive is below the guardian) and an ordered menu of " +
            "different attacks. The playfield is 320 units across, reach is about 55, jumps peak after 20 fields. " +
            "Toward and away run horizontally, hold stays still and seek stops within firing range. " +
            "Fire period includes release. Local trials compare damage dealt and reject deaths.",
            Schema(new
            {
                distance = Range(25, 70), height = Range(-55, 55),
                moves = new
                {
                    type = "array", minItems = 5, maxItems = 7,
                    items = Schema(new
                    {
                        steer = Choice("toward", "away", "hold", "seek"),
                        jump = Choice("yes", "no"), firePeriod = Range(6, 20)
                    })
                },
                intent = new { type = "string", maxLength = 220 }
            }));
        if (policy.Distance is < 25 or > 70 || policy.Height is < -55 or > 55 ||
            policy.Moves is not { Length: >= 5 and <= 7 } || policy.Moves.Any(p => p == null ||
                p.Steer is not ("toward" or "away" or "hold" or "seek") || p.Jump is not ("yes" or "no") ||
                p.FirePeriod is < 6 or > 20))
            throw new InvalidDataException("Invalid attack library.");
        return policy with { Moves = policy.Moves.Distinct().ToArray() };
    }

    private Rollout<Volley>? AttackTrial(Machine seed, Volley start, int player, int boss, BattlePlan plan, int index,
        HashSet<BattlePose> blocked)
    {
        using var candidate = Fork(seed, start.State);
        var target = Guardian.Read(candidate, boss);
        var actor = Actor.Read(candidate, player);
        int side = target.X >= actor.X ? 1 : -1;
        var move = plan.Moves[index % plan.Moves.Length];
        int variant = index / plan.Moves.Length;
        int delay = variant == 1 ? 4 : 0;
        var inputs = new List<byte>(32);
        var enemy = target;
        for (int i = 0; i < 32; i++)
        {
            // A fast guardian can cross the player within one volley.
            // Compare holding the original line with tracking it in flight.
            var aim = variant == 2 ? enemy : target;
            if (variant == 2) side = aim.X >= actor.X ? 1 : -1;
            int direction = move.Steer switch
            {
                "away" => -side,
                "hold" => 0,
                "seek" when Math.Abs(aim.X - actor.X) <= plan.Distance => 0,
                _ => side
            };
            int input = direction == 0 ? 0 : direction == 1 ? 8 : 4;
            if (move.Jump == "yes" && i >= delay && i < delay + 12) input |= 1;
            if (i >= delay && (i - delay) % move.FirePeriod < move.FirePeriod / 2) input |= 16;
            Step(candidate, input);
            inputs.Add((byte)input);
            actor = Actor.Read(candidate, player);
            if (actor.Handler == 0) return null;
            enemy = Guardian.Read(candidate, boss);
            if (enemy.Health < 0) return null;
            if (enemy.Health == 0) break;
        }
        // A different fire pattern can reproduce the same trap. Compare
        // both positions and health at the same instant in the fight.
        var pose = new BattlePose(route.Count + inputs.Count, actor, enemy);
        if (enemy.Health > 0 && blocked.Contains(pose)) return null;
        int gap = Math.Abs(actor.X - enemy.X), rise = actor.Y - enemy.Y;
        double score = (target.Health - enemy.Health) * 1000 - Math.Abs(gap - plan.Distance)
            - Math.Abs(rise - plan.Height) * .55 - (gap < 32 && Math.Abs(rise) < 36 ? 130 : 0);
        return new(new(Snapshot(candidate), inputs.ToArray(), pose), score, enemy.Health == 0);
    }

    private async Task<(byte[] State, bool Cleared)> Battle(Machine seed, byte[] entry, int player)
    {
        using var intro = Fork(seed, entry);
        // The guardian exists while the arena scrolls into view. Waiting
        // for the health bar can already put the player in a death animation.
        int boss = -1;
        for (int i = 0; i < 240 && boss < 0; i++)
        {
            Step(intro, 0);
            route.Add(0);
            if (Actor.Read(intro, player).Hit) return (Snapshot(intro), false);
            boss = Guardian.Find(intro);
        }
        if (boss < 0) return (Snapshot(intro), false);
        Capture(intro, "guardian");
        BattlePlan plan;
        using (var preview = LookAhead(intro, 165))
            plan = await BattlePolicy(preview);
        var first = new BattlePose(route.Count, Actor.Read(intro, player), Guardian.Read(intro, boss));
        var blocked = new HashSet<BattlePose>();
        var search = new RolloutSearch<Volley>(new(Snapshot(intro), [], first), 10);
        int reviseAt = 130, lowest = first.Enemy.Health;
        while (!search.Terminal)
        {
            if (search.Rewinds >= 70 || search.Trials >= 1800) return (search.Current.State, false);
            if (search.Trials >= reviseAt && search.Current.Menu == null)
            {
                using var stalled = Fork(seed, search.Current.State);
                plan = await BattlePolicy(stalled, search.Current.Health);
                reviseAt = search.Trials + 130;
            }
            var menu = search.Current.Menu ??= plan;
            if (search.Advance(menu.Moves.Length * 3,
                (origin, index) => AttackTrial(seed, origin, player, boss, menu, index, blocked),
                (tries, score) => score > 0 || tries >= 4 && score > -100 || tries >= 7, cancel))
            {
                route.AddRange(search.Current.Inputs);
                int remaining = search.Current.Health;
                if (remaining < lowest)
                {
                    lowest = remaining;
                    reviseAt = search.Trials + 130;
                    Report($"Guardian health {remaining}");
                }
                continue;
            }
            var failed = search.Current;
            if (!search.Rewind()) return (failed.State, false);
            blocked.Add(failed.Pose);
            route.RemoveRange(route.Count - failed.Inputs.Length, failed.Inputs.Length);
        }
        return (search.Current.State, true);
    }
}
#endif
