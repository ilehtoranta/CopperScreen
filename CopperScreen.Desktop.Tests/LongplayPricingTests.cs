using System.Text.Json;
using CopperScreen;

namespace CopperScreen.Tests;

public sealed class LongplayPricingTests
{
    private const string Luna="gpt-6-luna";
    private static JsonElement Reply(int cached)=>JsonSerializer.SerializeToElement(new
    {
        id="response",usage=new {input_tokens=1000,output_tokens=100,input_tokens_details=new {cached_tokens=cached}}
    });

    [Fact]
    public void InsufficientPayloadBudgetRejectsBeforeChargingARequest()
    {
        var budget = new LongplayBudget(new LongplayLimits(2, LongplayLimits.RequestReserve));
        Assert.True(budget.CanRequest);
        Assert.Throws<CopperScreenAiException>(() => budget.Begin("large plan", 300000));
        Assert.Equal(0, budget.Requests);
        Assert.Equal(0m, budget.EstimatedUsd);
        Assert.Null(budget.Usage);
    }

    [Fact]
    public void SeparateReservationAndMixedModelUsageAcrossRestore()
    {
        var folder=Directory.CreateTempSubdirectory("pricing-");
        try
        {
            var b=new LongplayBudget();
            b.AttachLedger(folder.FullName);
            b.Begin("first",300000,Luna);
            Assert.Equal(.0281m,b.Usage!.Reserved);
            Assert.Equal(.0025m,b.ReviewReserve);
            Assert.Equal(0,b.Usage.EstimatedCost);
            b.Complete(Reply(600),"{}");
            Assert.Equal(.000096m,b.EstimatedUsd);
            Assert.Equal(0,b.Usage.Reserved);
            b.AcceptResponse();
            var restored=new LongplayBudget(b.Limits,b.Requests,b.EstimatedUsd)
                {State=b.State,Usage=JsonSerializer.Deserialize<LongplayUsage>(JsonSerializer.Serialize(b.Usage))};
            restored.AttachLedger(folder.FullName);
            restored.Begin("second",12000);
            restored.Complete(Reply(600),"{}");
            Assert.Equal(.007536m,restored.EstimatedUsd);
            Assert.Equal(2000,restored.Usage!.Input);
            Assert.Equal(1200,restored.Usage.Cached);
            Assert.Equal(200,restored.Usage.Output);
            Assert.Equal(2,restored.Usage.Settled);
            var file=Directory.GetFiles(folder.FullName,"1.json",SearchOption.AllDirectories).Single();
            var receipt=JsonSerializer.Deserialize<RequestUsage>(File.ReadAllBytes(file))!;
            Assert.Equal(Luna,receipt.Model);
            Assert.Equal(600,receipt.Cached);
            Assert.Equal(.000096m,receipt.EstimatedCost);
            Assert.Throws<InvalidOperationException>(()=>restored.Complete(Reply(600)));
        }
        finally {folder.Delete(true);}
    }

    [Fact]
    public void LunaCanUseSmallGrantAndRetainsTotalsOnRenewal()
    {
        var b=new LongplayBudget {State=new(Experiment:Guid.NewGuid())};
        b.StartNavigationBudget(.03m,Luna);
        b.Begin("first",10000,Luna);
        b.Complete(Reply(600),"{}");
        b.AcceptResponse();
        Assert.Throws<CopperScreenAiException>(()=>b.Begin("too large",300000,Luna));
        Assert.True(b.Paused);
        b.Authorize(LongplayLimits.Default,.05m);
        Assert.Equal(0,b.EstimatedUsd);
        Assert.Equal(.000096m,b.Usage!.EstimatedCost);
        Assert.Equal(.000096m,b.State!.PreviousUsd);
        Assert.False(b.Paused);
    }

    [Fact]
    public void MalformedCacheDoesNotReleaseReserve()
    {
        var b=new LongplayBudget {State=new(Experiment:Guid.NewGuid())};
        b.Begin("unknown",300000,Luna);
        b.Complete(Reply(1001));
        Assert.True(b.Paused);
        Assert.Equal(.0281m,b.Usage!.Reserved);
        Assert.Equal(0,b.Usage.Settled);
    }

    [Fact]
    public void LegacyEstimateIsSeparateAndUnknownModelFailsClosed()
    {
        var b=new LongplayBudget(LongplayLimits.Default,1,.75m);
        Assert.Throws<InvalidDataException>(()=>b.Begin(null,40,"unknown"));
        Assert.Equal(1,b.Requests);
        b.Begin(null,100,Luna);
        b.Complete(Reply(0));
        Assert.Equal(.75m,b.Usage!.Legacy);
        Assert.Equal(.00015m,b.Usage.EstimatedCost);
        Assert.Equal(.75015m,b.EstimatedUsd);
    }
    [Fact]
    public void AstraReserveAndReceiptUseActualOutputCapAndOldCheckpointsStayCompatible()
    {
        var old=JsonSerializer.Deserialize<RequestUsage>("""{"Model":"gpt-6.3-astra","Reservation":0.2}""")!;
        Assert.Equal(1800,old.MaxOutputTokens);
        var older=new LongplayUsage(Reserved:old.Reservation,Recent:[old]);
        Assert.Null(older.Settle(JsonSerializer.SerializeToElement(new {usage=new {input_tokens=100,output_tokens=1801}})));
        var b=new LongplayBudget {State=new(Experiment:Guid.NewGuid())};
        b.Begin("large",10000,CopperScreenAiStartup.LongplayModel,LongplayPricing.AstraOutputLimit);
        Assert.Equal(.496384m,b.EstimatedUsd);
        Assert.Equal(10_000,b.Usage!.Last!.MaxOutputTokens);
        Assert.Null(b.Usage.Settle(JsonSerializer.SerializeToElement(new {usage=new {input_tokens=100,output_tokens=10_001}})));
        b.Complete(JsonSerializer.SerializeToElement(new {id="large",usage=new {input_tokens=100,output_tokens=10_000}}),"{}");
        Assert.Equal(.4008m,b.EstimatedUsd);
        Assert.Equal(0,b.Usage.Reserved);
        Assert.Equal(10_000,b.Usage.Output);
        var restored=JsonSerializer.Deserialize<LongplayUsage>(JsonSerializer.Serialize(b.Usage))!;
        Assert.Equal(10_000,restored.Last!.MaxOutputTokens);
    }

}