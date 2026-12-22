namespace CopperScreen.Tests;

public sealed class PalRefillGuardTests
{
    [Fact]
    public void PendingInputBypassesOnlyTheCurrentDelay()
    {
        var guard = new PalRefillGuard();
        guard.BeforeSubmit(11.99, false);
        Assert.False(guard.RefillNow(false));
        Assert.True(guard.RefillNow(true));
        Assert.False(guard.RefillNow(false));
        Assert.Equal(1, guard.InputRefills);
    }

    [Theory]
    [InlineData(12, false)]
    [InlineData(4, true)]
    public void WarningRenewsExactlyTwentyFiveFields(double work, bool low)
    {
        var guard = new PalRefillGuard();
        guard.BeforeSubmit(work, low);
        Assert.True(guard.RefillNow(true));
        Assert.Equal(0, guard.InputRefills);
        guard.BeforeSubmit(work, low);
        for (int i = 0; i < 25; ++i)
        {
            Assert.True(guard.RefillNow(false));
            guard.BeforeSubmit(4, false);
        }
        Assert.False(guard.RefillNow(false));
        Assert.Equal(26, guard.ProtectedFields);
    }
}
