using System.Text.Json;

namespace CopperScreen;

// Standard synchronous Responses pricing in USD per million tokens.
// https://developers.openai.com/api/docs/pricing (short context <=272k).
internal readonly record struct LongplayPricing(decimal Input,decimal Cached,decimal Output)
{
    internal static LongplayPricing For(string model)=>model switch
    {
        CopperScreenAiStartup.LongplayModel=>new(8m,.40m,40m),
        "gpt-6-luna"=>new(.10m,.01m,.50m),
        _=>throw new InvalidDataException("No longplay price configured for this model.")
    };

    internal decimal Cost(int input,int cached,int output)=>
        ((input-cached)*Input+cached*Cached+output*Output)/1_000_000m;
    internal const int LegacyOutputLimit = 1800, AstraOutputLimit = 10_000;
    internal static int OutputLimitFor(string model) =>
        model == CopperScreenAiStartup.LongplayModel ? AstraOutputLimit : LegacyOutputLimit;
    internal decimal Reserve(int bytes,int outputLimit=LegacyOutputLimit) =>
        Cost((int)Math.Min(272000L,bytes<=0 ? 272000L : bytes+2048L),0,outputLimit);
    internal decimal Minimum=>LongplayLimits.RequestReserve*Input/8m;
}

internal sealed record RequestUsage(string Model,decimal Reservation,int? Input=null,int? Cached=null,
    int? Output=null,decimal? EstimatedCost=null,string? ResponseId=null,int MaxOutputTokens=LongplayPricing.LegacyOutputLimit);

internal sealed record LongplayUsage(decimal Legacy=0,decimal Reserved=0,decimal EstimatedCost=0,
    long Input=0,long Cached=0,long Output=0,int Settled=0,RequestUsage[]? Recent=null)
{
    internal RequestUsage? Last=>Recent?.LastOrDefault();

    internal LongplayUsage Start(string model,decimal amount,int outputLimit=LongplayPricing.LegacyOutputLimit)=>this with
    {
        Reserved=Reserved+amount,Recent=[..(Recent??[]).TakeLast(27),new(model,amount,MaxOutputTokens:outputLimit)]
    };

    internal LongplayUsage? Settle(JsonElement root)
    {
        if(Last is not {EstimatedCost:null} request || root.ValueKind!=JsonValueKind.Object ||
           !root.TryGetProperty("usage",out var u) || u.ValueKind!=JsonValueKind.Object ||
           !Count(u,"input_tokens",272000,out int input) ||
           request.MaxOutputTokens is <LongplayPricing.LegacyOutputLimit or >LongplayPricing.AstraOutputLimit ||
           request.MaxOutputTokens>LongplayPricing.OutputLimitFor(request.Model) ||
           !Count(u,"output_tokens",request.MaxOutputTokens,out int output))
            return null;
        int cached=0;
        if(u.TryGetProperty("input_tokens_details",out var details) && details.ValueKind!=JsonValueKind.Null &&
           (details.ValueKind!=JsonValueKind.Object || details.TryGetProperty("cached_tokens",out _) &&
           !Count(details,"cached_tokens",input,out cached))) return null;
        var price=LongplayPricing.For(request.Model).Cost(input,cached,output);
        string? id=root.TryGetProperty("id",out var value) && value.ValueKind==JsonValueKind.String &&
            value.GetString() is {} s && CopperScreenGameLongplay.ValidText(s,160) ? s : null;
        var receipt=request with {Input=input,Cached=cached,Output=output,EstimatedCost=price,ResponseId=id};
        return this with {Reserved=Reserved-request.Reservation,EstimatedCost=EstimatedCost+price,
            Input=Input+input,Cached=Cached+cached,Output=Output+output,Settled=Settled+1,
            Recent=[..Recent![..^1],receipt]};
    }

    private static bool Count(JsonElement u,string key,int max,out int count)
    {
        count=0;
        return u.TryGetProperty(key,out var n) && n.ValueKind==JsonValueKind.Number &&
            n.TryGetInt32(out count) && count>=0 && count<=max;
    }
}