using System.Text.Json;
using CopperScreen;

namespace CopperScreen.Tests;

public sealed class VerifiedActionTests
{
    private static readonly LongplayPointer Pointer = new(320,200,new(20,50),[]);
    private static GameLongplayAction[] Inputs => [new("mouse","move",3,20,10),new("mouse","left",4),
        new("mouse","move",2,30,-15),new("mouse","left",4),new("wait","",8)];

    private static ControlResponse Response() => new(Inputs[1],new(40,60),20,new(80,120),[],
        Inputs,[new(80,120,"12","11","12")]);

    private static VerifiedAction[] Menu(int anchor=7) =>
        VerifiedAction.Menu(new(1,100,[Response()]),Pointer,anchor,200,true,[]);

    [Fact]
    public void TracksRequireConsistentUnambiguousMotion()
    {
        static LongplayMotion At(int x,int y=30,int dx=4,int dy=0) => new(new(x,y),new(dx,dy));
        var track = Assert.Single(LongplayPointer.Track([[],[At(10)],[At(14)],[At(18)]]));
        Assert.Equal(12,track.WaitFields);
        Assert.Equal("right",track.Direction);
        Assert.Equal("up-left",Assert.Single(LongplayPointer.Track([
            [At(20,30,-4,-4)],[At(16,26,-4,-4)],[At(12,22,-4,-4)]])).Direction);
        Assert.Empty(LongplayPointer.Track([[At(10)],[At(14)],[At(10,dx:-4)]]));
        Assert.Empty(LongplayPointer.Track([[At(10)],[At(14),At(15)],[At(18)]]));
        Assert.Empty(LongplayPointer.Track([[At(10),At(11)],[At(14)],[At(18)]]));
        Assert.Empty(LongplayPointer.Track([[At(10)],[At(14)],[At(40)]]));
    }

    [Fact]
    public void DirectionSelectionPreservesVerifiedWaitAndRejectsMismatchedHeading()
    {
        var right = Response() with { Track=new(0,new(new(60,45),new(4,0)),new(68,45),"right") };
        var left = Response() with { Track=new(36,new(new(80,45),new(-4,0)),new(72,45),"left"),
            Sequence=[new("wait","",35),..Inputs] };
        var menu = VerifiedAction.Menu(new(1,100,[right,left]),Pointer,7,200,true,[]);
        JsonElement Pick(string id) => JsonSerializer.SerializeToElement(new[] { new { kind="sequence",control=id } });
        var selected = menu.Single(m => m.Track?.Direction == "left");
        Assert.Equal(62,selected.Fields);
        Assert.Equal(left.Sequence,CopperScreenAiStartup.ResolveActions(Pick(selected.Id),menu,true).Inputs);
        Assert.Throws<CopperScreenAiException>(() => CopperScreenAiStartup.ResolveActions(
            Pick(selected.Id.Replace("left","right")),menu,true));
    }

    [Fact]
    public void AutonomousMenuDiversifiesSetupsAndRequiresALocalMilestoneSelection()
    {
        BeamOption Branch(string id,string first,int depth)
        {
            var inputs=Enumerable.Range(0,depth).Select(i =>
                new GameLongplayAction("joystick",i==0 ? first : "fire",5)).ToArray();
            return new(id,inputs.Select(a => new BeamDecision(a,null)).ToArray(),inputs,
                new(2,2,2,0,[],[],[]),[],new("result","control"),[]);
        }
        var first=Branch("B7-1","left",2);
        var longer=Branch("B7-2","left",3);
        var second=Branch("B7-3","right",2);
        var third=Branch("B7-4","up",3);
        var beam=new BeamSurvey(8,160,[first,longer,second,third]);
        var menu=beam.Menu(7,[],[]);
        Assert.Equal([first,third,second],menu);
        var pick=JsonSerializer.SerializeToElement(new[] { new { kind="sequence",control=first.Id } });
        Assert.Throws<CopperScreenAiException>(() => CopperScreenAiStartup.ResolveActions(pick,[],false,menu));
        var resolved=CopperScreenAiStartup.ResolveActions(pick,[],true,menu);
        Assert.Equal(first.Inputs,resolved.Inputs);
        Assert.NotSame(first.Inputs,resolved.Inputs);
        var note=new LongplayTrialNote(7,[..first.Inputs,new("wait","",59)],"Test","failed","Unchanged",true);
        var retry=beam.Menu(7,[note],[]);
        Assert.DoesNotContain(first,retry);
        Assert.Contains(longer,retry);
        Assert.Throws<CopperScreenAiException>(() => CopperScreenAiStartup.ResolveActions(pick,[],true,retry));
        Assert.Empty(new BeamSurvey(1,100,[first with { Inputs=Inputs[..^1] }]).Menu(7,[],Menu()));
    }

    [Fact]
    public void SelectionExpandsToOriginalTimingAndMovementWithoutExposingInputs()
    {
        var menu = Menu();
        var entry = Assert.Single(menu);
        Assert.Equal(new LongplayPoint(70,45),entry.Target);
        Assert.Equal(26,entry.Fields);
        var description = JsonSerializer.SerializeToElement(entry);
        Assert.False(description.TryGetProperty("Inputs",out _));
        Assert.True(description.TryGetProperty("JointCounters",out _));
        var schema = JsonSerializer.SerializeToElement(CopperScreenAiStartup.TrialActionSchema(menu));
        var choices = schema.GetProperty("anyOf")[0].GetProperty("properties").GetProperty("control").GetProperty("enum");
        Assert.Equal(entry.Id,Assert.Single(choices.EnumerateArray()).GetString());
        var pick = JsonSerializer.SerializeToElement(new[] { new { kind="sequence",control=entry.Id } });
        var (actions,id) = CopperScreenAiStartup.ResolveActions(pick,menu,true);
        Assert.Equal(entry.Id,id);
        Assert.Equal(Inputs,actions);
        Assert.NotSame(entry.Inputs,actions);
        Assert.Throws<CopperScreenAiException>(() => CopperScreenAiStartup.ResolveActions(pick,Menu(8),true));
        Assert.Throws<CopperScreenAiException>(() => CopperScreenAiStartup.ResolveActions(pick,menu,false));
    }

    [Fact]
    public void MenuExcludesUnverifiedDuplicatesRetriesAndOverBudgetInputs()
    {
        var item = Response();
        var survey = new ControlSurvey(4,100,[item with { JointCounters=[] },item,item,item with { Sequence=null }]);
        Assert.Single(VerifiedAction.Menu(survey,Pointer,7,200,true,[]));
        Assert.Empty(VerifiedAction.Menu(survey,Pointer,7,200,false,[]));
        Assert.Empty(VerifiedAction.Menu(survey,Pointer,7,CopperScreenGameLongplay.MaxFields-25,true,[]));
        Assert.Empty(VerifiedAction.Menu(survey,Pointer,CopperScreenGameLongplay.MaxSteps-4,200,true,[]));
        var note = new LongplayTrialNote(7,Inputs,"Change","failed","Unchanged",true);
        Assert.Empty(VerifiedAction.Menu(survey,Pointer,7,200,true,[note]));
        Assert.Single(VerifiedAction.Menu(survey,Pointer,8,200,true,[note]));
        Assert.DoesNotContain("sequence",JsonSerializer.Serialize(CopperScreenAiStartup.TrialActionSchema([])));
    }

    [Theory]
    [InlineData("""[{"kind":"sequence","control":"unknown"}]""")]
    [InlineData("""[{"kind":"sequence","control":"S7-1","frames":2}]""")]
    [InlineData("""[{"kind":"sequence","control":"S7-1"},{"kind":"sequence","control":"S7-1"}]""")]
    [InlineData("""[{"kind":"wait","control":"","frames":2,"x":0,"y":0},{"kind":"sequence","control":"S7-1"}]""")]
    public void InvalidOrMixedSelectionsCannotRun(string json)
    {
        using var request = JsonDocument.Parse(json);
        Assert.Throws<CopperScreenAiException>(() => CopperScreenAiStartup.ResolveActions(request.RootElement,Menu(),true));
    }
}
