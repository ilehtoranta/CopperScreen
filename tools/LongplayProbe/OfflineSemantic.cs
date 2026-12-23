using System.Text.Json;
using CopperScreen;
using CopperPlay;

internal sealed class OfflineSemantic : HttpMessageHandler
{
    internal static int CompareRecording(string[] args)
    {
        if(args.Length!=6) throw new ArgumentException("--offline-comparison recording ROM disk prefix output.png");
        var saved=GameLongplayCheckpoint.Read(args[1]);
        var settings=CopperScreenStartupOptions.Parse(["--profile","lightweight-a500-kickstart13",
            "--kickstart",args[2],args[3]],AppContext.BaseDirectory);
        if(settings.Error!=null) throw new InvalidDataException(settings.Error);
        int prefix=int.Parse(args[4]);
        var journal=saved.Journal with {Steps=saved.Journal.Steps[..prefix],Learning=null,Practice=false,
            Direct=[],Knowledge=new(true,new(),Options.Select(input=>input with {Fields=60}).ToArray()),Reasoning=null,Requests=0,EstimatedUsd=0};
        using var session=new CopperScreenLightweightSession(settings);
        using var game=session.CreateGameLongplay("",null,LongplayLimits.Default,saved with {Journal=journal});
        game.RestoreJournal(journal.Steps,default);
        var before=game.Preview();
        var result=game.CompareDirect(default);
        if(!game.Preview().SequenceEqual(before) || game.Steps.Count!=prefix || game.Budget.Requests!=0)
            throw new InvalidDataException("Replay changed.");
        using var file=new FileStream(args[5],FileMode.CreateNew);
        file.Write(result.Image);
        using var effects=new FileStream(args[5]+".interactions.png",FileMode.CreateNew);
        effects.Write(result.Sheet);
        var instruments=CopperScreenGameLongplay.Instruments(result.Trial,result.Counters);
        Console.WriteLine(JsonSerializer.Serialize(instruments));
        if(CopperScreenGameLongplay.SelectReading(result.Trial,instruments,
            [new("shared trend",1,true,0,[1,2,3,1,2,3,1,2,3,1,2,3]),new("absent",1,true,0,new double[12])])!=null)
            throw new InvalidDataException("Shared changes cannot measure an intervention.");
        if(instruments.Length>0 && CopperScreenGameLongplay.SelectReading(result.Trial,instruments,
            [new("constant",1,true,0,new double[12]),new("synthetic polarity",1,false,1,[])])==null)
            throw new InvalidDataException("Missed discriminating instrument.");
        Console.WriteLine(JsonSerializer.Serialize(result.Counters.Select(c=>new {c.X,c.Y,c.Values,
            effects=Enumerable.Range(0,3).Select(i=>c.Values[9+i]-c.Values[6+i]-c.Values[3+i]+c.Values[i])})));
        Console.WriteLine(JsonSerializer.Serialize(result.Data.Rows.Select(r=>r.Difference)));
        return 0;
    }

    private int calls;
    private static readonly InputSegment[] Options=[new(["joystick/left"],12,0,0),new(["joystick/right"],12,0,0)];
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage req,CancellationToken cancel)
    {
        using var request=JsonDocument.Parse(await req.Content!.ReadAsStringAsync(cancel));
        var root=request.RootElement;
        var format=root.GetProperty("text").GetProperty("format");
        var content=root.GetProperty("input")[0].GetProperty("content");
        var schema=format.GetProperty("schema");
        var fields=schema.GetProperty("properties");
        if(!schema.GetProperty("required").Deserialize<string[]>()!.ToHashSet().SetEquals(fields.EnumerateObject().Select(p=>p.Name)))
            throw new InvalidDataException("Mismatched fields");
        object reply;
        if(++calls==2)
        {
            if(format.GetProperty("name").GetString()!="visual_assessment" || content.GetArrayLength()!=5 || !content[4].GetProperty("image_url").GetString()!.StartsWith("data:image/png;base64,") ||
               !content[2].GetProperty("image_url").GetString()!.StartsWith("data:image/png;base64,"))
                throw new InvalidDataException("Missing visual evidence");
            reply=new {choose=2,evidenceRow=1,claim="Test hypothesis",observation="Scripted observation",supports=true,measurements=new[]{new {metric="Scripted constant",direct=true,instrument=0,direction=1,values=new int[12]}}};
        }
        else
        {
            bool compare=fields.GetProperty("status").GetProperty("enum").Deserialize<string[]>()!.Contains("compare");
            if(calls==3 && content.ToString().Contains("Scripted constant")) throw new InvalidDataException("Constant interaction was recalled.");
            if(calls==1 && compare) reply=new {status="compare",actions=Options};
            else if(calls==3 && !compare && content[1].GetProperty("text").GetString()!.Contains("Test hypothesis"))
                reply=new {status="move",actions=new InputSegment[]{new([],3,0,0)}};
            else throw new InvalidDataException("Missing memory, unexpected practice or duplicate dispatch.");
        }
        var text=JsonSerializer.Serialize(reply,JsonSerializerOptions.Web);
        return new(System.Net.HttpStatusCode.OK) { Content=new StringContent(JsonSerializer.Serialize(new {
            id="offline",status="completed",output=new[]{new {type="message",content=new[]{new {type="output_text",text}}}},
            usage=new {input_tokens=10,output_tokens=10}}))};
    }

    internal static async Task Run(CopperScreenLightweightSession session,GameLongplayCheckpoint origin,string folder)
    {
        using var handler=new OfflineSemantic();
        using var client=new HttpClient(handler);
        var api=new CopperScreenAiStartup(client);
        const string key="sk-test-longplay-only";
        string path=Path.Combine(folder,"experiment.game-longplay");
        CopperScreenGameLongplay Open(GameLongplayCheckpoint saved,bool practice)
        {
            var game=session.CreateGameLongplay("",null,LongplayLimits.Default,saved);
            game.RestoreJournal(saved.Journal.Steps,default);
            game.UseKnowledge(folder,practice);
            game.Budget.AttachLedger(Path.Combine(folder,"ledger"));
            game.Budget.Changed=()=>game.Save(path,File.Exists(path));
            return game;
        }
        using var original=Open(origin,true);
        int start=original.Fields;
        var before=original.Preview();
        using var stop=new CancellationTokenSource();
        original.Budget.Changed=()=>
        {
            original.Save(path,File.Exists(path));
            if(original.Knowledge?.Pending!=null) stop.Cancel();
        };
        try { await api.RunDirect(key,original,false,stop.Token); throw new InvalidDataException("Missed interruption"); }
        catch(OperationCanceledException) when(stop.IsCancellationRequested) {}
        using var practice=Open(GameLongplayCheckpoint.Read(path),true);
        var first=practice.CompareDirect(default);
        var second=practice.CompareDirect(default);
        if(first.Data.Rows.Length!=3 || !first.Data.Fields.SequenceEqual(new[]{1,6,12}) ||
            !first.Trial.Fields.SequenceEqual(new[]{12,24,48}) || !first.Sheet.SequenceEqual(second.Sheet) ||
            !first.Image.SequenceEqual(second.Image) || first.Source!=second.Source ||
            !practice.Preview().SequenceEqual(before) || practice.Fields!=start)
            throw new InvalidDataException("Experiment leaked or changed.");
        File.WriteAllBytes(Path.Combine(folder,"interaction.png"),first.Sheet);
        File.WriteAllBytes(Path.Combine(folder,"comparison.png"),first.Image);
        await api.RunDirect(key,practice,false,default);
        if(handler.calls!=2 || practice.Fields!=start+12 || practice.Steps.Last().Action.Control!="joystick/right" ||
            practice.Knowledge?.Memory.Evidence.Count!=1 || practice.Knowledge.Pending!=null)
            throw new InvalidDataException("Invalid commit");
        using var replay=Open(GameLongplayCheckpoint.Read(path),true);
        if(!replay.Preview().SequenceEqual(practice.Preview()) || replay.Knowledge?.Memory.Evidence.Count!=1 || replay.Knowledge.Memory.Interactions.Trials.Count!=0)
            throw new InvalidDataException("Failed replay");
        path=Path.Combine(folder,"recall.game-longplay");
        using var forward=Open(origin,false);
        await api.RunDirect(key,forward,false,default);
        if(handler.calls!=3 || forward.Fields!=start+3) throw new InvalidDataException("Forward recall failed");
        Console.WriteLine("Four matched intervention branches, delayed release, constant rejected, identical restored comparison, only selected input committed, forward recall verified.");
    }
}