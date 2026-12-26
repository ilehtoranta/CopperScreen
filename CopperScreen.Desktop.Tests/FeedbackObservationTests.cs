using static FeedbackCommand;

namespace CopperScreen.Tests;

public sealed class FeedbackObservationTests
{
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
