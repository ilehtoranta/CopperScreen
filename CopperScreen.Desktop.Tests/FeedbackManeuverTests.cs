using static CopperScreen.FeedbackDriver;

namespace CopperScreen.Tests;

public sealed class FeedbackManeuverTests
{
    [Fact]
    public void ReplanningDuringTheFadeOnlyPreviewsTheRemainingFields()
    {
        Assert.Equal(36, ClimbPreview(0));
        Assert.Equal(24, ClimbPreview(Maneuver.ShortFields));
        Assert.Equal(1, ClimbPreview(35));
        Assert.Equal(0, ClimbPreview(36));
        Assert.Equal(0, ClimbPreview(1400));
    }

    [Fact]
    public void AShortRetreatCanTurnIntoAJumpingShot()
    {
        Assert.Equal(3, Attack.Variants(5));
        Assert.Equal(4, Attack.Variants(4));
        Assert.Equal(4, Attack.Variants(1));
        Assert.Equal(3, (int)VolleyMode.Short);
        Assert.Equal(12, Attack.Length(VolleyMode.Short));
        var retreat = new Attack("away", "no", 10);
        var jump = new Attack("toward", "yes", 8);
        for (int i = 0; i < Attack.Length(VolleyMode.Short); i++)
        {
            int buttons = retreat.Buttons(VolleyMode.Short, i, -1, 33, 48);
            Assert.Equal(8 | (i % 10 < 5 ? 16 : 0), buttons);
            Assert.Equal(retreat.Buttons(VolleyMode.Fixed, i, -1, 33, 48), buttons);
        }
        Assert.Equal(21, jump.Buttons(VolleyMode.Fixed, 0, -1, 40, 48));
        Assert.Equal(5, jump.Buttons(VolleyMode.Fixed, 4, -1, 40, 48));
        Assert.Equal(21, jump.Buttons(VolleyMode.Fixed, 8, -1, 40, 48));
    }

    [Fact]
    public void DelayedFireAndSeekingKeepTheirOriginalTiming()
    {
        var shot = new Attack("seek", "yes", 9);
        foreach (var mode in new[] { VolleyMode.Fixed, VolleyMode.Delayed, VolleyMode.Tracking })
            Assert.Equal(32, Attack.Length(mode));
        Assert.Equal(4, shot.Buttons(VolleyMode.Delayed, 3, -1, 49, 48));
        Assert.Equal(17, shot.Buttons(VolleyMode.Delayed, 4, -1, 48, 48));
        Assert.Equal(1, shot.Buttons(VolleyMode.Delayed, 8, -1, 44, 48));
        Assert.Equal(24, shot.Buttons(VolleyMode.Delayed, 16, 1, 53, 48));
        Assert.Equal(8, shot.Buttons(VolleyMode.Tracking, 15, 1, 49, 48));
        Assert.Equal(0, shot.Buttons(VolleyMode.Tracking, 15, 1, 48, 48));
    }

    [Fact]
    public void IdenticalOpeningControlsCannotPreventAnEarlierHit()
    {
        var jump = new Maneuver(0, 12, 10);
        byte[] crash = Enumerable.Repeat((byte)9, 12).ToArray();
        Assert.True(jump.Repeats(Approach.Direct, 8, crash));
        Assert.True((jump with { FireAt = 19 }).Repeats(Approach.Direct, 8, crash));
        Assert.False((jump with { FireAt = 11 }).Repeats(Approach.Direct, 8, crash));
        Assert.False(jump.Repeats(Approach.Short, 8, crash));
        Assert.False(jump.Repeats(Approach.Direct, 4, crash));
        Assert.False(jump.Repeats(Approach.Pause, 8, crash));
        Assert.False(jump.Repeats(Approach.Direct, 8, []));
        Assert.False(jump.Repeats(Approach.Direct, 8, [.. crash, 25]));
        foreach (var approach in Enum.GetValues<Approach>())
        {
            Assert.True(jump.Length(approach) >= Maneuver.ShortFields);
            Assert.True((jump with { JumpAt = -1 }).Length(approach) >= Maneuver.ShortFields);
        }
    }

    [Fact]
    public void HoldTheEndingWithoutStartingAnotherRace()
    {
        Assert.Equal(16, ResultInput(7, 150));
        Assert.Equal(0, ResultInput(7, 450));
        Assert.Equal(16, ResultInput(7, 600));
        for (int field = 1; field <= EndingFields; field++)
            Assert.Equal(0, ResultInput(8, field));
    }

    [Fact]
    public void SustainedJumpHoldsUpAcrossShotsAndDirectionChanges()
    {
        var jump = new Maneuver(0, 0, 10);
        Assert.True(jump.Sustained(Approach.Direct));
        for (int field = 0; field < jump.Length(Approach.Direct); field++)
        {
            int direction = field < 20 ? 8 : 4;
            int input = jump.Buttons(Approach.Direct, direction, field);
            Assert.Equal(direction | 1 | (field % 10 < 5 ? 16 : 0), input);
        }
    }

    [Fact]
    public void MovingLatePreservesTheJumpAndFireSchedule()
    {
        var jump = new Maneuver(3, 12, 8);
        Assert.Equal(0, jump.Buttons(Approach.Pause, 8, 2));
        Assert.Equal(1, jump.Buttons(Approach.Pause, 8, 3));
        Assert.Equal(9, jump.Buttons(Approach.Pause, 8, 10));
        Assert.Equal(25, jump.Buttons(Approach.Pause, 8, 12));
        Assert.Equal(9, jump.Buttons(Approach.Pause, 8, 16));
        Assert.Equal(25, jump.Buttons(Approach.Pause, 8, 20));
    }

    [Fact]
    public void LowJumpTurnsThenReleasesUp()
    {
        var jump = new Maneuver(2, 19, 10);
        Assert.False(jump.Sustained(Approach.Turn));
        Assert.Equal(8, jump.Buttons(Approach.Turn, 4, 1));
        Assert.Equal(9, jump.Buttons(Approach.Turn, 4, 12));
        Assert.Equal(5, jump.Buttons(Approach.Turn, 4, 13));
        Assert.Equal(4, jump.Buttons(Approach.Turn, 4, 14));
        Assert.Equal(20, jump.Buttons(Approach.Turn, 4, 19));
    }

    [Fact]
    public void RunningShotsNeverJumpEvenWhenStoppingAtAnEdge()
    {
        var run = new Maneuver(-1, 0, 10);
        Assert.Equal(12, run.Length(Approach.Short));
        Assert.Equal(20, run.Buttons(Approach.Short, 4, 4));
        Assert.Equal(0, run.Buttons(Approach.Short, 4, 5));
        Assert.Equal(16, run.Buttons(Approach.Short, 4, 10));
        foreach (var approach in Enum.GetValues<Approach>())
        {
            Assert.False(run.Sustained(approach));
            for (int field = 0; field < run.Length(approach); field++)
                Assert.Equal(0, run.Buttons(approach, 4, field) & 1);
        }
    }
}
