using System.Buffers.Binary;
using System.Text.Json;
using CopperMod.Amiga.Lightweight;
using CopperScreen;

namespace CopperScreen.Tests;

public sealed class AiLongplayTrialTests
{
    private static object NonSpatial => new { mode="other",from=new { x=0,y=0 },to=new { x=0,y=0 } };
    private sealed class SequenceCheckpointFactAttribute : FactAttribute
    {
        public SequenceCheckpointFactAttribute()
        {
            if (new[] { "CHECKPOINT","ROM","DISK" }.Any(name =>
                !File.Exists(Environment.GetEnvironmentVariable("COPPERSCREEN_SEQUENCE_"+name))))
                Skip = "Requires a local checkpoint with selectable controls and its matching ROM and disk.";
        }
    }

    [SequenceCheckpointFact]
    public async Task AutonomousBeamSelectionIsCheckedBeforeCommitAndReplaysExactly()
    {
        static string PathFor(string name) => Environment.GetEnvironmentVariable("COPPERSCREEN_SEQUENCE_"+name)!;
        var saved=GameLongplayCheckpoint.Read(PathFor("CHECKPOINT"));
        var options=CopperScreenStartupOptions.Parse(["--profile","lightweight-a500-kickstart13",
            "--kickstart",PathFor("ROM"),PathFor("DISK")],AppContext.BaseDirectory);
        using var session=new CopperScreenLightweightSession(options);
        using var game=session.CreateGameLongplay("",null,LongplayLimits.Default,saved with
        {
            Journal=saved.Journal with { Requests=0,EstimatedUsd=0,TrialMemory=null,Milestones=null }
        });
        game.RestoreJournal(saved.Journal.Steps,default);
        game.UseMilestones=game.UseBeamSearch=true;
        var before=game.Preview();
        int anchor=game.Steps.Count,fields=game.Fields;
        var pointer=game.MeasurePointer(default);
        var survey=game.DiscoverControls(pointer,default);
        var verified=VerifiedAction.Menu(survey,pointer,anchor,fields,true,[],game.KnownControls);
        var beam=game.SearchBranches(pointer,survey,default);
        var menu=beam.Menu(anchor,[],verified);
        Assert.InRange(beam.Fields,1,CopperScreenGameLongplay.BeamFieldLimit);
        Assert.InRange(beam.Transitions,1,24);
        Assert.Equal(0,game.Budget.Requests);
        Assert.Equal(before,game.Preview());
        var rejected=menu.Where(b => b.Effect.Immediate>0).OrderByDescending(b => b.Decisions.Length).First();
        BeamOption? approved=null;
        object Pick(BeamOption option) => new
        {
            status="probe",expected_change="Observe a change.",milestone_goal="Test the branch.",
            milestone_proof="Visible change.",spatial=NonSpatial,
            actions=new[] { new { kind="sequence",control=option.Id } }
        };
        using var transport=new ScriptedTrials(() => Pick(rejected),
            () => new { verdict="failed",evidence="Insufficient progress.",milestone_reached=false,additional_fields=0,spatial=NonSpatial },
            () => Pick(approved!),
            () => new { verdict="confirmed",evidence="Scripted approval.",milestone_reached=true,additional_fields=0,spatial=NonSpatial });
        using var client=new HttpClient(transport);
        var planner=new CopperScreenAiStartup(client);
        var first=await planner.RunVerifiedTrialAsync("sk-test-longplay-only",game,default);
        Assert.Equal("retry",first.Status);
        Assert.Equal(rejected.Id,first.SelectedSequence);
        Assert.Equal(rejected.Inputs,Assert.Single(game.TrialMemory).Actions);
        Assert.Equal(before,game.Preview());
        Assert.Equal(fields,game.Fields);
        Assert.Equal(saved.Journal.Steps,game.Steps);
        Assert.Same(beam,game.SearchBranches(pointer,survey,default));
        var retryMenu=beam.Menu(anchor,game.TrialMemory,verified);
        Assert.DoesNotContain(retryMenu,b => b.Id==rejected.Id);
        approved=retryMenu.First(b => b.Effect.Immediate>0);
        var second=await planner.RunVerifiedTrialAsync("sk-test-longplay-only",game,default);
        Assert.Equal("accepted",second.Status);
        Assert.Equal(approved.Id,second.SelectedSequence);
        Assert.Equal(approved.Inputs,game.Steps.Skip(anchor).Select(s => s.Action).ToArray());
        Assert.Equal(approved.Proof.Result,game.Steps[^1].Picture);
        Assert.Equal(fields+approved.Fields,game.Fields);
        Assert.Equal(4,transport.Bodies.Count);
        var choices=new[] { rejected,approved };
        foreach (int i in new[]{0,2})
        {
            Assert.Contains("beamOptions",transport.Bodies[i]);
            Assert.Contains("objectiveCandidates",transport.Bodies[i]);
            Assert.Contains(choices[i/2].Id,transport.Bodies[i]);
            Assert.DoesNotContain("beamOptions",transport.Bodies[i+1]);
            Assert.DoesNotContain(choices[i/2].Proof.Result,transport.Bodies[i]);
        }
        using var replay=session.CreateGameLongplay("",null,LongplayLimits.Default,saved);
        replay.RestoreJournal(game.Steps,default);
        Assert.Equal(game.Preview(),replay.Preview());
    }

    [SequenceCheckpointFact]
    public async Task LongplaySpatialVetoDiscardsDelayedConfirmationAndAllowsReplanning()
    {
        static string PathFor(string name) => Environment.GetEnvironmentVariable("COPPERSCREEN_SEQUENCE_"+name)!;
        var saved=GameLongplayCheckpoint.Read(PathFor("CHECKPOINT"));
        var options=CopperScreenStartupOptions.Parse(["--profile","lightweight-a500-kickstart13",
            "--kickstart",PathFor("ROM"),PathFor("DISK")],AppContext.BaseDirectory);
        using var session=new CopperScreenLightweightSession(options);
        using var game=session.CreateGameLongplay("",null,LongplayLimits.Default,saved with
        {
            Journal=saved.Journal with { Requests=0,EstimatedUsd=0,TrialMemory=null,Milestones=null }
        });
        game.RestoreJournal(saved.Journal.Steps,default);
        game.UseMilestones=true;
        var before=game.Preview();
        var pointer=game.MeasurePointer(default);
        var choice=VerifiedAction.Menu(game.DiscoverControls(pointer,default),pointer,game.Steps.Count,
            game.Fields,true,game.TrialMemory,game.KnownControls).First();
        using var transport=new ScriptedTrials(() => new
        {
            status="probe",expected_change="Close the gap.",milestone_goal="Reach a landmark.",
            milestone_proof="Gap closed.",spatial=new { mode="approach",from=new { x=100,y=100 },to=new { x=200,y=100 } },
            actions=new[] { new { kind="sequence",control=choice.Id } }
        },() => new
        {
            verdict="confirmed",evidence="Contradictory observation.",milestone_reached=true,additional_fields=180,
            spatial=new { mode="approach",from=new { x=80,y=100 },to=new { x=100,y=100 } }
        });
        using var client=new HttpClient(transport);
        var outcome=await new CopperScreenAiStartup(client).RunVerifiedTrialAsync("sk-test-longplay-only",game,default);
        Assert.Equal("retry",outcome.Status);
        Assert.Contains("Insufficient approach",outcome.Evidence);
        Assert.Contains("Nearby",transport.Bodies[1]);
        game.IdleForecast(default,out var map);
        if (map?.Options(game.Steps.Count,[],pointer,null) is { Length: >0 })
            Assert.Contains("ClearPixels",transport.Bodies[0]);
        if (map?.Plan(new(100,100),new(200,100))!=null)
            Assert.Contains("DirectObstruction",transport.Bodies[1]);
        Assert.DoesNotContain("verifiedActions",transport.Bodies[1]);
        Assert.Equal(before,game.Preview());
        Assert.Equal(saved.Journal.Steps,game.Steps);
        Assert.Null(game.Milestones.Active);
        Assert.Empty(game.Milestones.Completed);
        var note=Assert.Single(game.TrialMemory);
        Assert.Equal("uncertain",note.Verdict);
        Assert.Equal(new SpatialGoal("approach",new(100,100),new(200,100)),note.Spatial);
    }

    [SequenceCheckpointFact]
    public async Task VerifiedSequenceUsesLocalInputsAndAnIndependentCheckerCanRejectIt()
    {
        static string PathFor(string name) => Environment.GetEnvironmentVariable("COPPERSCREEN_SEQUENCE_"+name)!;
        var saved = GameLongplayCheckpoint.Read(PathFor("CHECKPOINT"));
        var options = CopperScreenStartupOptions.Parse(["--profile","lightweight-a500-kickstart13",
            "--kickstart",PathFor("ROM"),PathFor("DISK")],AppContext.BaseDirectory);
        Assert.Null(options.Error);
        using var session = new CopperScreenLightweightSession(options);
        using var game = session.CreateGameLongplay("",null,LongplayLimits.Default,saved with
        {
            Journal = saved.Journal with { Requests=0,EstimatedUsd=0,TrialMemory=null,Milestones=null }
        });
        game.RestoreJournal(saved.Journal.Steps,default);
        game.UseMilestones = true;
        var before = game.Preview();
        var pointer = game.MeasurePointer(default);
        var menu = VerifiedAction.Menu(game.DiscoverControls(pointer,default),pointer,
            game.Steps.Count,game.Fields,true,game.TrialMemory,game.KnownControls);
        Assert.NotEmpty(menu);
        var choice = menu.FirstOrDefault(m => m.Observed?.StatusWord != null) ?? menu[0];
        var prior = Assert.IsType<ControlMemory>(choice.Observed);
        using var transport = new ScriptedTrials(() => new
        {
            status="probe",expected_change="The objective is reached.",
            milestone_goal="Make visible progress",milestone_proof="The objective is reached.",spatial=NonSpatial,
            actions=new[] { new { kind="sequence",control=choice.Id } }
        }, () => new { verdict="failed",evidence="Objective not reached.",milestone_reached=false,additional_fields=0 });
        using var client = new HttpClient(transport);
        var outcome = await new CopperScreenAiStartup(client).RunVerifiedTrialAsync("sk-test-longplay-only",game,default);
        Assert.Equal("retry",outcome.Status);
        Assert.Equal(choice.Id,outcome.SelectedSequence);
        Assert.Equal(2,transport.Bodies.Count);
        Assert.Contains("verifiedActions",transport.Bodies[0]);
        Assert.Contains(choice.Id,transport.Bodies[0]);
        Assert.Contains("StatusWord",transport.Bodies[0]);
        Assert.DoesNotContain("StatusWord",transport.Bodies[1]);
        Assert.DoesNotContain("verifiedActions",transport.Bodies[1]);
        Assert.Contains("matched control",transport.Bodies[1]);
        Assert.Contains("additional_fields",transport.Bodies[1]);
        Assert.Equal(choice.Inputs,Assert.Single(game.TrialMemory).Actions);
        Assert.Equal(saved.Journal.Steps,game.Steps);
        Assert.Equal(before,game.Preview());
        Assert.DoesNotContain(VerifiedAction.Menu(game.DiscoverControls(pointer,default),pointer,
            game.Steps.Count,game.Fields,true,game.TrialMemory),m => m.Id == choice.Id);
        var folder = Directory.CreateTempSubdirectory("control-memory-");
        try
        {
            string path = Path.Combine(folder.FullName,"test.game-longplay");
            game.Save(path,false);
            var checkpoint = GameLongplayCheckpoint.Read(path);
            Assert.Equal("other",Assert.Single(checkpoint.Journal.TrialMemory!).Spatial?.Mode);
            using var resumed = session.CreateGameLongplay("",null,LongplayLimits.Default,checkpoint);
            resumed.RestoreJournal(checkpoint.Journal.Steps,default);
            var learned = Assert.Single(resumed.KnownControls,prior.SameControl);
            Assert.Equal(prior.StatusWord,learned.StatusWord);
            Assert.Equal(prior.Rejected+1,learned.Rejected);
            Assert.Equal("Objective not reached.",learned.LastObservation);
            Assert.Equal(before,resumed.Preview());
        }
        finally { folder.Delete(true); }
    }

    [Theory]
    [InlineData(true,false)]
    [InlineData(false,false)]
    [InlineData(true,true)]
    public void StrategyResetRequiresRepeatedFailureWithoutAcceptedProgress(bool automatic,bool progress)
    {
        using var game=new CopperScreenGameLongplay(GuestWithVisibleBoot(),"Observe",LongplayLimits.Default)
            { UseMilestones=true, UseBeamSearch=automatic };
        var stage=new LongplayMilestone("Investigate","Visible result");
        void Probe(int delay,bool accept)
        {
            var plan=new LongplayTrialPlan("probe","Observe a change.",[new("wait","",delay)],stage)
                { Spatial=new("approach",new(20,20),new(100+delay,120)) };
            using var trial=game.BeginTrial(plan,default);
            game.ResolveTrial(trial,new(accept ? "confirmed" : "failed","Observation."),default);
        }
        if (progress) Probe(4,true);
        var before=game.Preview();
        Probe(6,false);
        Assert.Equal(stage,game.Milestones.Active);
        Probe(8,false);
        Assert.Equal(automatic && !progress ? null : stage,game.Milestones.Active);
        Assert.Equal(progress ? 1 : 0,game.Milestones.PartialAdvances);
        Assert.Empty(game.Milestones.Completed);
        Assert.Equal(before,game.Preview());
        Assert.Equal(0,game.Budget.Requests);
    }

    [Fact]
    public void BeamSearchChecksCancellationAndMismatchedReplayProofsBeforeCommit()
    {
        using var game=new CopperScreenGameLongplay(GuestWithVisibleBoot(),"Observe",LongplayLimits.Default)
            { UseMilestones=true };
        var before=game.Preview();
        Assert.Throws<OperationCanceledException>(() => game.SearchBranches(null,new(0,0,[]),new(true)));
        var plan=new LongplayTrialPlan("probe","Observe a change.",
            [new("joystick","left",2),new("joystick","fire",2)],new("Move","Movement"));
        using var trial=game.BeginTrial(plan,default);
        using var sham=game.BeginTrial(plan with { Actions=TrialVariants.Control(plan.Actions) },default,true);
        var proof=new BeamProof(trial.Steps[^1].Picture,sham.Steps[^1].Picture);
        proof.Verify(trial,sham);
        Assert.Throws<InvalidDataException>(() => (proof with { Result="wrong" }).Verify(trial,sham));
        Assert.Throws<InvalidDataException>(() => (proof with { Control="wrong" }).Verify(trial,sham));
        Assert.Equal(before,game.Preview());
        Assert.Empty(game.Steps);
        Assert.Empty(game.TrialMemory);
        Assert.Equal(0,game.Budget.Requests);
    }

    [Fact]
    public void HorizonWaitCountsReleaseAndRespectsInputAndFieldLimits()
    {
        var plan = new LongplayTrialPlan("probe","Observe a change.",
            [new("mouse","left",5),new("wait","",24)],new("Move","Movement"));
        var extended = CopperScreenGameLongplay.ExtendTrial(plan,60,0,0)!;
        Assert.Equal(new GameLongplayAction("wait","",59),extended.Actions[^1]);
        Assert.Equal(91,extended.Actions.Sum(a => a.Frames+1));
        Assert.Equal(24,plan.Actions[^1].Frames);
        var merged = CopperScreenGameLongplay.ExtendTrial(plan,180,CopperScreenGameLongplay.MaxSteps-2,0)!;
        Assert.Equal(2,merged.Actions.Length);
        Assert.Equal(204,merged.Actions[^1].Frames);
        Assert.Null(CopperScreenGameLongplay.ExtendTrial(plan,360,0,CopperScreenGameLongplay.MaxFields-390));
        Assert.Null(CopperScreenGameLongplay.ExtendTrial(plan,360,CopperScreenGameLongplay.MaxSteps-1,0));
        Assert.Null(CopperScreenGameLongplay.ExtendTrial(plan with { Actions=[new("wait","",5)] },60,0,0));
        Assert.Null(CopperScreenGameLongplay.ExtendTrial(plan with { Milestone=null },60,0,0));
    }

    [SequenceCheckpointFact]
    public async Task ScriptedDelayedApprovalCommitsExactlyTheReplayedWait()
    {
        static string PathFor(string name) => Environment.GetEnvironmentVariable("COPPERSCREEN_SEQUENCE_"+name)!;
        var saved=GameLongplayCheckpoint.Read(PathFor("CHECKPOINT"));
        var options=CopperScreenStartupOptions.Parse(["--profile","lightweight-a500-kickstart13",
            "--kickstart",PathFor("ROM"),PathFor("DISK")],AppContext.BaseDirectory);
        using var session=new CopperScreenLightweightSession(options);
        using var game=session.CreateGameLongplay("",null,LongplayLimits.Default,saved with
        {
            Journal=saved.Journal with { Requests=0,EstimatedUsd=0,TrialMemory=null,Milestones=null }
        });
        game.RestoreJournal(saved.Journal.Steps,default);
        game.UseMilestones=true;
        var pointer=game.MeasurePointer(default);
        var choice=VerifiedAction.Menu(game.DiscoverControls(pointer,default),pointer,game.Steps.Count,
            game.Fields,true,game.TrialMemory,game.KnownControls).First();
        int start=game.Fields;
        Func<object> select=() => new
        {
            status="probe",expected_change="A visible change.",
            milestone_goal="Test progress",milestone_proof="Visible change.",spatial=NonSpatial,
            actions=new[] { new { kind="sequence",control=choice.Id } }
        };
        using var transport=new ScriptedTrials(select,() => new
            { verdict="confirmed",evidence="Scripted test.",milestone_reached=true,additional_fields=180,spatial=NonSpatial });
        using var client=new HttpClient(transport);
        var outcome=await new CopperScreenAiStartup(client).RunVerifiedTrialAsync("sk-test-longplay-only",game,default);
        Assert.Equal("accepted",outcome.Status);
        Assert.Equal(2,transport.Bodies.Count);
        Assert.Equal(9,transport.Bodies[1].Split("data:image/png;base64,").Length-1);
        Assert.Equal(start+choice.Fields+180,game.Fields);
        Assert.Equal(new GameLongplayAction("wait","",179),game.Steps[^1].Action);
        Assert.Equal(choice.Inputs,game.TrialMemory.Single().Actions[..^1]);
        Assert.Equal(choice.Observed!.Confirmed+1,Assert.Single(game.KnownControls,choice.Observed.SameControl).Confirmed);
        using var replay=session.CreateGameLongplay("",null,LongplayLimits.Default,saved);
        replay.RestoreJournal(game.Steps,default);
        Assert.Equal(game.Preview(),replay.Preview());
    }

    [Fact]
    public void AlternativeOutcomesExcludeCurrentReplayAndDuplicateOrUnrelatedFailures()
    {
        GameLongplayStep step = new(new("wait", "", 4), "before");
        GameLongplayStep fork = new(new("mouse", "left", 3), "after");
        LongplayTrialNote accepted = new(1, [fork.Action], "advance", "confirmed", "moved");
        LongplayTrialNote failed = new(2, [step.Action], "advance", "failed", "stuck");
        GameLongplayJournal j = new("goal", "", "", "", null, null, "origin", [step, fork],
            28, 3, 5, 0, TrialMemory: [accepted, failed, failed, failed, failed]);
        Assert.Equal(("moved", "stuck"), Assert.Single(CopperScreenGameLongplay.StalledAlternatives([step, step], [j, j])));
        Assert.Empty(CopperScreenGameLongplay.StalledAlternatives(j.Steps, [j]));
        Assert.Empty(CopperScreenGameLongplay.StalledAlternatives([fork], [j]));
    }

    [Fact]
    public void RepeatedStallsBackUpAcrossInteractionsOnlyOnSharedHistory()
    {
        GameLongplayStep wait = new(new("wait", "", 4), "w");
        GameLongplayStep click = new(new("mouse", "left", 4), "c");
        GameLongplayStep[] steps = [wait, click, wait, click, wait];
        LongplayTrialNote failed = new(5, [click.Action], "advance", "failed", "unchanged");
        GameLongplayJournal journal = new("goal", "", "", "", null, null, "origin", steps,
            28, 3, 5, 0, TrialMemory: Enumerable.Repeat(failed, 4).ToArray());
        var history = Enumerable.Repeat(journal, 8).ToList();
        history.Add(journal with { Steps = steps[..3], TrialMemory = null });
        history.Add(journal with { Steps = steps[..1], TrialMemory = null });
        Assert.Equal(1, CopperScreenGameLongplay.SharedStallPivot(steps, history));
        history[0] = journal with { Steps = [click, click, wait, click, wait] };
        Assert.Null(CopperScreenGameLongplay.SharedStallPivot(steps, history));
        Assert.Null(CopperScreenGameLongplay.SharedStallPivot(steps, history.Skip(1).ToList()));
    }

    [Fact]
    public void RecallRequiresExactPrefixAndDistinctConfirmedActions()
    {
        GameLongplayStep step = new(new("wait", "", 4), "picture");
        LongplayTrialNote note = new(1, [step.Action], "advance", "confirmed", "advanced");
        GameLongplayJournal journal = new("goal", "", "", "", null, null, "origin",
            [step, step], 28, 3, 2, 0, TrialMemory: [note]);
        Assert.Empty(CopperScreenGameLongplay.RecallDecisions([step with { Picture = "different" }], [journal]));
        Assert.Empty(CopperScreenGameLongplay.RecallDecisions([step with { Action = new("wait", "", 5) }], [journal]));
        Assert.Empty(CopperScreenGameLongplay.RecallDecisions([step], [journal with { TrialMemory = [note with { Verdict = "failed" }] }]));
        Assert.Same(note, Assert.Single(CopperScreenGameLongplay.RecallDecisions([step], [journal, journal])));
        Assert.Same(note, Assert.Single(CopperScreenGameLongplay.ReplayDecisions([step, step], [journal, journal])));
        Assert.Empty(CopperScreenGameLongplay.ReplayDecisions([step], [journal]));
        Assert.Empty(CopperScreenGameLongplay.ReplayDecisions([step, step with { Picture = "fork" }], [journal]));
        Assert.Empty(CopperScreenGameLongplay.ReplayDecisions([step with { Picture = "fork" }, step], [journal]));
    }

    [AiLongplayPlanTests.OriginMediaFact]
    public async Task Mayhem30OpeningReplaysTheVerifiedBlockerAndOnlyTheAcceptedInputs()
    {
        // Use the normal level code screen on the qualified disks. No live API or guest memory reads.
        using var guest = AiLongplayPlanTests.NewGuest();
        AiLongplayPlanTests.Boot(guest, AiLongplayPlanTests.ReadMedia(), 11600);
        void Input(GameLongplayAction action) => GameLongplayAction.Apply(guest, action, () => guest.ExecuteFrame());
        for (int i = 0; i < 5; i++) Input(new("mouse", "move", 3, -100, -100));
        for (int i = 0; i < 2; i++) Input(new("mouse", "move", 3, 80, 75));
        Input(new("mouse", "left", 5));
        Input(new("wait", "", 120));
        foreach (char letter in "GINLNNIIJL")
        {
            Input(new("key", letter.ToString(), 5));
            Input(new("wait", "", 4));
        }
        Input(new("wait", "", 25));
        Input(new("key", "Return", 6));
        Input(new("wait", "", 160));
        Input(new("mouse", "move", 3, -65, 0));
        Input(new("mouse", "move", 3, -60, 0));
        Input(new("mouse", "left", 5));
        for (int i = 0; i < 3; i++) Input(new("wait", "", 645));
        Input(new("mouse", "left", 5));
        Input(new("wait", "", 200));
        Input(new("wait", "", 175));

        using var origin = new MemoryStream();
        guest.SaveState(origin);
        origin.Position = 0;
        using var game = new CopperScreenGameLongplay(guest.CreateStateCandidate(origin), "Contain the left stream.", LongplayLimits.Default)
        { UseMilestones = true, GuideStart = 0 };
        var before = game.Preview();
        var hints = game.MeasurePointer(default);
        Assert.NotNull(hints);
        Assert.Equal(new LongplayPoint(288, 143), hints.Cursor);
        Assert.Contains(hints.Motion, m => m.At12 == new LongplayPoint(216, 184) && m.DriftPer12.X > 0);
        Assert.Equal(before, game.Preview());
        using var transport = new ScriptedTrials(() => new
        {
            status = "probe", expected_change = "Blocker redirects a walker.",
            milestone_goal = "Contain the left stream", milestone_proof = "The following walker turns back.", spatial=NonSpatial,
            actions = new[]
            {
                new { kind = "mouse", control = "move", frames = 3, x = -68, y = 87 },
                new { kind = "mouse", control = "left", frames = 5, x = 0, y = 0 },
                new { kind = "mouse", control = "move", frames = 3, x = -3, y = -46 },
                new { kind = "mouse", control = "left", frames = 5, x = 0, y = 0 },
                new { kind = "wait", control = "", frames = 300, x = 0, y = 0 }
            }
        }, () => new { verdict = "confirmed", evidence = "The next walker moved left.", milestone_reached = true, additional_fields = 0, spatial=NonSpatial });
        using var http = new HttpClient(transport);
        var outcome = await new CopperScreenAiStartup(http).RunVerifiedTrialAsync("sk-test-longplay-only", game, default);
        Assert.Equal("accepted", outcome.Status);
        Assert.Contains("DriftPer12", transport.Bodies[0]);
        Assert.Contains("idleForecastFieldsAhead", transport.Bodies[0]);
        Assert.DoesNotContain("idleForecastFieldsAhead", transport.Bodies[1]);
        Assert.DoesNotContain("DriftPer12", transport.Bodies[1]);
        Assert.Contains("motionReference", transport.Bodies[1]);
        Assert.Contains("additional_fields", transport.Bodies[1]);
        Assert.Equal(10, transport.Bodies[1].Split("data:image/png;base64,").Length - 1);
        Assert.Equal(321, game.Fields);
        Assert.Equal(5, game.Steps.Count);
        Assert.Equal("2B1EBC0072295913EB57DDB8E34B775602B1697DAD04CA2AA692EFA3700C9F8D", game.Steps[^1].Picture);
        var directory = Directory.CreateTempSubdirectory("mayhem-replay-");
        try { Assert.True(File.Exists(game.Export(directory.FullName, default).Guide)); }
        finally { directory.Delete(recursive: true); }
    }

    [Theory]
    [InlineData(null)]
    [InlineData("gpt-6-luna")]
    public async Task RejectedProbeRollsBackAndOnlySuccessAppearsInCheckedReplay(string? model)
    {
        using var machine = GuestWithVisibleBoot();
        using var state = new MemoryStream();
        machine.SaveState(state);
        state.Position = 0;
        using var game = new CopperScreenGameLongplay(machine.CreateStateCandidate(state), "Get the screen to the green state.", LongplayLimits.Default);
        game.GuideStart = 0;
        byte[] before = game.Preview();
        using var transport = new ScriptedTrials(Plan(2), Judge("failed", "The requested change was not confirmed."),
            Plan(4), Judge("confirmed", "The guest backdrop changed to green."));
        using var http = new HttpClient(transport);
        var planner = model == null ? new CopperScreenAiStartup(http) :
            new CopperScreenAiStartup(http) { TrialModel = new CopperScreenAiModels(model).GameHint };

        var failed = await planner.RunVerifiedTrialAsync("sk-test-longplay-only", game, CancellationToken.None);
        Assert.Equal("retry", failed.Status);
        Assert.Empty(game.Steps);
        Assert.Equal(0, game.Fields);
        Assert.Equal(before, game.Preview());
        Assert.Equal("failed", Assert.Single(game.TrialMemory).Verdict);

        var accepted = await planner.RunVerifiedTrialAsync("sk-test-longplay-only", game, CancellationToken.None);
        Assert.Equal("accepted", accepted.Status);
        Assert.Equal(4, Assert.Single(game.Steps).Action.Frames);
        Assert.Equal(5, game.Fields);
        Assert.False(before.AsSpan().SequenceEqual(game.Preview()));
        Assert.Equal(0, machine.CompletedFrames);
        Assert.Equal(4, game.Budget.Requests);
        Assert.All(transport.Bodies, b => Assert.Contains(
            $"\"model\":\"{model ?? CopperScreenAiStartup.LongplayModel}\"", b));
        Assert.Contains("The requested change was not confirmed", transport.Bodies[2]);
        Assert.DoesNotContain("The requested change was not confirmed", transport.Bodies[3]);
        Assert.All(transport.Bodies, b => Assert.Contains("\"store\":false", b));

        var folder = Directory.CreateTempSubdirectory("verified-trial-");
        try
        {
            string path = Path.Combine(folder.FullName, "private.game-longplay");
            game.Save(path, replace: false);
            var saved = GameLongplayCheckpoint.Read(path);
            Assert.Equal(new[] { "failed", "confirmed" }, saved.Journal.TrialMemory!.Select(n => n.Verdict));
            Assert.Equal(4, Assert.Single(saved.Journal.Steps).Action.Frames);
            var exported = game.Export(folder.FullName, CancellationToken.None);
            Assert.Contains("Wait 4", File.ReadAllText(exported.Guide!));
            Assert.DoesNotContain("Wait 2", File.ReadAllText(exported.Guide!));
            Assert.DoesNotContain("not confirmed", File.ReadAllText(exported.Replay));
        }
        finally { folder.Delete(recursive: true); }
    }

    [Fact]
    public async Task VerifiedTrialsAllowLargeResponseMetadataButStillBoundTheEnvelope()
    {
        using var game = new CopperScreenGameLongplay(GuestWithVisibleBoot(), "Observe the game", LongplayLimits.Default);
        using var transport = new ScriptedTrials(Plan(2), Judge("confirmed", "Green background")) { MetadataBytes = 70 * 1024 };
        using var client = new HttpClient(transport);
        var planner = new CopperScreenAiStartup(client);
        var result = await planner.RunVerifiedTrialAsync("sk-test-longplay-only", game, default);
        Assert.Equal("accepted", result.Status);
        using var large = new ScriptedTrials(Plan(4)) { MetadataBytes = 256 * 1024 };
        using var other = new HttpClient(large);
        await Assert.ThrowsAsync<CopperScreenAiException>(() =>
            new CopperScreenAiStartup(other).RunVerifiedTrialAsync("sk-test-longplay-only", game, default));
        Assert.Equal(3, game.Budget.Requests);
        Assert.Single(game.Steps);
    }

    [Fact]
    public async Task NoVerificationBudgetMeansNoInputOrCheckerRequest()
    {
        using var seed = GuestWithVisibleBoot();
        using var state = new MemoryStream();
        seed.SaveState(state);
        state.Position = 0;
        using var game = new CopperScreenGameLongplay(seed.CreateStateCandidate(state), "Observe the game", new LongplayLimits(1, .2m));
        using var transport = new ScriptedTrials(Plan(2));
        using var http = new HttpClient(transport);
        var result = await new CopperScreenAiStartup(http).RunVerifiedTrialAsync("sk-test-longplay-only", game, CancellationToken.None);
        Assert.Equal("help", result.Status);
        Assert.Single(transport.Bodies);
        Assert.Empty(game.Steps);
        Assert.Equal(0, game.Fields);
    }

    [Fact]
    public async Task CancellationWhileCheckingCannotApplyProposedMoves()
    {
        using var seed = GuestWithVisibleBoot();
        using var state = new MemoryStream();
        seed.SaveState(state);
        state.Position = 0;
        using var game = new CopperScreenGameLongplay(seed.CreateStateCandidate(state), "Observe the game", LongplayLimits.Default);
        byte[] before = game.Preview();
        using var token = new CancellationTokenSource();
        using var transport = new ScriptedTrials(Plan(2), () => { token.Cancel(); return Judge("confirmed", "Backdrop changed.")(); });
        using var http = new HttpClient(transport);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            new CopperScreenAiStartup(http).RunVerifiedTrialAsync("sk-test-longplay-only", game, token.Token));
        Assert.Equal(2, game.Budget.Requests);
        Assert.Empty(game.Steps);
        Assert.Empty(game.TrialMemory);
        Assert.Equal(before, game.Preview());
    }

    [Fact]
    public void StaleProbeCannotReplaceANewerAcceptedGuest()
    {
        using var seed = GuestWithVisibleBoot();
        using var state = new MemoryStream();
        seed.SaveState(state);
        state.Position = 0;
        using var game = new CopperScreenGameLongplay(seed.CreateStateCandidate(state), "Observe the game", LongplayLimits.Default);
        var plan = new LongplayTrialPlan("probe", "Backdrop becomes green", [new("wait", "", 4)]);
        using var stale = game.BeginTrial(plan, CancellationToken.None);
        game.Apply(new("wait", "", 2));
        Assert.Throws<InvalidOperationException>(() => game.ResolveTrial(stale, new("confirmed", "Backdrop changed."), CancellationToken.None));
        Assert.Equal(2, Assert.Single(game.Steps).Action.Frames);
        Assert.Empty(game.TrialMemory);
    }

    [Fact]
    public void RejectsARepeatedSequenceAndStopsAfterFourUnconfirmedTrials()
    {
        using var seed = GuestWithVisibleBoot();
        using var state = new MemoryStream();
        seed.SaveState(state);
        state.Position = 0;
        using var game = new CopperScreenGameLongplay(seed.CreateStateCandidate(state), "Observe the game", LongplayLimits.Default);
        for (int i = 1; i <= 4; i++)
        {
            var plan = new LongplayTrialPlan("probe", "Backdrop becomes green", [new("wait", "", i)]);
            using var trial = game.BeginTrial(plan, CancellationToken.None);
            game.ResolveTrial(trial, new("uncertain", "Cannot read the relevant state."), CancellationToken.None);
            Assert.True(game.PreviouslyTried(plan));
        }
        Assert.True(game.TrialLimitReached);
        Assert.Throws<InvalidOperationException>(() => game.BeginTrial(new("probe", "See a change", [new("wait", "", 5)]), CancellationToken.None));
        game.Budget.Begin();
        var before = game.Preview();
        game.ClearStalledProbes();
        Assert.False(game.TrialLimitReached);
        Assert.Empty(game.TrialMemory);
        Assert.Null(game.LastRejectedPicture);
        Assert.Equal(before, game.Preview());
        Assert.Equal(1, game.Budget.Requests);
        Assert.Throws<InvalidOperationException>(() => game.ClearStalledProbes());
        Assert.Empty(game.Steps);
        Assert.Equal(0, game.Fields);
    }

    [Fact]
    public void MatchedScanIsBoundedAndAControlCannotBeCommitted()
    {
        var seedNote = new LongplayTrialNote(0, [new("mouse", "left", 2), new("wait", "", 55)],
            "Backdrop becomes green", "failed", "No visible change.");
        var plans = CopperScreenAiStartup.MatchedClickVariants(seedNote).ToArray();
        Assert.Equal(10, plans.Length);
        Assert.All(plans, p => Assert.True(p.IsValid()));
        Assert.Contains(plans, p => p.Actions[0] == new GameLongplayAction("mouse", "move", 17, 0, -2));
        using var machine = GuestWithVisibleBoot();
        using var state = new MemoryStream();
        machine.SaveState(state);
        state.Position = 0;
        using var game = new CopperScreenGameLongplay(machine.CreateStateCandidate(state), "Observe the game", LongplayLimits.Default);
        var controlActions = plans[0].Actions.ToArray();
        controlActions[1] = new("wait", "", controlActions[1].Frames);
        using var control = game.BeginTrial(plans[0] with { Actions = controlActions }, CancellationToken.None, comparisonOnly: true);
        Assert.Throws<InvalidOperationException>(() => game.ResolveTrial(control, new("confirmed", "Backdrop changed."), CancellationToken.None));
        Assert.Empty(game.Steps);
    }

    [Fact]
    public void IdleForecastUsesPrivateTimeAndHonorsCancellation()
    {
        using var guest = GuestWithVisibleBoot();
        using var game = new CopperScreenGameLongplay(guest, "Reach the door", LongplayLimits.Default);
        var before = game.Preview();
        var forecast = game.IdleForecast(default);
        Assert.Equal(new[] { 120, 240 }, forecast.Select(f => f.Fields));
        Assert.NotEqual(before, forecast[0].Picture);
        Assert.Throws<OperationCanceledException>(() => game.IdleForecast(new CancellationToken(true)));
        Assert.Equal(before, game.Preview());
        Assert.Equal(0, guest.CompletedFrames);
        Assert.Empty(game.Steps);
        Assert.Equal(0, game.Budget.Requests);
    }

    [Fact]
    public void MagnifiedDetailPreservesGuestCoordinatesAtEdges()
    {
        var raster = Enumerable.Range(0, 200 * 120).ToArray();
        var detail = CopperScreenGameLongplay.Magnify(raster, new(200, 120, new(199, 119), []));
        Assert.Equal(new LongplayPoint(72, 24), detail.Origin);
        Assert.Equal(raster[24 * 200 + 72], detail.Pixels[3 * 512 + 3]);
        Assert.Equal(raster[25 * 200 + 73], detail.Pixels[4 * 512 + 4]);
        Assert.Equal(raster[^1], detail.Pixels[^1]);
    }

    [Fact]
    public void AimUsesMeasuredMotionAndPreservesSetupAndWithdrawal()
    {
        GameLongplayAction[] seed = [new("mouse","left",3), new("mouse","move",4,18,8),
            new("wait","",5), new("mouse","left",4), new("mouse","move",2,-12,1)];
        var pointer = new LongplayPointer(320,200,new(60,40),
            [new(new(84,46),new(6,0)),new(new(212,45),new(0,4))]);
        var choices = CopperScreenGameLongplay.AimVariants(seed,1,3,pointer).ToArray();
        Assert.Equal(new GameLongplayAction("mouse","move",4,24,6),choices[0][1]);
        Assert.All(choices, a =>
        {
            Assert.True(LongplayTrialPlan.ValidActions(a,true));
            Assert.Equal(seed[0],a[0]);
            Assert.Equal("wait",a[2].Kind);
            Assert.InRange(a[2].Frames,1,11);
            Assert.Equal(seed[4],a[4]);
            Assert.InRange(a[1].X,16,24);
            Assert.Equal(a[3] with { Control="move" },TrialVariants.Control(a)[3]);
        });
        Assert.Equal(18,seed[1].X);
        Assert.Contains(choices,a => a[2].Frames == 11 && a[3] == seed[3]);
        Assert.Contains(choices,a => a[2].Frames == 1 && a[3] == seed[3]);
        var early = CopperScreenGameLongplay.AimVariants([seed[1],seed[3]],0,1,pointer).First();
        Assert.Equal(21,early[0].X);
    }

    [Fact]
    public void HorizontalCalibrationNeedsBothTranslationsNearEdge()
    {
        static int[] Frame(int offset)
        {
            var pixels = new int[128*96];
            for (int y=91;y<95;y++) Array.Fill(pixels,1,y*128+60+offset,5);
            return pixels;
        }
        var still = Frame(0);
        Assert.Null(LongplayPointer.Measure(128,96,still,still,still,Frame(-20),still,true));
        var measured = LongplayPointer.Measure(128,96,still,still,still,Frame(-20),Frame(20),true);
        Assert.Equal(new LongplayPoint(62,92),measured?.Cursor);
    }

    [Fact]
    public void DiscoveryRejectsSharedAnimationAndOneOffChanges()
    {
        int[] first = [1,2,3,4,5], baseline = [1,0,0,0,0];
        int[] second = [2,3,3,4,5], control = [2,0,1,0,0];
        var repeat = CopperScreenGameLongplay.RepeatedResponse(first,baseline,second,control);
        Assert.Equal(2,repeat.Count);
        Assert.Equal(new LongplayPoint(3,0),repeat.Centre);
        Assert.Null(CopperScreenGameLongplay.RepeatedResponse(first,first,second,control).Centre);
    }

    [Fact]
    public void JointCounterRequiresBothOmissionsToPreserveBaseline()
    {
        var effect = new CounterEffect(32,42,"12","11","12");
        Assert.Equal(effect,Assert.Single(CopperScreenGameLongplay.JointEffects([effect],[effect])));
        Assert.Empty(CopperScreenGameLongplay.JointEffects([effect],[]));
        Assert.Empty(CopperScreenGameLongplay.JointEffects([effect],[effect with { X=12 }]));
        var drifting = effect with { Control="13" };
        Assert.Empty(CopperScreenGameLongplay.JointEffects([drifting],[drifting]));
    }

    [Fact]
    public void DiscoveryUsesAlignedLabelsAndBoundedPointerTravel()
    {
        var pointer = new LongplayPointer(320,200,new(310,180),[]);
        ScreenNumber Label(int x,int y,int quality=94) => new(x,y,12,10,"07",quality);
        var aims = CopperScreenGameLongplay.ControlLocations(pointer,
            [Label(20,10),Label(60,11),Label(85,10),Label(15,10,57),Label(222,108)]).ToArray();
        Assert.Equal(3,aims.Length);
        Assert.Equal(new LongplayPoint(13,7),aims[0]);
        var travel = CopperScreenGameLongplay.Travel(pointer.Cursor,aims[0]);
        Assert.True(LongplayTrialPlan.ValidActions(travel));
        Assert.Equal(aims[0].X,pointer.Cursor.X+travel.Sum(a => a.X));
        Assert.Equal(aims[0].Y,pointer.Cursor.Y+travel.Sum(a => a.Y));
    }

    [Fact]
    public void SurveyIsBoundedCachedAndCannotAdvanceTheGuest()
    {
        using var game = new CopperScreenGameLongplay(GuestWithVisibleBoot(),"Observe the game",LongplayLimits.Default);
        var before = game.Preview();
        Assert.Throws<OperationCanceledException>(() => game.DiscoverControls(null,new(true)));
        var survey = game.DiscoverControls(null,default);
        Assert.Equal(10,survey.Tested);
        Assert.Empty(survey.Responses);
        Assert.InRange(survey.Fields,1,3200);
        Assert.Same(survey,game.DiscoverControls(null,default));
        Assert.Equal(before,game.Preview());
        Assert.Empty(game.Steps);
        Assert.Empty(game.TrialMemory);
        Assert.Equal(0,game.Budget.Requests);
        game.Apply(new("wait","",2));
        Assert.NotSame(survey,game.DiscoverControls(null,default));
    }

    [Fact]
    public void ClickCalibrationStaysPrivateAndSkipsUnsupportedInputs()
    {
        using var machine = GuestWithVisibleBoot();
        using var state = new MemoryStream();
        machine.SaveState(state);
        state.Position = 0;
        using var game = new CopperScreenGameLongplay(machine.CreateStateCandidate(state), "Observe the game", LongplayLimits.Default);
        var before = game.Preview();
        GameLongplayAction[] seed = [new("mouse","move",2,4,0),new("mouse","left",3),new("wait","",4)];
        Assert.Null(game.CalibrateClick([new("wait","",4)],default));
        Assert.Null(game.CalibrateClick([new("mouse","left",3,1,1)],default));
        Assert.Throws<OperationCanceledException>(() => game.CalibrateClick(seed,new(true)));
        var result = Assert.IsType<ClickCalibration>(game.CalibrateClick(seed,default));
        Assert.Null(result.Correction);
        Assert.InRange(result.Search.FieldsSimulated,1,2400);
        Assert.Equal(before,game.Preview());
        Assert.Empty(game.Steps);
        Assert.Empty(game.TrialMemory);
        Assert.Equal(0,game.Budget.Requests);
    }

    [Fact]
    public void PointerMeasurementRequiresMatchingTranslationsAndTracksSmallMovingObjects()
    {
        const int width = 128, height = 96;
        static int[] Frame(int pointer, int actor)
        {
            var image = new int[width * height];
            for (int y = -2; y <= 2; y++)
            for (int x = -2; x <= 2; x++)
            {
                image[(40 + pointer + y) * width + 60 + pointer + x] = 1;
                image[(80 + y) * width + actor + x] = 2;
            }
            return image;
        }
        var current = Frame(0, 20);
        var idle = Frame(0, 25);
        var later = Frame(0, 30);
        var minus = Frame(-LongplayPointer.Offset, 25);
        var plus = Frame(LongplayPointer.Offset, 25);
        var hints = LongplayPointer.Measure(width, height, current, idle, later, minus, plus);
        Assert.NotNull(hints);
        Assert.Equal(new LongplayPoint(60, 40), hints.Cursor);
        Assert.Equal(new LongplayMotion(new(25, 80), new(5, 0)), Assert.Single(hints.Motion));
        Assert.Null(LongplayPointer.Measure(width, height, current, idle, later, minus, idle));
        Assert.Null(LongplayPointer.Measure(width, height, current, idle, later, minus, Frame(10, 25)));
    }

    [Fact]
    public void MatchedClickKeepsPointerWithdrawalAndElapsedTime()
    {
        GameLongplayAction[] actions = [new("mouse", "move", 3, 70, -30),
            new("mouse", "left", 5), new("wait", "", 4), new("mouse", "move", 3, -35, -20),
            new("wait", "", 75)];
        var plan = new LongplayTrialPlan("probe", "The door opens", actions, new("Open door", "Open doorway"));
        var control = CopperScreenAiStartup.WithoutFinalClick(plan);
        Assert.NotNull(control);
        Assert.Equal(actions[0], control.Actions[0]);
        Assert.Equal(new GameLongplayAction("mouse", "move", 5), control.Actions[1]);
        Assert.Equal(actions[2..], control.Actions[2..]);
        Assert.Null(CopperScreenAiStartup.WithoutFinalClick(control));
        var variants = CopperScreenAiStartup.MatchedClickVariants(
            new(0, actions, plan.Expected, "failed", "Missed", true, true)).ToArray();
        Assert.NotEmpty(variants);
        Assert.All(variants, v => Assert.Equal(actions[1..], v.Actions[1..]));
    }

    [Fact]
    public void LongWaitSweepVariesActualPressTimeWithoutChangingAimOrFollowThrough()
    {
        GameLongplayAction aim = new("mouse", "move", 3, -9, -3);
        GameLongplayAction wait = new("wait", "", 205);
        foreach (bool waitFirst in new[] { true, false })
        {
            GameLongplayAction[] actions = [waitFirst ? wait : aim, waitFirst ? aim : wait,
                new("mouse", "left", 5), new("wait", "", 430)];
            var plans = CopperScreenAiStartup.MatchedClickVariants(
                new(0, actions, "Switch opens", "failed", "Missed", true, true)).ToArray();
            Assert.InRange(plans.Length, 2, 10);
            Assert.Equal(new[] { 175, 235 }, plans.Take(2).Select(p => p.Actions[waitFirst ? 0 : 1].Frames));
            Assert.All(plans.Take(2), p =>
            {
                Assert.Equal(aim, p.Actions[waitFirst ? 1 : 0]);
                Assert.Equal(actions[2..], p.Actions[2..]);
                Assert.True(LongplayTrialPlan.ValidActions(p.Actions, true));
            });
        }
    }

    [Fact]
    public void DelayedAimPreservesPressTimeAndEarlyClickRemovesOnlyInterveningWaits()
    {
        GameLongplayAction[] actions = [new("key", "F1", 4), new("mouse", "move", 3, 26, -11),
            new("wait", "", 12), new("wait", "", 2), new("mouse", "left", 5), new("wait", "", 120)];
        var plans = CopperScreenAiStartup.MatchedClickVariants(
            new(0, actions, "A switch opens", "failed", "Missed", true, true)).ToArray();
        Assert.InRange(plans.Length, 2, 10);
        Assert.Equal(new[] { actions[0], actions[2], actions[3], actions[1], actions[4], actions[5] }, plans[0].Actions);
        Assert.Equal(new[] { actions[0], actions[1], actions[4], actions[5] }, plans[1].Actions);
        Assert.All(plans, p => Assert.True(LongplayTrialPlan.ValidActions(p.Actions, true)));
    }

    [Fact]
    public void FullBatchSweepPreservesSetupAndMatchedControlRemovesOnlyTheLastPress()
    {
        GameLongplayAction[] actions =
        [
            new("key", "F1", 4), new("mouse", "move", 3, 10, 60), new("mouse", "left", 5),
            new("wait", "", 4), new("mouse", "move", 3, 100, -30), new("mouse", "move", 3, 98, 1),
            new("mouse", "left", 6, 2, -3), new("wait", "", 95)
        ];
        var note = new LongplayTrialNote(0, actions, "A bridge appears", "failed", "Missed", true, true);
        var variants = CopperScreenAiStartup.MatchedClickVariants(note).ToArray();
        Assert.InRange(variants.Length, 1, 10);
        foreach (var variant in variants)
        {
            Assert.True(LongplayTrialPlan.ValidActions(variant.Actions, true));
            Assert.Equal(actions[..5], variant.Actions[..5]);
            Assert.NotEqual(actions[5], variant.Actions[5]);
            Assert.Equal(actions[6..], variant.Actions[6..]);
            var control = CopperScreenAiStartup.WithoutFinalClick(variant)!;
            Assert.Equal(variant.Actions[..6], control.Actions[..6]);
            Assert.Equal(new GameLongplayAction("mouse", "move", 6, 2, -3), control.Actions[6]);
            Assert.Equal(actions[7], control.Actions[7]);
            Assert.Null(CopperScreenAiStartup.WithoutFinalClick(control));
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AnimationWithoutClickEffectSkipsCheckerAndCannotEnterReplay(bool explore)
    {
        using var game = new CopperScreenGameLongplay(GuestWithVisibleBoot(), "Reach the door", LongplayLimits.Default)
        { UseMilestones = true, EnableExperiments = explore };
        var before = game.Preview();
        Func<object> Click(int dx) => () => new
        {
            status = "probe", expected_change = "Door opens",
            milestone_goal = "Open the door", milestone_proof = "The door is open", spatial=NonSpatial,
            actions = new[]
            {
                new { kind = "mouse", control = "move", frames = 2, x = dx, y = 0 },
                new { kind = "mouse", control = "left", frames = 2, x = 0, y = 0 }
            }
        };
        using var transport = new ScriptedTrials(Click(1), Click(2));
        using var client = new HttpClient(transport);
        var planner = new CopperScreenAiStartup(client);
        for (int i = 0; i < (explore ? 2 : 3); i++)
            Assert.Equal("retry", (await planner.RunVerifiedTrialAsync("sk-test-longplay-only", game, default)).Status);
        Assert.Equal(2, transport.Bodies.Count);
        Assert.All(transport.Bodies,b => Assert.Contains("controlResponses",b));
        Assert.Equal(2, game.Budget.Requests);
        Assert.All(game.TrialMemory.Take(2), n => Assert.True(n.NoClickEffect));
        if (explore)
        {
            Assert.DoesNotContain("localExperiments", transport.Bodies[0]);
            Assert.Contains("localExperiments", transport.Bodies[1]);
            var search = Assert.IsType<TrialSearch>(game.TakeSearch());
            Assert.Equal(8, search.Results.Length);
            Assert.Single(search.Representatives);
            Assert.Null(game.TakeSearch());
        }
        else Assert.Contains("sweep", game.TrialMemory.Last().Evidence);
        Assert.NotNull(game.MissedAim);
        Assert.Contains("Immediately BEFORE", transport.Bodies[1]);
        Assert.Null(game.MeasurePointer(default));
        Assert.Equal(before, game.Preview());
        Assert.Empty(game.Steps);
        Assert.Equal(0, game.Fields);
    }

    [Fact]
    public async Task MilestoneSurvivesRejectionAndCompletesOnlyWithIndependentProof()
    {
        using var machine = GuestWithVisibleBoot();
        using var origin = new MemoryStream();
        machine.SaveState(origin);
        origin.Position = 0;
        using var game = new CopperScreenGameLongplay(machine.CreateStateCandidate(origin), "Start the guest and display green.", LongplayLimits.Default)
        { UseMilestones = true, GuideStart = 0 };
        using var transport = new ScriptedTrials(
            () => new
            {
                status = "probe", expected_change = "Backdrop becomes green",
                milestone_goal = "Reach the visible boot state", milestone_proof = "The backdrop is green.", spatial=NonSpatial,
                actions = new[] { new { kind = "wait", control = "", frames = 2, x = 0, y = 0 } }
            },
            () => new { verdict = "failed", evidence = "Not enough evidence.", milestone_reached = false, additional_fields = 0 },
            () => new
            {
                status = "probe", expected_change = "Backdrop becomes green",
                milestone_goal = "Ignore pending milestone", milestone_proof = "Anything.", spatial=NonSpatial,
                actions = new[] { new { kind = "wait", control = "", frames = 4, x = 0, y = 0 } }
            },
            () => new { verdict = "confirmed", evidence = "The backdrop visibly turned green.", milestone_reached = true, additional_fields = 0, spatial=NonSpatial });
        using var client = new HttpClient(transport);
        var planner = new CopperScreenAiStartup(client);
        var a = await planner.RunVerifiedTrialAsync("sk-test-longplay-only", game, CancellationToken.None);
        Assert.Equal("retry", a.Status);
        Assert.Equal("Reach the visible boot state", game.Milestones.Active?.Goal);
        Assert.Empty(game.Steps);
        var b = await planner.RunVerifiedTrialAsync("sk-test-longplay-only", game, CancellationToken.None);
        Assert.Equal("accepted", b.Status);
        Assert.Contains("Milestone reached:", b.Evidence);
        Assert.Null(game.Milestones.Active);
        Assert.Equal("Reach the visible boot state", Assert.Single(game.Milestones.Completed).Goal);
        Assert.All(transport.Bodies.Skip(1), request => Assert.Contains("Reach the visible boot state", request));
        Assert.DoesNotContain("Ignore pending milestone", transport.Bodies[3]);

        var folder = Directory.CreateTempSubdirectory("milestone-track-");
        try
        {
            string path = Path.Combine(folder.FullName, "private.game-longplay");
            game.Save(path, false);
            var saved = GameLongplayCheckpoint.Read(path);
            Assert.Equal(game.Milestones.Completed, saved.Journal.Milestones!.Completed);
            Assert.All(saved.Journal.TrialMemory!, note => Assert.True(note.Strategic));
            Assert.DoesNotContain("visible boot state", File.ReadAllText(game.Export(folder.FullName, CancellationToken.None).Replay));
        }
        finally { folder.Delete(recursive: true); }
    }

    [Fact]
    public void LongerMilestoneBatchIsBoundedAndNotAdmittedToSingleProbeMode()
    {
        GameLongplayAction[] actions = [new("wait", "", 649), new("wait", "", 649), new("wait", "", 99)];
        Assert.False(LongplayTrialPlan.ValidActions(actions));
        Assert.True(LongplayTrialPlan.ValidActions(actions, milestone: true));
        Assert.False(LongplayTrialPlan.ValidActions([..actions, new("wait", "", 1)], milestone: true));
    }

    [Theory]
    [InlineData(650, false)]
    [InlineData(649, true)]
    public void LimitCountsReleaseField(int frames, bool expected) =>
        Assert.Equal(expected, LongplayTrialPlan.ValidActions([new("wait", "", frames)]));

    private static Func<object> Plan(int fields) => () => new
    {
        status = "probe", expected_change = "Backdrop becomes green",
        actions = new[] { new { kind = "wait", control = "", frames = fields, x = 0, y = 0 } }
    };

    private static Func<object> Judge(string verdict, string evidence) => () => new { verdict, evidence, additional_fields = 0 };

    private static LightweightA500Machine GuestWithVisibleBoot()
    {
        byte[] rom = new byte[256 * 1024];
        BinaryPrimitives.WriteUInt32BigEndian(rom.AsSpan(), 0x70000);
        BinaryPrimitives.WriteUInt32BigEndian(rom.AsSpan(4), 0xFC0100);
        ushort[] code = [0x33FC, 0x00F0, 0x00DF, 0xF180, 0x60FE];
        for (int i = 0; i < code.Length; i++) BinaryPrimitives.WriteUInt16BigEndian(rom.AsSpan(0x100 + i * 2), code[i]);
        var machine = new LightweightA500Machine(new());
        machine.LoadKickstart(rom);
        machine.Reset();
        return machine;
    }

    private sealed class ScriptedTrials(params Func<object>[] replies) : HttpMessageHandler
    {
        internal int MetadataBytes { get; init; }
        internal List<string> Bodies { get; } = [];
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            Bodies.Add(await request.Content!.ReadAsStringAsync(token));
            var text = JsonSerializer.Serialize(replies[Bodies.Count - 1]());
            return new(System.Net.HttpStatusCode.OK)
            {
                Content = new StringContent(JsonSerializer.Serialize(new
                {
                    status = "completed",
                    metadata = new string('x', MetadataBytes),
                    output = new[] { new { type = "message", content = new[] { new { type = "output_text", text } } } },
                    usage = new { input_tokens = 20, output_tokens = 15 }
                }))
            };
        }
    }
}
