using static CopperScreen.FeedbackDriver;

namespace CopperScreen.Tests;

public sealed class FeedbackObservationTests
{
    [Theory]
    [InlineData(1)]
    [InlineData(4)]
    public void DelayedHitRejectsAnApparentGoal(int delay)
    {
        var arrival = new Actor(109, 545, 3, 768, -30026);
        var hit = arrival with { Y = 538, Handler = 0 };
        int fields = 0;
        Assert.True(arrival.Transition);
        Assert.True(hit.Hit);
        Assert.False(arrival.SurvivesTransition(() => ++fields == delay ? hit : arrival));
        Assert.Equal(delay, fields);
        Assert.False(hit.SurvivesTransition(() => throw new InvalidOperationException()));
    }

    [Fact]
    public void ARealExitCanChangeMotionWithoutLosingThePlayer()
    {
        var arrival = new Actor(129, 128, 3, 768, -30026);
        var settling = arrival with { X = 126, Y = 133, Mode = 4 };
        int fields = 0;
        Assert.True(arrival.SurvivesTransition(() => ++fields == 1 ? arrival : settling));
        Assert.Equal(4, fields);
        var climbing = arrival with { Flags = 256 };
        Assert.False(climbing.SurvivesTransition(() => throw new InvalidOperationException()));
    }

    [Fact]
    public void KeepAvoidingRocksJustBeforeTheFirstStormGate()
    {
        var car = new Car { Course = 8, Position = 164, Speed = 6609, Time = 1 };
        var first = car with { Speed = 5782 };
        Assert.True(first.CanCorrect(car, 0));
        Assert.False(first.CanCorrect(car, 1));
        var second = first with { Position = 167, Time = 0, Speed = 5153 };
        Assert.True(second.CanCorrect(first, 0));
        Assert.False((second with { Speed = 0 }).CanCorrect(first, 0));
        Assert.False((second with { Finished = true }).CanCorrect(first, 0));
        Assert.False((second with { Course = 7 }).CanCorrect(first with { Course = 7 }, 0));
        Assert.False((second with { Position = 176, Time = 39 }).CanCorrect(second, 0));
    }

    [Fact]
    public void NormalCorrectionsStayWithinTheSameCourseAndClock()
    {
        var entry = new Car { Course = 7, Position = 920, Speed = 4117, Time = 8 };
        Assert.True((entry with { Time = 7 }).CanCorrect(entry, 4));
        Assert.True(entry.CanCorrect(entry, 4));
        Assert.False((entry with { Time = 11 }).CanCorrect(entry, 4));
        Assert.False((entry with { Finished = true }).CanCorrect(entry, 4));
        Assert.False((entry with { Course = 8 }).CanCorrect(entry, 4));
    }

    [Fact]
    public void CrossingAPickupIsReportedOnceAfterSteeringEnds()
    {
        var pickup = new Capsule(927, -128);
        Assert.False(pickup.Passed(926.97, 927.03));
        Assert.False(pickup.Behind(927.16));
        Assert.False(pickup.Passed(927.1, 927.16));
        Assert.True(pickup.Passed(927.16, 927.21));
        Assert.True(pickup.Behind(927.21));
        Assert.False(pickup.Passed(927.21, 927.27));
        Assert.False(pickup.Passed(927.21, 926.97));
    }

    [Fact]
    public void MarshChecksGapsOnTheStraightAndSurveysTheFinalBends()
    {
        var survey = new PickupSurvey(7, 0);
        int End(int position, int bend = 0)
        {
            var car = new Car { Course = 7, Position = position, Bend = bend };
            return survey.Due(car, 0, out int end) ? end : 0;
        }

        Assert.Equal(0, End(699));
        Assert.Equal(0, End(700, 4));
        Assert.Equal(815, End(708));
        survey.ObserveCoverage(800);
        Assert.Equal(0, End(787));
        Assert.Equal(815, End(788));
        survey.ObserveCoverage(803);
        Assert.Equal(0, End(800));
        Assert.Equal(0, End(879));
        Assert.Equal(940, End(880));
        Assert.Equal(0, End(981));
        Assert.Equal(1008, End(982, -12));
        Assert.Equal(0, End(983));
    }

    [Fact]
    public void SurveySkipsExploredGroundAndExpiredTargets()
    {
        var marsh = new PickupSurvey(7, 0);
        Assert.True(marsh.Due(new Car { Course = 7, Position = 702 }, 0, out _));
        marsh.ObserveCoverage(815);
        Assert.False(marsh.Due(new Car { Course = 7, Position = 795 }, 0, out _));
        Assert.False(marsh.Due(new Car { Course = 7, Position = 1008 }, 0, out _));
        var storm = new Car { Course = 8, Position = 185 };
        Assert.False(new PickupSurvey(8, 0).Due(storm, 1, out _));
        var retry = new PickupSurvey(8, 1);
        Assert.False(retry.Due(storm, 0, out _));
        Assert.True(retry.Due(storm, 1, out int end));
        Assert.Equal(300, end);
        Assert.False(retry.Due(storm with { Position = 284 }, 1, out _));
        Assert.True(retry.Due(storm with { Position = 285 }, 1, out end));
        Assert.Equal(400, end);
        Assert.False(retry.Due(storm with { Position = 1000 }, 5, out _));
    }

    [Fact]
    public void TwoPickupsInOneCorrectionAreNotAGate()
    {
        var events = new CourseEvents();
        var car = new Car { Course = 7, Position = 908, Time = 10 };
        Step(908, 13);
        Step(910, 12);
        Step(913, 11);
        Step(916, 10);
        Step(917, 13);
        Assert.Equal(2, events.Count);
        Assert.Equal([908, 917], events.Collected!);
        Assert.False(events.Gate);

        void Step(int position, int time)
        {
            var next = car with { Position = position, Time = time };
            events.Observe(car, next);
            car = next;
        }
    }

    [Fact]
    public void AMarshPickupCanCoincideWithAClockTick()
    {
        var events = new CourseEvents();
        var car = new Car { Course = 7, Position = 807, Time = 10 };
        var pickup = car with { Position = 808, Time = 12 };
        events.Observe(car, pickup);
        Assert.Equal(1, events.Count);
        Assert.False(events.Gate);
        events.Observe(pickup, pickup with { Position = 812, Time = 37 });
        Assert.True(events.Gate);
        Assert.Equal([808], events.Collected!);
    }

    [Fact]
    public void ARefillCountsAtFullSpeedAndCountdownDoesNot()
    {
        var events = new CourseEvents();
        var car = new Car { Course = 8, Position = 887, Speed = 7749, Turbo = 189 };
        var after = car with { Turbo = 499 };
        events.Observe(car, after);
        events.Observe(after, after with { Turbo = 498 });
        Assert.Equal([887], events.Collected!);
        Assert.False(events.Gate);
    }

    [Fact]
    public void NewCourseClockAndUnrelatedCountersAreIgnored()
    {
        var events = new CourseEvents();
        var prior = new Car { Course = 6, Position = 1014, Time = 1 };
        var start = new Car { Course = 7, Position = 4, Time = 40 };
        events.Observe(prior, start);
        events.Observe(start, start with { Turbo = 499 });
        Assert.False(events.Gate);
        Assert.Equal(0, events.Count);
        Assert.True(start.Grid);
        Assert.False((start with { Speed = 1 }).Grid);
        Assert.False((start with { Gear = 1 }).Grid);
    }

    [Fact]
    public void MomentumCanCarryTheCarToANewGateAtZero()
    {
        var events = new CourseEvents();
        var car = new Car { Course = 8, Position = 175, Speed = 6350, Gear = 4, Time = 0 };
        Assert.True(car.Racing);
        Assert.False((car with { Speed = 0 }).Racing);
        var gate = car with { Position = 176, Time = 40 };
        events.Observe(car, gate);
        Assert.True(events.Gate);
        Assert.Equal(0, events.Count);
        Assert.False((gate with { Finished = true }).Racing);
    }
}
