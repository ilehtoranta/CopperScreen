using CopperPlay;
using CopperScreen;
using System.Text.Json;

internal sealed class OfflineDirect : HttpMessageHandler
{
    private int calls;
    private static readonly string[] Held=["joystick/fire","key/Digit3","mouse/left"];
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage req,CancellationToken cancel)
    {
        using var request=JsonDocument.Parse(await req.Content!.ReadAsStringAsync(cancel));
        var root=request.RootElement;
        using var context=JsonDocument.Parse(root.GetProperty("input")[0].GetProperty("content")[0].GetProperty("text").GetString()!);
        if(root.GetProperty("model").GetString()!="gpt-6-luna" || ++calls>2 ||
            calls==2 && !context.RootElement.GetProperty("held").Deserialize<string[]>()!.SequenceEqual(Held))
            throw new InvalidDataException("Incorrect model, held state or dispatch.");
        InputSegment[] actions=calls==1 ? [new(Held,5,0,0),new([..Held,"joystick/right"],7,2,-1),new(Held,4,0,0)]
            : [new(Held,3,0,0),new([],6,0,0)];
        var schema=root.GetProperty("text").GetProperty("format").GetProperty("schema");
        Check(schema);
        Check(schema.GetProperty("properties").GetProperty("actions").GetProperty("items"));
        static void Check(JsonElement obj)
        {
            if(!obj.GetProperty("required").Deserialize<string[]>()!.ToHashSet().SetEquals(
                obj.GetProperty("properties").EnumerateObject().Select(p=>p.Name)))
                throw new InvalidDataException("Mismatched required fields.");
        }
        var text=JsonSerializer.Serialize(new {Status="move",Actions=actions},JsonSerializerOptions.Web);
        return new(System.Net.HttpStatusCode.OK) {Content=new StringContent(JsonSerializer.Serialize(new {
            id="offline",status="completed",output=new[]{new {type="message",content=new[]{new {type="output_text",text}}}},
            usage=new {input_tokens=10,output_tokens=10}}))};
    }

    internal static async Task<int> Run(CopperScreenLightweightSession session,GameLongplayCheckpoint origin,string folder)
    {
        await OfflineSemantic.Run(session,origin,folder);
        string path=Path.Combine(folder,"direct.game-longplay");
        using var handler=new OfflineDirect();
        using var http=new HttpClient(handler);
        var api=new CopperScreenAiStartup(http) {TrialModel=CopperScreenAiModels.GameHintOptions.Single(m=>m.Id=="gpt-6-luna")};
        CopperScreenGameLongplay Open(GameLongplayCheckpoint saved)
        {
            var game=session.CreateGameLongplay("",null,LongplayLimits.Default,saved);
            game.RestoreJournal(saved.Journal.Steps,default);
            game.Budget.AttachLedger(Path.Combine(folder,"ledger"));
            game.Budget.Changed=()=>game.Save(path,File.Exists(path));
            return game;
        }
        using var first=Open(origin);
        int start=first.Fields;
        using var stop=new CancellationTokenSource();
        first.Budget.Changed=()=>
        {
            first.Save(path,File.Exists(path));
            if(first.Fields==start+5) stop.Cancel();
        };
        try { await api.RunDirect("sk-test-longplay-only",first,false,stop.Token); throw new InvalidDataException("Missed interruption"); }
        catch(OperationCanceledException) when(stop.IsCancellationRequested) {}
        if(first.Fields!=start+5) throw new InvalidDataException("Overshot stop.");
        // Simulate process loss following a committed segment, before the next.
        using var restored=Open(GameLongplayCheckpoint.Read(path));
        if(restored.Direct?.Length!=2) throw new InvalidDataException("Missing tail");
        await api.RunDirect("sk-test-longplay-only",restored,false,default);
        if(handler.calls!=1 || restored.Fields!=start+16) throw new InvalidDataException("Repeated dispatch or release field");
        await api.RunDirect("sk-test-longplay-only",restored,false,default);
        using var replay=Open(GameLongplayCheckpoint.Read(path));
        if(handler.calls!=2 || replay.Fields!=start+25 || !replay.Preview().SequenceEqual(restored.Preview()) ||
           replay.Steps.Last().Action.Held().Length!=0) throw new InvalidDataException("Replay mismatch");
        Console.WriteLine("Two simulated responses, five segments, 25 fields, interrupted and restored, exact replay.");
        return 0;
    }
}