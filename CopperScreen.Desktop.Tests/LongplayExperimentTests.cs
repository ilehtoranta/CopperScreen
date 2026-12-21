using CopperScreen;

namespace CopperScreen.Tests;

public sealed class LongplayExperimentTests
{
    [Fact]
    public void ShortSearchCoversTimingAimAndDurationAndMatchesRelease()
    {
        GameLongplayAction[] seed = [new("mouse","move",3,10,20), new("mouse","left",5), new("wait","",24)];
        var plans = TrialVariants.Generate(seed).Take(8).ToArray();
        Assert.Contains(plans, p => p[0].X != 10);
        Assert.Contains(plans, p => p.Length > seed.Length);
        Assert.Contains(plans, p => p[TrialVariants.Target(p)].Frames != 5);
        foreach (var actions in plans)
        {
            var control = TrialVariants.Control(actions);
            Assert.Equal(actions.Sum(a => a.Frames + 1), control.Sum(a => a.Frames + 1));
            Assert.Equal(actions[0], control[0]);
            Assert.Equal(actions[^1], control[^1]);
            Assert.Equal(-1, TrialVariants.Target(control));
        }
    }

    [Theory]
    [InlineData("key", "Return")]
    [InlineData("joystick", "fire")]
    public void ControlRemovesOnlyTheLastActiveInput(string kind, string control)
    {
        GameLongplayAction[] seed = [new(kind, control, 6)];
        var variants = TrialVariants.Generate(seed).Take(6).ToArray();
        Assert.Equal(6, variants.Length);
        foreach (var variant in variants)
        {
            Assert.True(LongplayTrialPlan.ValidActions(variant, true));
            var sham = TrialVariants.Control(variant);
            Assert.All(sham, a => Assert.Equal("wait", a.Kind));
            Assert.Equal(variant.Sum(a => a.Frames + 1), sham.Sum(a => a.Frames + 1));
        }
    }

    [Fact]
    public void StableRegionsAndTransientMotionAreDistinctFromMatchedAnimation()
    {
        int[] zero = new int[640 * 400], changed = new int[zero.Length];
        Array.Fill(changed, 1, 21, 10);
        var stable = TrialEffect.Compare(changed, zero, changed, zero, changed, zero);
        var delayed = TrialEffect.Compare(zero, zero, changed, zero, changed, zero);
        var motion = TrialEffect.Compare(changed, zero, zero, zero, zero, zero);
        var same = TrialEffect.Compare(zero, zero, changed, changed, zero, zero);
        Assert.Equal(10, stable.Persistent);
        Assert.Equal(1, Assert.Single(stable.PossibleCounterTiles));
        Assert.Equal(0, delayed.Immediate);
        Assert.Equal(10, delayed.Delayed);
        Assert.Equal(10, motion.Moving);
        Assert.Equal(0, same.Interest);
        Assert.False(stable.Similar(motion));
        Assert.True(delayed.Interest > same.Interest);
    }

    [Fact]
    public void ReplayedEvidenceIsDeduplicatedAndMissedInputsAreInconclusive()
    {
        LongplayTrialNote note = new(0, [new("joystick","fire",3)], "flash", "confirmed", "Energy drops from 20 to 19");
        var lessons = RecordedTest.Learn([new("A", note), new("A", note),
            new("B", note with { Verdict = "failed", Evidence = "unchanged" }),
            new("C", note with { Verdict = "failed", NoClickEffect = true })]);
        var lesson = Assert.Single(lessons, h => h.Prediction == "flash");
        Assert.Equal((1,1,1), (lesson.Confirmed, lesson.Failed, lesson.Uncertain));
        Assert.Equal(.5, lesson.Confidence);
        Assert.Equal(("Energy","19"), Assert.Single(RecordedTest.Readings(note.Evidence)));
    }

    [Fact]
    public void ResourceUseAloneDoesNotImplyTheExpectedEffect()
    {
        LongplayTrialNote first = new(0, [new("joystick","fire",3)], "flash", "confirmed", "Energy drops from 20 to 19");
        var second = first with { Expected = "spark", Verdict = "failed", Evidence = "Energy falls from 15 to 14" };
        var hypotheses = RecordedTest.Learn([new("A", first), new("B", second)]);
        var lesson = Assert.Single(hypotheses, h => h.Prediction.StartsWith("When Energy"));
        Assert.Equal((1,1), (lesson.Confirmed, lesson.Failed));
    }

    [Fact]
    public void FrontierRetainsSiblingsAndSkipsVisitedAndUnrelatedNodes()
    {
        GameLongplayAction action = new("key","Return",3);
        LongplayTrialNote note = new(1, [action], "flash", "confirmed", "visible");
        GameLongplayJournal Journal(string first) => new("goal", "", "", "", null, null, "origin",
            [new(action, first), new(action, "end")], 28, 3, 2, 0, TrialMemory: [note]);
        GameLongplayJournal[] runs = [Journal("a"), Journal("b"), Journal("c") with { Goal = "other" }, Journal("a"),
            Journal("d") with { Context = new("", "prior player instruction", []) }];
        var nodes = StrategyNode.Rank(runs, new HashSet<string>());
        Assert.Equal(2, nodes.Length);
        var remaining = Assert.Single(StrategyNode.Rank(runs, new HashSet<string> { nodes[0].Prefix }));
        Assert.Equal(nodes[1], remaining);
    }
}
