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
