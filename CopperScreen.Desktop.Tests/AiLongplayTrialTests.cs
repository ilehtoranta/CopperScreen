using System.Buffers.Binary;
using System.Text.Json;
using CopperMod.Amiga.Lightweight;
using CopperScreen;

namespace CopperScreen.Tests;

public sealed class AiLongplayTrialTests
{
#if COPPERPLAY_LESSONS
    // A one-plane synthetic guest displays DEFEAT from the first whole frame onward.
    // The test checks a repeated terminal observation, not the cause of the loss.
    private static LightweightA500Machine LossGuest()
    {
        var m=GuestWithVisibleBoot();
        m.Cpu.Stopped=true;
        var ram=System.Runtime.InteropServices.MemoryMarshal.AsMemory(m.ChipRam).Span;
        int[][] letters=[[30,17,17,17,17,17,30],[31,16,16,30,16,16,31],[31,16,16,30,16,16,16],
            [31,16,16,30,16,16,31],[14,17,17,31,17,17,17],[31,4,4,4,4,4,4]];
        for(int i=0;i<letters.Length;i++)
        for(int y=0;y<21;y++)
        for(int x=0;x<15;x++)
        {
            int column=96+18*i+x;
            if((letters[i][y/3] & (16>>(x/3)))!=0)
                ram[0x10000+(96+y)*40+column/8]|=(byte)(128>>(column%8));
        }
        // Reset the bitplane address each frame.
        ushort[] list=[0xe0,1,0xe2,0,0xffff,0xfffe];
        for(int i=0;i<list.Length;i++) BinaryPrimitives.WriteUInt16BigEndian(ram[(0x4000+2*i)..],list[i]);
        var clock=m.Cycle;
        void Write(uint reg,ushort value)=>m.WriteWord(0xdff000+reg,value,ref clock,default);
        Write(0x080,0); Write(0x082,0x4000);
        Write(0x08e,0x2c81); Write(0x090,0x2cc1); Write(0x092,0x38); Write(0x094,0xd0);
        Write(0x100,0x1200); Write(0x182,0xfff); Write(0x096,0x8380);
        m.Cpu.Cycles=m.Cycle;
        return m;
    }

    [Fact]
    public void LessonsRememberAReproducedDefeatWithoutAdvancingTheRecording()
    {
        var folder=Directory.CreateTempSubdirectory("lesson-loss-");
        try
        {
            using var seed=new CopperScreenGameLongplay(LossGuest(),"Finish",LongplayLimits.Default);
            seed.UseKnowledge(folder.FullName,true);
            seed.StartDirect();
            seed.QueueDirect([new(["joystick/right"],4,0,0)]);
            seed.ExecuteDirect(default);
            string end=seed.SequenceAnchor();
            seed.ObserveProgress("failed",null,null,default);
            Assert.Equal(4,seed.Fields);
            Assert.Equal(end,seed.SequenceAnchor());
            using var fresh=new CopperScreenGameLongplay(LossGuest(),"Finish",LongplayLimits.Default);
            fresh.UseKnowledge(folder.FullName,false);
            var hint=Assert.Single(fresh.LessonAdvice());
            Assert.Equal("failure",hint.Result);
            Assert.Equal("joystick/right",Assert.Single(hint.Input.Held));
            Assert.Equal(4,hint.Input.Fields);
        }
        finally {folder.Delete(true);}
    }

    [Fact]
    public async Task LessonsReopenAcrossDirectSessionsAndReachThePlannerOnlyAtMatchingPrefixes()
    {
        var folder=Directory.CreateTempSubdirectory("lessons-");
        try
        {
            using var seed=new CopperScreenGameLongplay(GuestWithVisibleBoot(),"Finish",LongplayLimits.Default);
            string opening=seed.SequenceAnchor();
            seed.UseKnowledge(folder.FullName,true);
            var marker=new ProgressReport("First checkpoint",null,null,null);
            using var moves=new ScriptedTrials(
                ()=>new {status="move",actions=new CopperPlay.InputSegment[]{new(["joystick/fire"],3,0,0),new([],2,0,0)}},
                ()=>new {status="move",current=marker,actions=new CopperPlay.InputSegment[]{new([],1,0,0)}},
                ()=>new {status="failed",prior=marker,actions=Array.Empty<CopperPlay.InputSegment>()});
            using var http=new HttpClient(moves);
            Assert.Equal("Failure reported",await new CopperScreenAiStartup(http).RunDirect("sk-test-longplay-only",seed,true,default));
            var path=Path.Combine(folder.FullName,"CopperPlay.skills","games",seed.MemoryScope,"lessons-v1.bin");
            var context=new CopperPlay.LessonContext(seed.MemoryScope,
                opening,"Finish");
            var saved=File.ReadAllBytes(path);
            var restored=CopperPlay.LessonLibrary.Open(saved,seed.MemoryScope);
            var lesson=Assert.Single(restored.Find(context));
            Assert.True(lesson.Succeeded);
            Assert.Equal("First checkpoint",lesson.Proof.Check);
            Assert.Equal(2,lesson.Steps.Count);

            using var fresh=new CopperScreenGameLongplay(GuestWithVisibleBoot(),"Finish",LongplayLimits.Default);
            fresh.UseKnowledge(folder.FullName,true);
            Assert.Equal("joystick/fire",Assert.Single(Assert.Single(fresh.LessonAdvice()).Input.Held));
            using var stop=new ScriptedTrials(()=>new {status="help",actions=Array.Empty<CopperPlay.InputSegment>()});
            using var client=new HttpClient(stop);
            Assert.Equal("Help requested",await new CopperScreenAiStartup(client).RunDirect("sk-test-longplay-only",fresh,true,default));
            Assert.Contains("priorLessons",Assert.Single(stop.Bodies));
            Assert.Empty(fresh.Steps);
            fresh.QueueDirect([new(["joystick/fire"],3,0,0)]);
            fresh.ExecuteDirect(default);
            var second=Assert.Single(fresh.LessonAdvice());
            Assert.Empty(second.Input.Held);
            Assert.Equal(2,second.Input.Fields);

            using var other=new CopperScreenGameLongplay(GuestWithVisibleBoot(),"Other",LongplayLimits.Default);
            other.UseKnowledge(folder.FullName,false);
            Assert.Empty(other.LessonAdvice());
            using var off=new CopperScreenGameLongplay(GuestWithVisibleBoot(),"Finish",LongplayLimits.Default);
            off.StartDirect();
            Assert.Empty(off.LessonAdvice());
            using var changed=new CopperScreenGameLongplay(GuestWithVisibleBoot(),"Finish",LongplayLimits.Default);
            changed.UseKnowledge(folder.FullName,true);
            changed.StartDirect();
            changed.QueueDirect([new(["joystick/fire"],2,0,0)]);
            changed.ExecuteDirect(default);
            Assert.Empty(changed.LessonAdvice());
            Assert.Equal(saved,File.ReadAllBytes(path));
        }
        finally {folder.Delete(true);}
    }

    [Fact]
    public void LessonsMergeWithoutOverwritingConcurrentEvidenceOrCorruptArchives()
    {
        var folder=Directory.CreateTempSubdirectory("lesson-merge-");
        try
        {
            using var a=new CopperScreenGameLongplay(GuestWithVisibleBoot(),"Finish",LongplayLimits.Default);
            using var b=new CopperScreenGameLongplay(GuestWithVisibleBoot(),"Finish",LongplayLimits.Default);
            a.UseKnowledge(folder.FullName,false);
            b.UseKnowledge(folder.FullName,false);
            string origin=a.SequenceAnchor();
            static void Complete(CopperScreenGameLongplay game,string direction)
            {
                game.StartDirect();
                game.QueueDirect([new([direction],2,0,0)]);
                game.ExecuteDirect(default);
                game.RecordCompletion("Confirmed endpoint",null,default);
            }
            Complete(a,"joystick/left");
            Complete(b,"joystick/right");
            var file=Directory.GetFiles(folder.FullName,"lessons-v1.bin",SearchOption.AllDirectories).Single();
            var bytes=File.ReadAllBytes(file);
            var library=CopperPlay.LessonLibrary.Open(bytes,a.MemoryScope);
            var context=new CopperPlay.LessonContext(a.MemoryScope,origin,"Finish");
            Assert.Equal(2,library.Find(context).Length);
            bytes[^1]^=1;
            File.WriteAllBytes(file,bytes);
            using var reopened=new CopperScreenGameLongplay(GuestWithVisibleBoot(),"Finish",LongplayLimits.Default);
            reopened.UseKnowledge(folder.FullName,false);
            Assert.Empty(reopened.LessonAdvice());
            Complete(reopened,"joystick/fire");
            Assert.Equal(bytes,File.ReadAllBytes(file));
        }
        finally {folder.Delete(true);}
    }
#endif

#if COPPERPLAY_PROGRESS_GRAPH
    [Fact]
    public void StrategyRebuildsFromExecutedInputsOnly()
    {
        var folder=Directory.CreateTempSubdirectory("strategy-");
        try
        {
            using var seed=new CopperScreenGameLongplay(GuestWithVisibleBoot(),"Explore",LongplayLimits.Default);
            seed.UseKnowledge(folder.FullName,false);
            seed.StartDirect();
            for(int i=0;i<8;i++)
            {
                seed.QueueDirect([new(["joystick/left"],2,0,0)]);
                if(i==0) Assert.Null(seed.StrategyAdvice);
                seed.ExecuteDirect(default);
            }
            var expected=Assert.IsType<CopperScreenGameLongplay.Advice>(seed.StrategyAdvice);
            Assert.Equal("Recover",expected.Policy);
            Assert.NotEmpty(expected.Candidates);
            Assert.DoesNotContain("joystick/left",expected.Candidates);
            Assert.All(expected.Candidates,c=>Assert.Contains(c,GameLongplayAction.Available(false)));
            using var restored=new CopperScreenGameLongplay(GuestWithVisibleBoot(),"Explore",LongplayLimits.Default);
            restored.UseKnowledge(folder.FullName,false);
            restored.StartDirect();
            restored.RestoreJournal(seed.Steps,default);
            Assert.Equal(expected.Policy,restored.StrategyAdvice!.Policy);
            Assert.Equal(expected.Candidates,restored.StrategyAdvice.Candidates);
        }
        finally {folder.Delete(true);}
    }

    [Fact]
    public async Task DirectRecallsConfirmedPrefixThenExploresAfterDeath()
    {
        var folder=Directory.CreateTempSubdirectory("progress-");
        try
        {
            var marker=new ProgressReport("Next stage",5500,2,null);
            using var seed=new CopperScreenGameLongplay(GuestWithVisibleBoot(),"Finish",LongplayLimits.Default);
            seed.UseKnowledge(folder.FullName,true);
            using var handler=new ScriptedTrials(
                ()=>new {status="move",actions=new CopperPlay.InputSegment[]{new(["joystick/fire"],3,0,0)}},
                ()=>new {status="move",current=marker,actions=new CopperPlay.InputSegment[]{new([],4,0,0)}},
                ()=>new {status="failed",prior=marker,actions=Array.Empty<CopperPlay.InputSegment>()});
            using var http=new HttpClient(handler);
            Assert.Equal("Failure reported",await new CopperScreenAiStartup(http).RunDirect("sk-test-longplay-only",seed,true,default));
            var path=Directory.GetFiles(folder.FullName,"progress-v1.bin",SearchOption.AllDirectories).Single();
            var controls=GameLongplayAction.Available(false);
            var graph=CopperPlay.ProgressGraph.Open(File.ReadAllBytes(path),seed.MemoryScope,controls);
            Assert.Equal(3,graph.Edges.Length);
            var milestone=Assert.Single(graph.Edges,e=>e.Verified());
            Assert.Equal(5500,CopperPlay.RouteReading.Known(milestone.Score));
            Assert.Equal(milestone.To,graph.Edges.Single(e=>e.Result==CopperPlay.ProgressResult.Failed).From);
            using var fresh=new CopperScreenGameLongplay(GuestWithVisibleBoot(),"Finish [route: fast score>=5000]",LongplayLimits.Default);
            fresh.UseKnowledge(folder.FullName,false);
            using var explore=new ScriptedTrials(()=>new {status="help",actions=Array.Empty<CopperPlay.InputSegment>()});
            using var next=new HttpClient(explore);
            Assert.Equal("Help requested",await new CopperScreenAiStartup(next).RunDirect("sk-test-longplay-only",fresh,true,default));
            Assert.Single(explore.Bodies);
            Assert.Equal(3,fresh.Fields);
            Assert.Equal(milestone.To,fresh.SequenceAnchor());

            // Even a checksummed but wrong endpoint must fail before any live input.
            var bad=graph with {Edges=[milestone with {To=new string('A',64)}]};
            File.WriteAllBytes(path,bad.Encode(controls));
            using var guarded=new CopperScreenGameLongplay(GuestWithVisibleBoot(),"Finish",LongplayLimits.Default);
            guarded.UseKnowledge(folder.FullName,false);
            guarded.StartDirect();
            var start=guarded.SequenceAnchor();
            Assert.Null(guarded.FollowProgress(default));
            Assert.Equal(start,guarded.SequenceAnchor());
            Assert.Empty(guarded.Steps);
        }
        finally {folder.Delete(true);}
    }

    [Theory]
    [InlineData(10000,true)]
    [InlineData(9999,false)]
    [InlineData(null,false)]
    public async Task CompletionRequiresMatchingReadingsForConstrainedRecall(int? score,bool qualifies)
    {
        var folder=Directory.CreateTempSubdirectory("completion-route-");
        try
        {
            using var seed=new CopperScreenGameLongplay(GuestWithVisibleBoot(),"Finish",LongplayLimits.Default);
            seed.UseKnowledge(folder.FullName,false);
            using var handler=new ScriptedTrials(
                ()=>new {status="move",actions=new CopperPlay.InputSegment[]{new(["joystick/fire"],3,0,0)}},
                ()=>new {status="goal",current=new ProgressReport("Finished",10000,1,null),actions=Array.Empty<CopperPlay.InputSegment>()},
                ()=>new {verdict="complete",frames=new[]{1},evidence="Visible confirmation",current=new ProgressReport("",score,1,null)});
            using var http=new HttpClient(handler);
            var api=new CopperScreenAiStartup(http);
            await api.RunDirect("sk-test-longplay-only",seed,true,default);
            using var fresh=new CopperScreenGameLongplay(GuestWithVisibleBoot(),"Finish [route: fast score>=10000]",LongplayLimits.Default);
            fresh.UseKnowledge(folder.FullName,false);
            fresh.StartDirect();
            if(qualifies)
            {
                Assert.Equal("Replayed verified completion.",await api.RunDirect("sk-test-longplay-only",fresh,true,default));
                Assert.Equal(seed.SequenceAnchor(),fresh.SequenceAnchor());
            }
            else Assert.Null(fresh.FollowProgress(default));
            Assert.Equal(0,fresh.Budget.Requests);
            Assert.Equal(3,handler.Bodies.Count);
        }
        finally {folder.Delete(true);}
    }

#endif
#if COPPERPLAY_SEQUENCE_REVIEW
    [Fact]
#if COPPERPLAY_PROGRESS_GRAPH
    public void RecoverySelectsAnObservedPairOnlyInPractice()
    {
        var folder=Directory.CreateTempSubdirectory("pair-");
        try
        {
            foreach(bool practice in new[]{false,true})
            {
                using var game=new CopperScreenGameLongplay(GuestWithVisibleBoot(),"Explore",LongplayLimits.Default);
                game.UseKnowledge(folder.FullName,practice);
                game.StartDirect();
                for(int i=0;i<8;i++)
                {
                    game.QueueDirect([new([i%2==0?"joystick/left":"joystick/right"],2,0,0)]);
                    game.ExecuteDirect(default);
                }
                var anchor=game.SequenceAnchor();
                Assert.Equal(practice,game.TryRecoveryComparison());
                if(practice) Assert.Equal(2,game.Knowledge!.Pending!.Length);
                Assert.False(game.TryRecoveryComparison());
                Assert.Equal(anchor,game.SequenceAnchor());
                Assert.Equal(0,game.Budget.Requests);
            }
        }
        finally {folder.Delete(true);}
    }

    [Fact]
#endif
    public async Task DiscoveryVetoesIdenticalPicturesAndPreservesThePracticeAnchor()
    {
        var folder=Directory.CreateTempSubdirectory("sequence-review-");
        try
        {
            using var game=new CopperScreenGameLongplay(GuestWithVisibleBoot(),"Observe",LongplayLimits.Default);
            game.UseKnowledge(folder.FullName,true);
            game.StartDirect();
            game.QueueDirect([new(["joystick/left"],2,0,0),new(["joystick/right"],2,0,0)]);
            game.ExecuteDirect(default);
            var anchor=game.SequenceAnchor();
            var goal=new CopperPlay.SequenceGoal("Reach the next area","Avoid damage");
            Task<CopperPlay.SequenceVisualGrade[]> Never(CopperPlay.SequenceReviewRequest request,CancellationToken cancel)
                =>throw new InvalidOperationException("Identical pictures must not request review.");
            var tested=await game.DiscoverAndReviewAsync(goal,null,Never,default);
            Assert.NotNull(tested);
            Assert.False(tested.Value.Result.Conclusive);
            Assert.False(tested.Value.Result.Assessment!.Promoted);
            Assert.Null(await game.DiscoverAndReviewAsync(goal,null,Never,default));
            Assert.Equal(anchor,game.SequenceAnchor());
            Assert.Equal(4,game.Fields);
            Assert.Equal(2,game.Steps.Count);
            Assert.Equal(0,game.Budget.Requests);
        }
        finally {folder.Delete(true);}
    }

    [Fact]
    public async Task AnonymousSequenceAdapterAcceptsAbstentionsWithoutExposingControls()
    {
        using var transport=new ScriptedTrials(()=>new
        {
            grades=Enumerable.Range(0,3).Select(id=>new {id,progress=(int?)null,safety="unknown",evidence="Outcome unclear"})
        });
        using var http=new HttpClient(transport);
        using var game=new CopperScreenGameLongplay(GuestWithVisibleBoot(),"Observe",LongplayLimits.Default);
        var image=game.Preview();
        var views=Enumerable.Range(0,3).Select(i=>new CopperPlay.SequenceReviewView(i,image,image)).ToArray();
        var response=await new CopperScreenAiStartup(http).ReviewSequenceAsync("sk-test-longplay-only",game.Budget,
            new(new("Advance","Stay safe"),image,views),default);
        Assert.Equal(3,response.Length);
        Assert.All(response,grade=>Assert.Null(grade.Progress));
        string body=Assert.Single(transport.Bodies);
        Assert.DoesNotContain(game.MemoryScope,body);
        Assert.DoesNotContain("joystick/",body);
    }
#endif
    private sealed class InterruptedAdvice : IEpisodeAdvisor
    {
        public Task<EpisodeAnswer> Advise(string goal,byte[] picture,CopperPlay.Experiment<GameLongplayAction>[] options,
            object evidence,CancellationToken cancel) => throw new OperationCanceledException();

        public Task<EpisodeReview> Check(string goal,byte[][] images,CancellationToken cancel) =>
            throw new NotSupportedException();
    }

    [Fact]
    public async Task InterruptedAdviceReusesSurveyAndPreservesEarlierCharges()
    {
        using var game=new CopperScreenGameLongplay(GuestWithVisibleBoot(),"Observe",LongplayLimits.Default);
        var folder=Directory.CreateTempSubdirectory("episode-advice-");
        try
        {
            string path=Path.Combine(folder.FullName,"test.episode");
            var run=new CopperScreenGameLongplay.Episode(game,path,default);
            var limits=CopperScreenGameLongplay.Episode.DefaultLimits;
            // Older checkpoints charged a survey but did not retain the menu.
            run.Search.Positions[0].SurveyFields=192;
            run.Save();
            run=new CopperScreenGameLongplay.Episode(game,path,default);
            await Assert.ThrowsAsync<OperationCanceledException>(()=>run.Run(new InterruptedAdvice(),limits));
            int charged=run.Search.Fields;
            Assert.True(charged>=384);
            var resumed=new CopperScreenGameLongplay.Episode(game,path,default);
            var tight=limits with {Fields=charged+1};
            await Assert.ThrowsAsync<OperationCanceledException>(()=>resumed.Run(new InterruptedAdvice(),tight));
            Assert.Equal(charged,resumed.Search.Fields);
            Assert.Equal("simulation budget",await resumed.Run(null,tight));
            Assert.NotEmpty(resumed.Search.Positions[0].Choices!);
            Assert.Equal(charged,resumed.Search.Fields);
        }
        finally {folder.Delete(true);}
    }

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
            Assert.Equal(new LongplayAttempts(Rejected: 1, DiscardedFields: 3), saved.Journal.VideoAttempts);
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
        // Allow the payload-sized planning reservation. Only the request limit should block verification.
        using var game = new CopperScreenGameLongplay(seed.CreateStateCandidate(state), "Observe the game",
            new LongplayLimits(1, LongplayLimits.MaximumUsd));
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

    [Theory]
    [InlineData("complete",true)]
    [InlineData("incomplete",false)]
    [InlineData("uncertain",false)]
    public async Task WholeEpisodeChecksReplayWithoutPlannerContext(string verdict,bool success)
    {
        using var game=new CopperScreenGameLongplay(GuestWithVisibleBoot(),"Reach green",LongplayLimits.Default)
            { GuideStart=0,VideoStart=0 };
        var before=game.Preview();
        var folder=Directory.CreateTempSubdirectory("private-episode-");
        try
        {
            string path=Path.Combine(folder.FullName,"test.episode");
            var run=new CopperScreenGameLongplay.Episode(game,path,default);
            var limits=CopperScreenGameLongplay.Episode.DefaultLimits with { Nodes=2 };
            int index=run.Try(new(0,new("test","location","now",[new("wait","",4)]),"hidden planner claim"),limits);
            Assert.True(run.Search.Candidate(index));
            run.Save();
            using var transport=new ScriptedTrials(()=>new {verdict,frames=new[]{1,2},evidence="Visible green screen"});
            using var http=new HttpClient(transport);
            var advisor=new CopperScreenAiStartup(http).EpisodeAdvisor("sk-test-longplay-only",game.Budget);
            var resumed=new CopperScreenGameLongplay.Episode(game,path,default);
            Assert.Equal(2,resumed.Search.Positions.Count);
            var result=await resumed.Run(advisor,limits);
            Assert.Equal(success,result=="verified");
            Assert.DoesNotContain("hidden planner claim",Assert.Single(transport.Bodies));
            Assert.Equal(1,game.Budget.Requests);
            if(success)
            {
                Assert.Single(game.Steps);
                var files=game.Export(folder.FullName,default);
                Assert.Contains("Wait 4",File.ReadAllText(files.Guide!));
                Assert.True(File.Exists(files.Video));
                Assert.DoesNotContain("planner",File.ReadAllText(files.Replay));
            }
            else
            {
                Assert.Equal(before,game.Preview());
                Assert.Empty(game.Steps);
            }
            File.WriteAllText(path,"{");
            Assert.Throws<InvalidDataException>(()=>new CopperScreenGameLongplay.Episode(game,path,default));
        }
        finally {folder.Delete(true);}
    }

    [Fact]
    public async Task EpisodeCancellationAndReplayDivergenceDoNotAlterGuest()
    {
        using var game=new CopperScreenGameLongplay(GuestWithVisibleBoot(),"Observe",LongplayLimits.Default);
        using var token=new CancellationTokenSource();
        var run=new CopperScreenGameLongplay.Episode(game,null,token.Token);
        var before=game.Preview();
        var limits=CopperScreenGameLongplay.Episode.DefaultLimits;
        int index=run.Try(new(0,new("wait","location","now",[new("wait","",4)]),"observe"),limits);
        run.Search.Positions[index].Result.Pictures[0]="wrong";
        using var transport=new ScriptedTrials();
        using var http=new HttpClient(transport);
        var advisor=new CopperScreenAiStartup(http).EpisodeAdvisor("sk-test-longplay-only",game.Budget);
        await Assert.ThrowsAsync<InvalidDataException>(()=>run.Run(advisor,limits));
        token.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(()=>run.Run(advisor,limits));
        Assert.Empty(transport.Bodies);
        Assert.Empty(game.Steps);
        Assert.Equal(before,game.Preview());
    }

    [Fact]
    public void CoverageKeepsControlIdentityAcrossAimAndTimingChanges()
    {
        var button=new CopperPlay.Experiment<GameLongplayAction>("click:18,40","moving","early",[]);
        Assert.Equal("click:18,40",CopperScreenGameLongplay.Episode.ControlId(button));
        Assert.Equal(CopperScreenGameLongplay.Episode.ControlId(button),
            CopperScreenGameLongplay.Episode.ControlId(button with { Target="other", Timing="late" }));
        var pad=button with { Control="joystick", Target="fire" };
        Assert.NotEqual(CopperScreenGameLongplay.Episode.ControlId(pad),
            CopperScreenGameLongplay.Episode.ControlId(pad with { Target="right" }));
        Assert.Null(CopperScreenGameLongplay.Episode.ControlId(button with { RestoresControl=true }));
        Assert.Null(CopperScreenGameLongplay.Episode.ControlId(button with { Control="wait" }));
    }

    [Fact]
    public void EpisodeRemovesScrollingButKeepsMotionIndependentOfTheCamera()
    {
        const int w=CopperScreenGameLongplay.Width,h=CopperScreenGameLongplay.Height;
        var rng=new Random(13);
        var original=Enumerable.Range(0,w*h).Select(_=>rng.Next(0x101010,0x444444)).ToArray();
        int[] Scroll(int dx)
        {
            var image=new int[original.Length];
            for(int y=0;y<h;y++) Array.Copy(original,y*w,image,y*w+dx,w-dx);
            return image;
        }
        var mid=Scroll(9);
        var end=Scroll(18);
        int[][] controls=[original,original,original];
        Assert.Empty(CopperScreenGameLongplay.Episode.Measure(original,[original,mid,end],controls,[]));
        for(int y=40;y<48;y++)
        {
            Array.Fill(mid,0,y*w+100+9,10);
            Array.Fill(end,0,y*w+130+18,10);
        }
        Assert.Equal("motion",Assert.Single(CopperScreenGameLongplay.Episode.Measure(original,
            [original,mid,end],controls,[])));
    }

    [Fact]
    public void EpisodeSeparatesFadingSelectionFromDelayedMotionAndStructure()
    {
        const int width=CopperScreenGameLongplay.Width;
        int[] blank=new int[width*CopperScreenGameLongplay.Height];
        int[] Blob(int x)
        {
            var pixels=new int[blank.Length];
            for(int y=40;y<46;y++) Array.Fill(pixels,0x444444,y*width+x,12);
            return pixels;
        }
        var highlight=Blob(60);
        var middle=Blob(112);
        var later=Blob(145);
        int[][] baseline=[blank,blank,blank];
        var labels=new HashSet<string>();
        Assert.Empty(CopperScreenGameLongplay.Episode.Measure(blank,[highlight,blank,blank],baseline,labels));
        Assert.Contains("response",labels);
        Assert.Empty(CopperScreenGameLongplay.Episode.Measure(blank,[blank,blank,later],baseline,[]));
        Assert.Empty(CopperScreenGameLongplay.Episode.Measure(blank,[highlight,middle,later],
            [blank,middle,later],[]));
        Assert.Equal("motion",Assert.Single(CopperScreenGameLongplay.Episode.Measure(blank,
            [highlight,middle,later],baseline,[])));
        Assert.Equal("structure",Assert.Single(CopperScreenGameLongplay.Episode.Measure(blank,
            [highlight,later,later],baseline,[])));
    }

    [Fact]
    public async Task EpisodeAdvisorBindsOnlyToAvailableChoicesAndReservesReview()
    {
        using var transport=new ScriptedTrials(()=>new
        {
            possible_finish=false,
            predictions=new[] {
                new {option=0,effect="motion",reason="change course",objective="approach landmark"},
                new {option=7,effect="scene",reason="unavailable",objective="unobserved"}
            }
        });
        using var http=new HttpClient(transport);
        var budget=new LongplayBudget(new LongplayLimits(2,1));
        var adviser=new CopperScreenAiStartup(http).EpisodeAdvisor("sk-test-longplay-only",budget);
        CopperPlay.Experiment<GameLongplayAction>[] options=[new("button","t","delay",[new("wait","",4)])];
        var answer=await adviser.Advise("Reach landmark",[1],options,new {},default);
        var prediction=Assert.Single(answer.Predictions);
        Assert.Equal("t",prediction.Target);
        Assert.Equal("delay",prediction.Timing);
        Assert.Empty((await adviser.Advise("Reach landmark",[1],options,new {},default)).Predictions);
        Assert.Single(transport.Bodies);
        Assert.Equal(1,budget.Requests);
    }

    private static Func<object> Plan(int fields) => () => new
    {
        status = "probe", expected_change = "Backdrop becomes green",
        actions = new[] { new { kind = "wait", control = "", frames = fields, x = 0, y = 0 } }
    };

    private static Func<object> Judge(string verdict, string evidence) => () => new { verdict, evidence, additional_fields = 0 };

#if COPPERPLAY_PROGRESS_GRAPH
    internal static LightweightA500Machine GuestWithVisibleBoot()
#else
    private static LightweightA500Machine GuestWithVisibleBoot()
#endif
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

    [Fact]
    public async Task NavigationPausesAfterReplyAndConsumesItExactlyOnceAfterExplicitRenewal()
    {
        var folder=Directory.CreateTempSubdirectory("navigation-pause-");
        try
        {
            string path=Path.Combine(folder.FullName,"pause.game-longplay");
            using var transport=new ScriptedTrials(()=>new {aim="Explore",prediction="Change",
                reconsider="No change",example=-1,finish=false});
            using var http=new HttpClient(transport);
            var api=new CopperScreenAiStartup(http);
            using(var game=new CopperScreenGameLongplay(GuestWithVisibleBoot(),"",new LongplayLimits(2,1m)))
            {
                var run=new CopperScreenGameLongplay.LearningRun(game,path,true);
                var coach=api.Coach("sk-test-longplay-only",game.Budget);
                Assert.Equal("budget paused",await run.Run(coach,2,default));
                Assert.Equal("budget paused",await run.Run(coach,2,default));
                Assert.Empty(game.Steps);
                Assert.Equal(0,run.State.Agent.Memory.Updates);
                Assert.Equal(0,run.State.SimulationFields);
                Assert.Null(run.State.Agent.Aim);
                Assert.NotNull(game.Budget.State!.Pending);
            }
            var saved=GameLongplayCheckpoint.Read(path);
            using var seed=GuestWithVisibleBoot();
            using var stream=new MemoryStream(saved.Origin);
            using var restored=CopperScreenGameLongplay.Resume(seed.CreateStateCandidate(stream),saved);
            var continued=new CopperScreenGameLongplay.LearningRun(restored,path,true);
            Assert.True(restored.Budget.Paused);
            restored.Budget.Authorize(LongplayLimits.Default);
            Assert.Equal("step limit",await continued.Run(api.Coach("sk-test-longplay-only",restored.Budget),1,default));
            Assert.Single(restored.Steps);
            Assert.True(continued.State.SimulationFields>0);
            Assert.Single(transport.Bodies);
            Assert.Equal(1,restored.Budget.State!.PreviousRequests);
            Assert.Null(restored.Budget.State.Outstanding);
            File.WriteAllText(path+"."+restored.Learning+".skill","bad");
            Assert.Throws<InvalidDataException>(()=>new CopperScreenGameLongplay.LearningRun(restored,path,true));
        }
        finally {folder.Delete(true);}
    }

    [Fact]
    public void MissingUsageAndInterruptedDispatchCannotBeRetried()
    {
        var budget=new LongplayBudget {State=new()};
        budget.Begin("decision");
        Assert.True(budget.Paused);
        Assert.Throws<InvalidOperationException>(()=>budget.Begin("decision"));
        budget.Complete(JsonSerializer.SerializeToElement(new {id="r1"}),"{}");
        Assert.True(budget.Paused);
        Assert.Equal(.2m,budget.EstimatedUsd);
        Assert.Throws<InvalidOperationException>(()=>budget.Authorize(LongplayLimits.Default));
        Assert.Equal("r1",budget.State!.ResponseId);
    }

    [Fact]
    public void CopiedReasoningGrantCannotDispatchTwiceAndWriteFailureFreezes()
    {
        var folder=Directory.CreateTempSubdirectory("ledger-");
        try
        {
            var first=new LongplayBudget();
            first.AttachLedger(folder.FullName);
            var duplicate=new LongplayBudget {State=first.State};
            duplicate.AttachLedger(folder.FullName);
            first.Begin("first");
            Assert.Equal(2.248m,first.EstimatedUsd);
            Assert.Throws<InvalidDataException>(()=>duplicate.Begin("second"));
            Assert.True(duplicate.Paused);
            var failed=new LongplayBudget { State=new(),Changed=()=>throw new IOException("full") };
            Assert.Throws<IOException>(()=>failed.Begin("x"));
            Assert.True(failed.Paused);
            Assert.Throws<InvalidOperationException>(()=>failed.Authorize(LongplayLimits.Default));
        }
        finally {folder.Delete(true);}
    }

#if COPPERPLAY_SCOPED_MEMORY
    [Fact]
    public void FloppyScopeSeparatesConfigurationAndPreservesTitleIdentity()
    {
        var same=LongplayMemoryIdentity.ForFloppy("PAL A500","game A"u8);
        Assert.Equal(same,LongplayMemoryIdentity.ForFloppy("PAL A500","game A"u8));
        var anotherProfile=LongplayMemoryIdentity.ForFloppy("NTSC A500","game A"u8);
        Assert.NotEqual(same.SkillScope,anotherProfile.SkillScope);
        Assert.Equal(same.ProcedureScope,anotherProfile.ProcedureScope);
        var anotherGame=LongplayMemoryIdentity.ForFloppy("PAL A500","game B"u8);
        Assert.NotEqual(same.SkillScope,anotherGame.SkillScope);
        Assert.NotEqual(same.ProcedureScope,anotherGame.ProcedureScope);
    }

    [Fact]
    public void GameStoresSeparateMechanicsAndIgnoreLegacySharedMemory()
    {
        var folder=Directory.CreateTempSubdirectory("scoped-skill-");
        try
        {
            string root=Path.Combine(folder.FullName,"CopperPlay.skills");
            string a=CopperPlay.GameMemoryScope.Fingerprint("test","game A"u8),
                b=CopperPlay.GameMemoryScope.Fingerprint("test","game B"u8);
            var sample=new CopperPlay.Experience("source",[0],[0],new("button",4),[1]);
            var checks=Enumerable.Range(1,8).Select(i=>sample with {Source=i.ToString()}).ToArray();
            var candidate=new CopperPlay.SkillMemory();
            candidate.Learn(sample);
            Assert.True(new LongplaySkillStore(root).Consider(candidate,checks));
            Assert.True(LongplaySkillStore.ForGame(root,a).Consider(candidate,checks));
            Assert.Equal(0,LongplaySkillStore.ForGame(root,b).Load().Updates);
            var method=new LongplayProcedureStore(root);
            string evidence=CopperPlay.GameMemoryScope.Fingerprint("test","verified"u8);
            Assert.True(method.Record(new(a,evidence,CopperPlay.LearningProcedure.DiscoverControl,true)));
            Assert.False(method.Record(new(a,evidence,CopperPlay.LearningProcedure.VaryDuration,false)));
            using var gameA=new CopperScreenGameLongplay(GuestWithVisibleBoot(),"Observe",LongplayLimits.Default,a);
            using var gameB=new CopperScreenGameLongplay(GuestWithVisibleBoot(),"Observe",LongplayLimits.Default,b);
            var loadedA=new CopperScreenGameLongplay.LearningRun(gameA,Path.Combine(folder.FullName,"a.game-longplay"),false);
            var loadedB=new CopperScreenGameLongplay.LearningRun(gameB,Path.Combine(folder.FullName,"b.game-longplay"),false);
            Assert.Equal(1,loadedA.State.Agent.Memory.Updates);
            Assert.Equal(0,loadedB.State.Agent.Memory.Updates);
            Assert.Single(loadedB.State.Agent.GeneralMemory.Observations);
            Assert.Empty(loadedA.State.Agent.LocalMemory.Recent);
            Assert.Equal(a,loadedA.State.Agent.GameScope);
            Assert.Equal(b,loadedB.State.Agent.GameScope);
            Assert.Throws<InvalidDataException>(()=>new CopperScreenGameLongplay.LearningRun(gameB,
                Path.Combine(folder.FullName,"other.game-longplay"),false,new CopperPlay.GameSkillMemory(a,candidate)));
            loadedA.Save();
            var checkpoint=GameLongplayCheckpoint.Read(Path.Combine(folder.FullName,"a.game-longplay"));
            Assert.Equal(a,checkpoint.Journal.MemoryScope);
        }
        finally {folder.Delete(true);}
    }

    [Fact]
    public void CopiedGameMemoryEnvelopeCannotOpenInAnotherScope()
    {
        var folder=Directory.CreateTempSubdirectory("scoped-envelope-");
        try
        {
            string a=CopperPlay.GameMemoryScope.Fingerprint("test","A"u8),
                b=CopperPlay.GameMemoryScope.Fingerprint("test","B"u8);
            var sample=new CopperPlay.Experience("source",[0],[0],new("button",4),[1]);
            var checks=Enumerable.Range(1,8).Select(i=>sample with {Source=i.ToString()}).ToArray();
            var candidate=new CopperPlay.SkillMemory();
            candidate.Learn(sample);
            Assert.True(LongplaySkillStore.ForGame(folder.FullName,a).Consider(candidate,checks));
            string source=Path.Combine(folder.FullName,"games",a), target=Path.Combine(folder.FullName,"games",b);
            Directory.CreateDirectory(target);
            foreach(string file in Directory.GetFiles(source)) File.Copy(file,Path.Combine(target,Path.GetFileName(file)));
            Assert.Throws<InvalidDataException>(()=>LongplaySkillStore.ForGame(folder.FullName,b).Load());
        }
        finally {folder.Delete(true);}
    }

#endif
    [Fact]
    public void SkillTransferRequiresIndependentImprovementAndKeepsPriorVersion()
    {
        var folder=Directory.CreateTempSubdirectory("skill-");
        try
        {
            var store=new LongplaySkillStore(folder.FullName);
            var sample=new CopperPlay.Experience("source",[0],[0],new("button",4),[1]);
            var checks=Enumerable.Range(1,8).Select(i=>sample with {Source=i.ToString()}).ToArray();
            var candidate=new CopperPlay.SkillMemory();
            candidate.Learn(sample);
            Assert.False(store.Consider(candidate,[..checks,sample]));
            Assert.True(store.Consider(candidate,checks));
            var restored=store.Load();
            Assert.Equal(1,restored.Updates);
            Assert.False(store.Consider(new(),checks));
            Assert.Equal(1,store.Load().Updates);
        }
        finally {folder.Delete(true);}
    }

    [Fact]
    public async Task PausedReviewCannotAcceptOrAdvanceUntilRenewal()
    {
        var folder=Directory.CreateTempSubdirectory("review-budget-");
        try
        {
            using var game=new CopperScreenGameLongplay(GuestWithVisibleBoot(),"",new LongplayLimits(2,3));
            string path=Path.Combine(folder.FullName,"review.game-longplay");
            var run=new CopperScreenGameLongplay.LearningRun(game,path,false);
            var view=new CopperScreenGameLongplay.Forward(game).Current();
            run.State.Pictures.Add(view);
            game.Apply(new("wait","",4));
            run.State.AwaitingReview=true;
            using var transport=new ScriptedTrials(()=>new {verdict="complete",frames=new[]{1},evidence="Visible result"});
            using var http=new HttpClient(transport);
            var coach=new CopperScreenAiStartup(http).Coach("sk-test-longplay-only",game.Budget);
            Assert.Equal("review pending",await run.Run(coach,1,default));
            Assert.True(run.State.AwaitingReview);
            Assert.Null(run.State.Verdict);
            Assert.True(GameLongplayCheckpoint.Read(path).Journal.Reasoning!.Pending!=null);
            Assert.Equal("budget paused",await run.Run(coach,1,default));
            game.Budget.Authorize(LongplayLimits.Default);
            Assert.Equal("performance ended: Complete",await run.Run(coach,1,default));
            Assert.Single(transport.Bodies);
            Assert.Equal(5,game.Fields);
            Assert.Equal(0,run.State.Agent.Memory.Updates);
        }
        finally {folder.Delete(true);}
    }

    [Fact]
    public void PayloadReservationResumesExistingGrantAndReconcilesExactly()
    {
        var b=new LongplayBudget(LongplayLimits.Default,16,.554984m)
            { State=new(Experiment:Guid.NewGuid()) };
        Assert.False(b.Paused);
        b.Begin("next",140000);
        Assert.Equal(.554984m+142048*.000008m+1800*.00004m,b.EstimatedUsd);
        b.Complete(JsonSerializer.SerializeToElement(new {usage=new {input_tokens=4000,output_tokens=300}}),"{}");
        Assert.Equal(.598984m,b.EstimatedUsd);
        Assert.Equal(17,b.Requests);
        Assert.Equal(2.248m,LongplayBudget.Estimate(int.MaxValue));
        Assert.Equal(2.248m,LongplayBudget.Estimate(0));
    }

    [Fact]
    public void LargePayloadPausesBeforeDispatchAndPreservesReviewReserve()
    {
        var b=new LongplayBudget(LongplayLimits.Default,20,.8m)
            { State=new(Experiment:Guid.NewGuid()) };
        Assert.Throws<CopperScreenAiException>(()=>b.Begin("too-large",300000));
        Assert.True(b.Paused);
        Assert.Null(b.State!.Outstanding);
        Assert.Equal(20,b.Requests);
        Assert.Equal(.8m,b.EstimatedUsd);
        Assert.True(new LongplayBudget(b.Limits,b.Requests,b.EstimatedUsd){State=b.State}.Paused);
        b.Authorize(LongplayLimits.Default);
        Assert.False(b.Paused);
    }

    [Fact]
    public void NavigationSpendingSurvivesRestartBeyondLegacyCallCount()
    {
        var dir=Directory.CreateTempSubdirectory("navigation-money-");
        try
        {
            var budget=new LongplayBudget(LongplayLimits.Default,27,.941392m)
                {State=new(Outstanding:"pending",Pending:"{}")};
            budget.AttachLedger(dir.FullName);
            Assert.True(budget.Paused);
            budget.Authorize(LongplayLimits.Default,12.61m);
            Assert.Equal(.941392m,budget.State!.PreviousUsd);
            Assert.Equal("{}",budget.State.Pending);
            budget.AcceptResponse();
            for(int i=0;i<32;i++)
            {
                budget.Begin("test",10000);
                budget.Complete(JsonSerializer.SerializeToElement(new {usage=new {input_tokens=1000,output_tokens=50}}),"{}");
                budget.AcceptResponse();
            }
            var restored=new LongplayBudget(budget.Limits,budget.Requests,budget.EstimatedUsd){State=budget.State};
            restored.AttachLedger(dir.FullName);
            Assert.True(restored.CanRequest);
            Assert.Equal(.32m,restored.EstimatedUsd);
            Assert.Equal(12.61m,restored.Ceiling);
            restored.State=restored.State! with {SpendingUsd=15};
            Assert.Throws<InvalidDataException>(()=>restored.AttachLedger(dir.FullName));
        }
        finally {dir.Delete(true);}
    }

    [Fact]
    public void NavigationStillStopsForMoneyBeforeDispatch()
    {
        var budget=new LongplayBudget(LongplayLimits.Default,40,.75m){State=new(SpendingUsd:1m)};
        Assert.True(budget.Paused);
        Assert.Throws<InvalidOperationException>(()=>budget.Begin("blocked"));
        Assert.Equal(40,budget.Requests);
    }

    [Fact]
    public void InitialNavigationAllowanceCannotReplaceAnExistingGrant()
    {
        var budget=new LongplayBudget {State=new()};
        Assert.Throws<InvalidOperationException>(()=>budget.StartNavigationBudget(.399m));
        budget.StartNavigationBudget(5.25m);
        Assert.Equal(5.25m,budget.Ceiling);
        Assert.Throws<InvalidOperationException>(()=>budget.StartNavigationBudget(8m));
        budget.StartNavigationBudget();
        Assert.Equal(5.25m,budget.Ceiling);
    }

    [Fact]
    public void IncompleteStrategyCanOnlyBeAcknowledgedOnceAfterUsageIsSettled()
    {
        var folder=Directory.CreateTempSubdirectory("settled-");
        try
        {
            using var game=new CopperScreenGameLongplay(GuestWithVisibleBoot(),"",LongplayLimits.Default);
            var run=new CopperScreenGameLongplay.LearningRun(game,Path.Combine(folder.FullName,"test.game-longplay"),false);
            var b=game.Budget;
            b.StartNavigationBudget(5);
            run.State.Agent.Propose(new("Explore","change","stalled",null),"previous");
            b.Begin("request");
            Assert.Throws<InvalidOperationException>(()=>run.AcknowledgeIncomplete("reply"));
            b.Complete(JsonSerializer.SerializeToElement(new {id="reply",usage=new {input_tokens=100,output_tokens=1800}}));
            Assert.Throws<InvalidOperationException>(()=>run.AcknowledgeIncomplete("wrong"));
            run.AcknowledgeIncomplete("reply");
            Assert.False(b.Paused);
            Assert.Null(run.State.Agent.Consultation(new CopperScreenGameLongplay.Forward(game).Current().Digest));
            Assert.Equal(.0728m,b.EstimatedUsd);
            Assert.Equal(1,b.Requests);
            Assert.Empty(game.Steps);
            Assert.Throws<InvalidOperationException>(()=>run.AcknowledgeIncomplete("reply"));
        }
        finally {folder.Delete(true);}
    }

    [Fact]
    public void DeviceFiltersNewActionsButPreservesRecordedInputs()
    {
        using var game=new CopperScreenGameLongplay(GuestWithVisibleBoot(),"",LongplayLimits.Default);
        foreach(string name in new[]{"green","yellow","play","reverse","forward"})
        {
            var action=new GameLongplayAction("joystick",name,4);
            Assert.True(action.Supported(true));
            Assert.False(action.Supported(false));
            Assert.Throws<InvalidDataException>(()=>game.Apply(action));
            Assert.DoesNotContain(CopperScreenGameLongplay.LearningRun.ControlsFor(false),x=>x.Input=="joystick/"+name);
            Assert.Contains(CopperScreenGameLongplay.LearningRun.ControlsFor(true),x=>x.Input=="joystick/"+name);
        }
        game.Apply(new("wait","",4));
        using var replay=new CopperScreenGameLongplay(GuestWithVisibleBoot(),"",LongplayLimits.Default);
        replay.RestoreJournal([game.Steps[0] with {Action=new("joystick","reverse",4)}],default);
        Assert.Equal(game.Preview(),replay.Preview());
    }

    [Fact]
    public void PromotionPreservesOtherControlsAndRollback()
    {
        var folder=Directory.CreateTempSubdirectory("control-");
        try
        {
            var store=new LongplaySkillStore(folder.FullName);
            var active=new CopperPlay.ControlKnowledge();
            foreach(string name in new[]{"a","b"})
            {
                var samples=Enumerable.Range(1,5).Select(i=>new CopperPlay.ResponseProbe(name+i,new(name,5),1)).ToArray();
                Assert.True(store.ConsiderControl(samples,active).Accepted);
                Assert.False(store.ConsiderControl(samples,active).Accepted);
            }
            Assert.Equal(2,store.Load().Controls.Validated.Count);
            Assert.Equal("a",Assert.Single(store.Load(true).Controls.Validated).Motor.Input);
        }
        finally {folder.Delete(true);}
    }

    [Fact]
    public async Task DirectBudgetPauseRetainsResponseBeforeAnyInput()
    {
        using var game=new CopperScreenGameLongplay(GuestWithVisibleBoot(),"",new LongplayLimits(2,.80m));
        using var handler=new RawTrialResponses(()=>CompleteMove("pending",10_000));
        using var client=new HttpClient(handler);
        var api=new CopperScreenAiStartup(client);
        await api.RunDirect("sk-test-longplay-only",game,false,default);
        Assert.True(game.Budget.Paused);
        Assert.NotNull(game.Budget.State?.Pending);
        Assert.Empty(game.Steps);
        game.Budget.Authorize(LongplayLimits.Default);
        await api.RunDirect("sk-test-longplay-only",game,false,default);
        Assert.Single(handler.Bodies);
        Assert.Equal(3,game.Fields);
        Assert.Null(game.Budget.State?.Pending);
    }

#if COPPERPLAY_ADAPTIVE
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SplitRecoveryResumesItsTailEvenPastTheRouteLength(bool verticalGauge)
    {
        var folder=Directory.CreateTempSubdirectory("split-recovery-");
        try
        {
            using var seed=GuestWithVisibleBoot();
            using var state=new MemoryStream();
            seed.SaveState(state);
            state.Position=0;
            using var game=new CopperScreenGameLongplay(seed.CreateStateCandidate(state),"test",LongplayLimits.Default);
            game.UseKnowledge(folder.FullName,false);
            game.StartDirect();
            game.QueueDirect([new([],2,0,0),new(["joystick/fire"],4,0,0)]);
            game.ExecuteDirect(default);
            Assert.True(game.RememberPerformance("fixture"));
            string file=Directory.GetFiles(Path.Combine(folder.FullName,"CopperPlay.skills"),"*.performance.json").Single();
            var route=JsonSerializer.Deserialize<CopperPlay.PerformanceMemory>(File.ReadAllBytes(file))!;
            string key=Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(route.Steps)));
            var policy=new CopperPlay.DemonstrationPolicy(key,0,[game.CurrentTeacherView(),game.CurrentTeacherView()],[],
                Pace:verticalGauge ? new CopperPlay.PaceTrace(new("vertical",0,0,4,32,20),[16,20]) : null);
            File.WriteAllBytes(file+"."+key+".policy",JsonSerializer.SerializeToUtf8Bytes(policy));

            // Three completed segments and one queued tail represent two route inputs.
            string path=Path.Combine(folder.FullName,"resume.game-longplay");
            game.QueueDirect([new(["joystick/left"],2,0,0),new([],3,0,0)]);
            game.Budget.Changed=()=>{ if(game.Direct?.Length==1) game.Save(path,false); };
            game.ExecuteDirect(default);
            var partial=GameLongplayCheckpoint.Read(path);
            var cursor=new TeacherResume(key,TeacherResume.Fingerprint(policy),2,4,1,true,game.CurrentTeacherView(),0,
                new CopperPlay.RouteAlignment().Capture(),new CopperPlay.RecoveryPace().Capture(),null);
            void Write(TeacherResume recovery)=>GameLongplayCheckpoint.Write(path,partial.Origin,
                partial.Journal with {Knowledge=partial.Journal.Knowledge! with {Recovery=recovery}},partial.Swaps,true);
            Write(cursor with {JournalEnd=3});
            Assert.Throws<InvalidDataException>(()=>GameLongplayCheckpoint.Read(path));
            Write(cursor with {Policy=new string('0',64)});
            var wrong=GameLongplayCheckpoint.Read(path);
            using(var rejected=CopperScreenGameLongplay.Resume(seed.CreateStateCandidate(new MemoryStream(wrong.Origin)),wrong))
            {
                rejected.RestoreJournal(wrong.Journal.Steps,default);
                rejected.UseKnowledge(folder.FullName,false);
                Assert.Throws<InvalidDataException>(()=>rejected.FollowTeacher(default));
                Assert.Equal(3,rejected.Steps.Count);
                Assert.Single(rejected.Direct!);
            }
            Write(cursor);
            var saved=GameLongplayCheckpoint.Read(path);
            using var resumed=CopperScreenGameLongplay.Resume(seed.CreateStateCandidate(new MemoryStream(saved.Origin)),saved);
            resumed.RestoreJournal(saved.Journal.Steps,default);
            resumed.UseKnowledge(folder.FullName,false);
            Assert.True(resumed.FollowTeacher(default));
            Assert.Equal(game.Steps.ToArray(),resumed.Steps.ToArray());
            Assert.Equal(game.Fields,resumed.Fields);
            Assert.Equal(1,resumed.AppliedCorrections);
            Assert.Empty(resumed.Direct!);
            Assert.True(resumed.Knowledge!.Reviewing);
            Assert.Null(resumed.Knowledge.Recovery);
        }
        finally { folder.Delete(true); }
    }
#endif

    [Fact]
    public void DirectJournalUsesDurationAndPreservesPendingMacro()
    {
        var folder=Directory.CreateTempSubdirectory("direct-duration-");
        try
        {
            using var game=new CopperScreenGameLongplay(GuestWithVisibleBoot(),"test",LongplayLimits.Default);
            game.StartDirect();
            string path=Path.Combine(folder.FullName,"journal.game-longplay");
            game.Save(path,false);
            var seed=GameLongplayCheckpoint.Read(path);
            var input=new GameLongplayAction("hold","joystick/fire",1);
            var step=new GameLongplayStep(input,seed.Journal.OriginPicture);
            var steps=Enumerable.Repeat(step,CopperScreenGameLongplay.MaxFields-1).ToArray();
            void Write(GameLongplayAction[]? queue)=>GameLongplayCheckpoint.Write(path,seed.Origin,
                seed.Journal with {Steps=steps,Direct=queue},seed.Swaps,true);
            Write([input]);
            var saved=GameLongplayCheckpoint.Read(path);
            Assert.Equal(steps.Length,saved.Journal.Steps.Length);
            Assert.Equal(input,Assert.Single(saved.Journal.Direct!));
            Write([input,input]);
            Assert.Throws<InvalidDataException>(()=>GameLongplayCheckpoint.Read(path));
            Write([input with {Frames=0}]);
            Assert.Throws<InvalidDataException>(()=>GameLongplayCheckpoint.Read(path));
            Assert.Throws<InvalidDataException>(()=>Write(null));
        }
        finally { folder.Delete(true); }
    }

    [Fact]
    public void DirectRejectsEntireInvalidMacroAndCanCancelBeforeLatch()
    {
        using var game=new CopperScreenGameLongplay(GuestWithVisibleBoot(),"",LongplayLimits.Default);
        game.StartDirect();
        CopperPlay.InputSegment first=new(["joystick/fire"],5,0,0);
        foreach(var invalid in new CopperPlay.InputSegment[]{new(["joystick/reverse"],2,0,0),
            new(["joystick/left","joystick/right"],2,0,0),new([],121,0,0),new([],1,101,0)})
            Assert.Throws<InvalidDataException>(()=>game.QueueDirect([first,invalid]));
        Assert.Empty(game.Direct!);
        game.QueueDirect([first]);
        Assert.Throws<OperationCanceledException>(()=>game.ExecuteDirect(new CancellationToken(true)));
        Assert.Empty(game.Direct!);
        Assert.Equal(0,game.Fields);
    }

    [Theory]
    [InlineData("complete",1,true)]
    [InlineData("incomplete",1,false)]
    [InlineData("complete",0,false)]
    public async Task VerifiedPerformanceRequiresIndependentFinalEvidence(string verdict,int reference,bool expected)
    {
        var folder=Directory.CreateTempSubdirectory("performance-");
        try
        {
            using var game=new CopperScreenGameLongplay(GuestWithVisibleBoot(),"objective",LongplayLimits.Default);
            game.UseKnowledge(folder.FullName,false);
            using var handler=new ScriptedTrials(
                ()=>new {status="move",actions=new CopperPlay.InputSegment[]{new(["joystick/fire"],3,0,0)}},
                ()=>new {status="goal",actions=Array.Empty<CopperPlay.InputSegment>()},
                ()=>new {verdict,frames=new[]{reference},evidence="Visible confirmation"});
            using var http=new HttpClient(handler);
            var api=new CopperScreenAiStartup(http);
            await api.RunDirect("sk-test-longplay-only",game,true,default);
            Assert.Equal(3,handler.Bodies.Count);
            using var fresh=new CopperScreenGameLongplay(GuestWithVisibleBoot(),"objective",LongplayLimits.Default);
            fresh.UseKnowledge(folder.FullName,false);
            fresh.StartDirect();
            Assert.Equal(expected,fresh.FollowPerformance(true,default)!=null);
            Assert.Equal(expected?3:0,fresh.Fields);
            Assert.Equal(0,fresh.Budget.Requests);
        }
        finally {folder.Delete(true);}
    }

    [Theory]
    [InlineData(1,false)]
    [InlineData(2,true)]
    public async Task IncrementalPracticeRetainsBudgetAndRequiresNewFinalEvidence(int frame,bool accepted)
    {
        var folder=Directory.CreateTempSubdirectory("incremental-");
        try
        {
            using var seed=new CopperScreenGameLongplay(GuestWithVisibleBoot(),"first",LongplayLimits.Default);
            seed.UseKnowledge(folder.FullName,false);
            seed.StartDirect();
            seed.QueueDirect([new(["joystick/fire"],3,0,0)]);
            seed.ExecuteDirect(default);
            seed.RememberPerformance("verified first");
            using var practice=new CopperScreenGameLongplay(GuestWithVisibleBoot(),"next",LongplayLimits.Default);
            practice.UseKnowledge(folder.FullName,true);
            practice.StartSection("next",default,"first");
            using var handler=new ScriptedTrials(
                ()=>new {status="move",actions=new CopperPlay.InputSegment[]{new([],4,0,0)}},
                ()=>new {status="retry",actions=Array.Empty<CopperPlay.InputSegment>()},
                ()=>new {status="move",actions=new CopperPlay.InputSegment[]{new([],6,0,0)}},
                ()=>new {status="goal",actions=Array.Empty<CopperPlay.InputSegment>()},
                ()=>new {verdict="complete",frames=new[]{frame},evidence="Visible confirmation"});
            using var http=new HttpClient(handler);
            await new CopperScreenAiStartup(http).RunDirect("sk-test-longplay-only",practice,true,default);
            Assert.Equal(5,practice.Budget.Requests);
            Assert.Equal(9,practice.Fields);
            Assert.Single(practice.Knowledge!.Section!.Attempts);
            using var fresh=new CopperScreenGameLongplay(GuestWithVisibleBoot(),"next",LongplayLimits.Default);
            fresh.UseKnowledge(folder.FullName,false);
            fresh.StartDirect();
            Assert.Equal(accepted,fresh.FollowPerformance(true,default)!=null);
            Assert.Equal(accepted?9:0,fresh.Fields);
            Assert.Throws<InvalidOperationException>(()=>fresh.RetrySection());
        }
        finally {folder.Delete(true);}
    }

    [Theory]
    [InlineData(0,false)]
    [InlineData(1,false)]
    [InlineData(2,true)]
    public async Task IncrementalPracticeForwardReviewRequiresNewEvidence(int reference,bool accepted)
    {
        var folder=Directory.CreateTempSubdirectory("forward-chain-");
        try
        {
            using var seed=new CopperScreenGameLongplay(GuestWithVisibleBoot(),"first",LongplayLimits.Default);
            seed.UseKnowledge(folder.FullName,false);
            seed.StartDirect();
            seed.QueueDirect([new(["joystick/fire"],3,0,0)]);
            seed.ExecuteDirect(default);
            seed.RememberPerformance("verified first");
            using var forward=new CopperScreenGameLongplay(GuestWithVisibleBoot(),"second",LongplayLimits.Default);
            forward.UseKnowledge(folder.FullName,false);
            forward.StartSection("second",default,"first");
            Assert.Equal(seed.Preview(),forward.BoundaryImage);
            string path=Path.Combine(folder.FullName,"forward.game-longplay");
            forward.Save(path,false);
            var saved=GameLongplayCheckpoint.Read(path);
            using var machine=GuestWithVisibleBoot();
            using var stream=new MemoryStream(saved.Origin);
            using var resumed=CopperScreenGameLongplay.Resume(machine.CreateStateCandidate(stream),saved);
            resumed.RestoreJournal(saved.Journal.Steps,default);
            resumed.UseKnowledge(folder.FullName,false);
            Assert.Equal(seed.Preview(),resumed.BoundaryImage);
            Assert.False(resumed.CanRetry);
            Assert.False(forward.CanRetry);
            using var handler=new ScriptedTrials(
                ()=>new {status="goal",actions=Array.Empty<CopperPlay.InputSegment>()},
                ()=>new {status="move",actions=new CopperPlay.InputSegment[]{new([],6,0,0)}},
                ()=>new {status="goal",actions=Array.Empty<CopperPlay.InputSegment>()},
                ()=>new {verdict="complete",frames=new[]{reference},evidence="Visible confirmation"});
            using var http=new HttpClient(handler);
            var api=new CopperScreenAiStartup(http);
            Assert.Contains("unverified",await api.RunDirect("sk-test-longplay-only",resumed,true,default));
            Assert.Equal(1,resumed.Budget.Requests);
            await api.RunDirect("sk-test-longplay-only",resumed,true,default);
            Assert.Equal(4,resumed.Budget.Requests);
            Assert.False(forward.CanRetry);
            using var fresh=new CopperScreenGameLongplay(GuestWithVisibleBoot(),"second",LongplayLimits.Default);
            fresh.UseKnowledge(folder.FullName,false);
            fresh.StartDirect();
            Assert.Equal(accepted,fresh.FollowPerformance(true,default)!=null);
            Assert.Equal(accepted?9:0,fresh.Fields);
        }
        finally {folder.Delete(true);}
    }

    [Fact]
    public void IncrementalPracticeRestoresConnectedPlanWithoutPromotingIt()
    {
        var folder=Directory.CreateTempSubdirectory("connected-");
        try
        {
            CopperScreenGameLongplay Open(bool practice)
            {
                var game=new CopperScreenGameLongplay(GuestWithVisibleBoot(),"goal",LongplayLimits.Default);
                game.UseKnowledge(folder.FullName,practice);
                game.StartDirect();
                return game;
            }
            using var seed=Open(false);
            for(int i=0;i<10;i++)
            {
                seed.QueueDirect([new(i%2==0?["joystick/fire"]:[],8,0,0)]);
                seed.ExecuteDirect(default);
            }
            seed.RememberPerformance("original");
            using var trial=Open(true);
            using var stop=new CancellationTokenSource();
            trial.Budget.Changed=()=>{if(trial.Steps.Count==5) stop.Cancel();};
            Assert.Throws<OperationCanceledException>(()=>trial.RefineVerified(stop.Token));
            Assert.Equal(8,trial.Knowledge!.Refinement!.Donors!.Length);
            var path=Path.Combine(folder.FullName,"edit.game-longplay");
            trial.Save(path,false);
            var saved=GameLongplayCheckpoint.Read(path);
            using var machine=GuestWithVisibleBoot();
            using var stream=new MemoryStream(saved.Origin);
            using var resumed=CopperScreenGameLongplay.Resume(machine.CreateStateCandidate(stream),saved);
            resumed.RestoreJournal(saved.Journal.Steps,default);
            resumed.UseKnowledge(folder.FullName,true);
            Assert.NotNull(resumed.RefineVerified(default));
            Assert.True(resumed.Knowledge!.Reviewing);
            Assert.True(resumed.Fields<seed.Fields);
            Assert.Equal(0,resumed.Budget.Requests);
            using var recalled=Open(false);
            Assert.NotNull(recalled.FollowPerformance(true,default));
            Assert.Equal(seed.Fields,recalled.Fields);
        }
        finally { folder.Delete(true); }
    }

    [Fact]
    public async Task IncrementalPracticeResumesLocalEditAndRequiresIndependentReview()
    {
        var folder=Directory.CreateTempSubdirectory("refine-");
        try
        {
            CopperScreenGameLongplay Open(bool practice)
            {
                var game=new CopperScreenGameLongplay(GuestWithVisibleBoot(),"goal",LongplayLimits.Default);
                game.UseKnowledge(folder.FullName,practice);
                game.StartDirect();
                return game;
            }
            using var seed=Open(false);
            for(int i=0;i<10;i++)
            {
                seed.QueueDirect([new([],8,0,0)]);
                seed.ExecuteDirect(default);
            }
            seed.RememberPerformance("original");
            using var trial=Open(true);
            using var stop=new CancellationTokenSource();
            trial.Budget.Changed=()=>{if(trial.Steps.Count==6) stop.Cancel();};
            Assert.Throws<OperationCanceledException>(()=>trial.RefineVerified(stop.Token));
            Assert.Equal(4,trial.Knowledge!.Refinement!.Start);
            var path=Path.Combine(folder.FullName,"edit.game-longplay");
            trial.Save(path,false);
            var saved=GameLongplayCheckpoint.Read(path);
            using var machine=GuestWithVisibleBoot();
            using var stream=new MemoryStream(saved.Origin);
            using var resumed=CopperScreenGameLongplay.Resume(machine.CreateStateCandidate(stream),saved);
            resumed.RestoreJournal(saved.Journal.Steps,default);
            resumed.UseKnowledge(folder.FullName,true);
            using var handler=new ScriptedTrials(()=>new {verdict="complete",frames=new[]{1},evidence="Visible confirmation"});
            using var http=new HttpClient(handler);
            await new CopperScreenAiStartup(http).RunDirect("sk-test-longplay-only",resumed,true,default);
            Assert.Single(handler.Bodies);
            Assert.True(resumed.Fields<seed.Fields);
            using var recalled=Open(false);
            Assert.NotNull(recalled.FollowPerformance(true,default));
            Assert.Equal(resumed.Fields,recalled.Fields);
            using var next=Open(true);
            using var interrupt=new CancellationTokenSource();
            next.Budget.Changed=()=>interrupt.Cancel();
            Assert.Throws<OperationCanceledException>(()=>next.RefineVerified(interrupt.Token));
            Assert.Equal(0,next.Knowledge!.Refinement!.Start);
        }
        finally { folder.Delete(true); }
    }

    [Fact]
    public async Task IncrementalPracticeTimeTrialPromotesFasterVerifiedRouteAndPreservesEarlierBoundary()
    {
        var folder=Directory.CreateTempSubdirectory("pace-");
        try
        {
            CopperScreenGameLongplay Open(string goal,bool practice)
            {
                var game=new CopperScreenGameLongplay(GuestWithVisibleBoot(),goal,LongplayLimits.Default);
                game.UseKnowledge(folder.FullName,practice);
                return game;
            }
            using var seed=Open("first",false);
            seed.StartDirect();
            seed.QueueDirect([new([],12,0,0)]);
            seed.ExecuteDirect(default);
            seed.RememberPerformance("original");
            using var section=Open("next",true);
            section.StartSection("next",default,"first");
            var path=Path.Combine(folder.FullName,"earlier.game-longplay");
            section.Save(path,false);
            using var trial=Open("first",true);
            Assert.True(trial.TimeTrial);
            using var handler=new ScriptedTrials(
                ()=>new {status="move",actions=new CopperPlay.InputSegment[]{new([],4,0,0),new([],5,0,0)}},
                ()=>new {status="goal",actions=Array.Empty<CopperPlay.InputSegment>()},
                ()=>new {verdict="complete",frames=new[]{1},evidence="Visible confirmation"});
            using var http=new HttpClient(handler);
            await new CopperScreenAiStartup(http).RunDirect("sk-test-longplay-only",trial,true,default);
            Assert.Contains("timeTrial",handler.Bodies[0]);
            using var slow=Open("first",true);
            slow.StartDirect();
            slow.QueueDirect([new([],11,0,0)]);
            slow.ExecuteDirect(default);
            Assert.False(slow.RememberPerformance("slower"));
            using var winner=Open("first",false);
            winner.StartDirect();
            Assert.NotNull(winner.FollowPerformance(true,default));
            Assert.Equal(9,winner.Fields);
            Assert.Equal(2,winner.Steps.Count);
            var saved=GameLongplayCheckpoint.Read(path);
            using var machine=GuestWithVisibleBoot();
            using var stream=new MemoryStream(saved.Origin);
            using var resumed=CopperScreenGameLongplay.Resume(machine.CreateStateCandidate(stream),saved);
            resumed.RestoreJournal(saved.Journal.Steps,default);
            resumed.UseKnowledge(folder.FullName,true);
            Assert.Equal(12,resumed.Fields);
            Assert.Equal(seed.Preview(),resumed.BoundaryImage);
        }
        finally {folder.Delete(true);}
    }

    [Fact]
    public async Task TrajectoryFeedbackSurvivesFreshSessionAndShortensUnseenHold()
    {
        var folder=Directory.CreateTempSubdirectory("trajectory-");
        try
        {
            using var handler=new ScriptedTrials(
                ()=>new {status="move",actions=new CopperPlay.InputSegment[]{new(["joystick/fire"],5,0,0)}},
                ()=>new {status="failed",actions=Array.Empty<CopperPlay.InputSegment>()},
                ()=>new {status="move",actions=new CopperPlay.InputSegment[]{new(["joystick/fire"],20,0,0),new([],4,0,0)}});
            using var http=new HttpClient(handler);
            var api=new CopperScreenAiStartup(http);
            using var first=new CopperScreenGameLongplay(GuestWithVisibleBoot(),"objective",LongplayLimits.Default);
            first.UseKnowledge(folder.FullName,false);
            await api.RunDirect("sk-test-longplay-only",first,true,default);
            using var fresh=new CopperScreenGameLongplay(GuestWithVisibleBoot(),"objective",LongplayLimits.Default);
            fresh.UseKnowledge(folder.FullName,false);
            await api.RunDirect("sk-test-longplay-only",fresh,false,default);
            Assert.Contains("similarTrajectories",handler.Bodies[2]);
            Assert.Equal(10,Assert.Single(fresh.Steps).Action.Frames);
            Assert.Empty(fresh.Direct!);
        }
        finally {folder.Delete(true);}
    }

    // Raw Responses envelopes let the regression exercise the real Direct
    // entry point, including transport, accounting and replay journal.
    private sealed class RawTrialResponses(params Func<object>[] replies) : HttpMessageHandler
    {
        internal List<string> Bodies {get;}=[];
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken token)
        {
            Bodies.Add(await request.Content!.ReadAsStringAsync(token));
            return new(System.Net.HttpStatusCode.OK)
            {
                Content=new StringContent(JsonSerializer.Serialize(replies[Bodies.Count-1]()))
            };
        }
    }

    private static object TokenLimited(string id,bool withUsage=true,int outputTokens=10_000) => new
    {
        id,status="incomplete",incomplete_details=new {reason="max_output_tokens"},
        // Even a syntactically valid move in the incomplete body must not run.
        output=new[]{new {type="message",content=new[]{new {type="output_text",
            text=JsonSerializer.Serialize(new {Status="move",Actions=new CopperPlay.InputSegment[]{new(["joystick/left"],99,0,0)}})}}}},
        usage=withUsage ? new {input_tokens=1689,output_tokens=outputTokens} : null
    };

    private static object CompleteMove(string id,int outputTokens=15) => new
    {
        id,status="completed",
        output=new[]{new {type="message",content=new[]{new {type="output_text",
            text=JsonSerializer.Serialize(new {Status="move",Actions=new CopperPlay.InputSegment[]{new(["joystick/fire"],3,0,0)}})}}}},
        usage=new {input_tokens=20,output_tokens=outputTokens}
    };

    [Fact]
    public async Task AstraTokenLimitSettlesOnceAndRetriesFromIdenticalGuestState()
    {
        var folder=Directory.CreateTempSubdirectory("astra-token-limit-");
        try
        {
            using var game=new CopperScreenGameLongplay(GuestWithVisibleBoot(),"Explore",LongplayLimits.Default);
            string checkpoint=Path.Combine(folder.FullName,"test.game-longplay");
            string ledger=Path.Combine(folder.FullName,"ledger");
            game.Save(checkpoint,false);
            var b=game.Budget;
            b.AttachLedger(ledger);
            b.Changed=()=>game.Save(checkpoint,true);
            var picture=game.Preview();
            using var transport=new RawTrialResponses(
                ()=>TokenLimited("first"),
                ()=>{
                    Assert.Empty(game.Steps);
                    Assert.Equal(0,game.Fields);
                    Assert.Equal(picture,game.Preview());
                    Assert.Equal(.413512m,b.Usage!.EstimatedCost);
                    Assert.Equal(1,b.Usage.Settled);
                    return CompleteMove("second");
                });
            using var http=new HttpClient(transport);
            var api=new CopperScreenAiStartup(http);
            Assert.Equal("Macro complete",await api.RunDirect("sk-test-longplay-only",game,false,default));
            Assert.Equal(2,transport.Bodies.Count);
            Assert.Equal(transport.Bodies[0],transport.Bodies[1]);
            foreach(string body in transport.Bodies)
            {
                using var json=JsonDocument.Parse(body);
                Assert.Equal(10_000,json.RootElement.GetProperty("max_output_tokens").GetInt32());
            }
            Assert.Equal(3,game.Fields);
            Assert.Single(game.Steps);
            Assert.Equal("joystick/fire",game.Steps[0].Action.Control);
            Assert.Equal(2,b.Requests);
            Assert.Equal(.414272m,b.EstimatedUsd);
            Assert.Equal(0,b.Usage!.Reserved);
            Assert.Equal(10_015,b.Usage.Output);
            Assert.Null(b.State!.Outstanding);
            Assert.False(b.Paused);
            var saved=GameLongplayCheckpoint.Read(checkpoint).Journal;
            Assert.Equal(2,saved.Requests);
            Assert.Equal(b.EstimatedUsd,saved.EstimatedUsd);
            Assert.Null(saved.Reasoning!.Outstanding);
            Assert.Equal(10_000,saved.Usage!.Recent![0].MaxOutputTokens);
            Assert.Equal(2,Directory.GetFiles(ledger,"*.json",SearchOption.AllDirectories).Count(f=>Path.GetFileName(f) is "1.json" or "2.json"));
            var restored=new LongplayBudget(b.Limits,saved.Requests,saved.EstimatedUsd){State=saved.Reasoning,Usage=saved.Usage};
            restored.AttachLedger(ledger);
            Assert.True(restored.CanRequest);
        }
        finally {folder.Delete(true);}
    }

    [Fact]
    public async Task TokenLimitWithoutUsageRemainsLockedAndNeverRetries()
    {
        using var game=new CopperScreenGameLongplay(GuestWithVisibleBoot(),"Explore",LongplayLimits.Default);
        var picture=game.Preview();
        using var transport=new RawTrialResponses(()=>TokenLimited("unknown",false));
        using var http=new HttpClient(transport);
        var api=new CopperScreenAiStartup(http);
        await Assert.ThrowsAsync<CopperScreenAiException>(()=>api.RunDirect("sk-test-longplay-only",game,false,default));
        Assert.Single(transport.Bodies);
        Assert.Equal(1,game.Budget.Requests);
        Assert.True(game.Budget.Paused);
        Assert.True(game.Budget.State!.Uncertain);
        Assert.NotNull(game.Budget.State.Outstanding);
        Assert.True(game.Budget.Usage!.Reserved>0);
        Assert.Empty(game.Steps);
        Assert.Equal(picture,game.Preview());
    }

    [Fact]
    public async Task RepeatedTokenLimitStopsAfterOneRetryButRemainsResumable()
    {
        using var game=new CopperScreenGameLongplay(GuestWithVisibleBoot(),"Explore",LongplayLimits.Default);
        using var transport=new RawTrialResponses(()=>TokenLimited("first"),()=>TokenLimited("second"),()=>CompleteMove("third"));
        using var http=new HttpClient(transport);
        var api=new CopperScreenAiStartup(http);
        await Assert.ThrowsAsync<CopperScreenAiException>(()=>api.RunDirect("sk-test-longplay-only",game,false,default));
        Assert.Equal(2,transport.Bodies.Count);
        Assert.Empty(game.Steps);
        Assert.Equal(.827024m,game.Budget.EstimatedUsd);
        Assert.Null(game.Budget.State!.Outstanding);
        Assert.True(game.Budget.CanRequest);
        Assert.Equal("Macro complete",await api.RunDirect("sk-test-longplay-only",game,false,default));
        Assert.Equal(3,transport.Bodies.Count);
        Assert.Single(game.Steps);
        Assert.Equal(3,game.Fields);
        Assert.Equal(.827784m,game.Budget.EstimatedUsd);
    }

    [Fact]
    public async Task AstraLargeOutputReservationBlocksSmallBudgetBeforeDispatch()
    {
        using var game=new CopperScreenGameLongplay(GuestWithVisibleBoot(),"Explore",new(28,.40m));
        using var transport=new RawTrialResponses(()=>throw new InvalidOperationException("Must not dispatch"));
        using var http=new HttpClient(transport);
        await Assert.ThrowsAsync<CopperScreenAiException>(()=>new CopperScreenAiStartup(http).RunDirect("sk-test-longplay-only",game,false,default));
        Assert.Empty(transport.Bodies);
        Assert.Equal(0,game.Budget.Requests);
        Assert.Equal(0,game.Budget.EstimatedUsd);
        Assert.Empty(game.Steps);
    }

    [Fact]
    public async Task LegacyPendingDirectReplyKeepsItsOriginal1800TokenFingerprint()
    {
        using var sample=new CopperScreenGameLongplay(GuestWithVisibleBoot(),"Explore",LongplayLimits.Default);
        using var transport=new RawTrialResponses(()=>CompleteMove("sample"));
        using var http=new HttpClient(transport);
        await new CopperScreenAiStartup(http).RunDirect("sk-test-longplay-only",sample,false,default);
        string oldRequest=Assert.Single(transport.Bodies).Replace("\"max_output_tokens\":10000","\"max_output_tokens\":1800",StringComparison.Ordinal);
        Assert.NotEqual(transport.Bodies[0],oldRequest);
        var bytes=System.Text.Encoding.UTF8.GetBytes(oldRequest);
        using var game=new CopperScreenGameLongplay(GuestWithVisibleBoot(),"Explore",LongplayLimits.Default);
        game.StartDirect();
        game.Budget.Begin(Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes)),bytes.Length);
        game.Budget.Complete(JsonSerializer.SerializeToElement(new {id="old",usage=new {input_tokens=20,output_tokens=15}}),
            JsonSerializer.Serialize(new {Status="move",Actions=new CopperPlay.InputSegment[]{new(["joystick/fire"],3,0,0)}}));
        using var neverSend=new RawTrialResponses(()=>throw new InvalidOperationException("Legacy reply must not be sent twice"));
        using var offline=new HttpClient(neverSend);
        Assert.Equal("Macro complete",await new CopperScreenAiStartup(offline).RunDirect("sk-test-longplay-only",game,false,default));
        Assert.Empty(neverSend.Bodies);
        Assert.Equal(1,game.Budget.Requests);
        Assert.Equal(3,game.Fields);
        Assert.Null(game.Budget.State!.Outstanding);
    }

    [Fact]
    public async Task LunaDoesNotInheritAstrasOutputLimit()
    {
        using var game=new CopperScreenGameLongplay(GuestWithVisibleBoot(),"Explore",LongplayLimits.Default);
        using var transport=new RawTrialResponses(()=>CompleteMove("luna"));
        using var http=new HttpClient(transport);
        var api=new CopperScreenAiStartup(http){TrialModel=CopperScreenAiModels.GameHintOptions.Single(m=>m.Id=="gpt-6-luna")};
        Assert.Equal("Macro complete",await api.RunDirect("sk-test-longplay-only",game,false,default));
        using var json=JsonDocument.Parse(Assert.Single(transport.Bodies));
        Assert.Equal(1800,json.RootElement.GetProperty("max_output_tokens").GetInt32());
        Assert.Equal(1800,game.Budget.Usage!.Last!.MaxOutputTokens);
    }

    [Fact]
    public void FeedbackForkIsIsolatedAndOnlyReadsFittedSlowRam()
    {
        using var game = new CopperScreenGameLongplay(new LightweightA500Machine(new()), "Play", LongplayLimits.Default);
        using var branch = game.ForkForFeedback();
        long before = branch.CompletedFrames;
        _ = CopperScreenGameLongplay.ObserveSlowWord(branch, 0x7fffe);
        _ = CopperScreenGameLongplay.ObserveChipWord(branch, 0x1364);
        Assert.Throws<InvalidDataException>(() => CopperScreenGameLongplay.ObserveChipWord(branch, 1));
        Assert.Throws<InvalidDataException>(() => CopperScreenGameLongplay.ObserveChipWord(branch, 0x80000));
        Assert.Throws<InvalidDataException>(() => CopperScreenGameLongplay.ObserveSlowWord(branch, -2));
        Assert.Throws<InvalidDataException>(() => CopperScreenGameLongplay.ObserveSlowWord(branch, 1));
        Assert.Throws<InvalidDataException>(() => CopperScreenGameLongplay.ObserveSlowWord(branch, 0x80000));
        Assert.Equal(before, branch.CompletedFrames);
        branch.ExecuteFrame();
        using var check = game.ForkForFeedback();
        Assert.Equal(before, check.CompletedFrames);
        Assert.Empty(game.Steps);
        using var unfitted = new LightweightA500Machine(new() { SlowRamBytes = 0 });
        Assert.Throws<InvalidDataException>(() => CopperScreenGameLongplay.ObserveSlowWord(unfitted, 0));
    }

    [Fact]
    public async Task FeedbackRetryKeepsTheImageAndControlsButOmitsTheRationale()
    {
        using var transport = new RawTrialResponses(
            () => TokenLimited("limited", outputTokens: 1800),
            () => new
            {
                id = "accepted", status = "completed",
                output = new[] { new { type = "message", content = new[] { new
                {
                    type = "output_text", text = "{\"moves\":[0,3,6,12,19]}"
                } } } },
                usage = new { input_tokens = 20, output_tokens = 15 }
            });
        using var http = new HttpClient(transport);
        var api = new CopperScreenAiStartup(http)
        {
            TrialModel = CopperScreenAiModels.GameHintOptions.Single(x => x.Id == "gpt-6-luna")
        };
        var budget = new LongplayBudget { State = new(), DeferConsumption = true };
        budget.StartNavigationBudget(.10m, "gpt-6-luna");
        var schema = new
        {
            type = "object", additionalProperties = false, required = new[] { "moves", "intent" },
            properties = new
            {
                moves = new { type = "array", minItems = 5, maxItems = 7,
                    items = new { type = "integer", minimum = 0, maximum = 22 } },
                intent = new { type = "string", maxLength = 220 }
            }
        };
        using var reply = await api.AskFeedbackAsync("sk-test-longplay-only", budget,
            "Choose shot delays.", [1, 2, 3], schema, default);
        Assert.Equal(2, transport.Bodies.Count);
        using var full = JsonDocument.Parse(transport.Bodies[0]);
        using var retry = JsonDocument.Parse(transport.Bodies[1]);
        var first = full.RootElement;
        var second = retry.RootElement;
        Assert.Equal(first.GetProperty("input").GetRawText(), second.GetProperty("input").GetRawText());
        Assert.Equal("gpt-6-luna", second.GetProperty("model").GetString());
        Assert.Equal(1800, second.GetProperty("max_output_tokens").GetInt32());
        var original = first.GetProperty("text").GetProperty("format").GetProperty("schema");
        var compact = second.GetProperty("text").GetProperty("format").GetProperty("schema");
        var properties = compact.GetProperty("properties");
        Assert.True(original.GetProperty("properties").TryGetProperty("intent", out _));
        Assert.False(properties.TryGetProperty("intent", out _));
        Assert.Equal("moves", Assert.Single(compact.GetProperty("required").EnumerateArray()).GetString());
        var moves = properties.GetProperty("moves");
        var before = original.GetProperty("properties").GetProperty("moves");
        Assert.Equal(7, before.GetProperty("maxItems").GetInt32());
        Assert.Equal(5, moves.GetProperty("maxItems").GetInt32());
        Assert.Equal(before.GetProperty("items").GetRawText(), moves.GetProperty("items").GetRawText());
        Assert.Equal(5, reply.RootElement.GetProperty("moves").GetArrayLength());
        Assert.Equal(2, budget.Requests);
        Assert.Equal(.0010784m, budget.EstimatedUsd);
        Assert.NotNull(budget.State!.Pending);
        budget.AcceptResponse();
        Assert.Null(budget.State!.Outstanding);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task LunaPauseSettlesOnlyAnAlreadyDispatchedRequest(bool inFlight)
    {
        using var pause = new CancellationTokenSource();
        if (!inFlight) pause.Cancel();
        using var transport = new ScriptedTrials(() =>
        {
            pause.Cancel();
            return new { lane = -5 };
        });
        using var http = new HttpClient(transport);
        var api = new CopperScreenAiStartup(http)
        {
            TrialModel = CopperScreenAiModels.GameHintOptions.Single(x => x.Id == FeedbackDriver.Model)
        };
        var budget = new LongplayBudget { State = new(), DeferConsumption = true };
        budget.StartNavigationBudget(.10m, FeedbackDriver.Model);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            api.AskFeedbackAsync("sk-test-longplay-only", budget, "Choose lane", [1, 2, 3], new { type = "object" }, pause.Token));
        Assert.Equal(inFlight ? 1 : 0, transport.Bodies.Count);
        Assert.Equal(transport.Bodies.Count, budget.Requests);
        Assert.Equal(inFlight ? .0000095m : 0m, budget.EstimatedUsd);
        Assert.Equal(inFlight, budget.State!.Pending != null);
        Assert.False(budget.Paused);
        budget.AcceptResponse();
        Assert.Null(budget.State!.Outstanding);
        Assert.True(budget.CanRequest);
    }

    [Fact]
    public async Task FeedbackPolicyUsesLunaAndSettlesBeforeAcceptance()
    {
        using var transport = new ScriptedTrials(() => new { lane = -5 });
        using var http = new HttpClient(transport);
        var api = new CopperScreenAiStartup(http)
        {
            TrialModel = CopperScreenAiModels.GameHintOptions.Single(x => x.Id == "gpt-6-luna")
        };
        var budget = new LongplayBudget { State = new(), DeferConsumption = true };
        budget.StartNavigationBudget(.10m, "gpt-6-luna");
        using var reply = await api.AskFeedbackAsync("sk-test-longplay-only", budget, "Choose lane",
            [1, 2, 3], new { type = "object" }, default);
        using var sent = JsonDocument.Parse(Assert.Single(transport.Bodies));
        var request = sent.RootElement;
        Assert.False(request.GetProperty("store").GetBoolean());
        Assert.Equal("gpt-6-luna", request.GetProperty("model").GetString());
        var message = Assert.Single(request.GetProperty("input").EnumerateArray());
        var picture = Assert.Single(message.GetProperty("content").EnumerateArray());
        Assert.Equal("data:image/png;base64,AQID", picture.GetProperty("image_url").GetString());
        Assert.Equal(-5, reply.RootElement.GetProperty("lane").GetInt32());
        Assert.Equal("gpt-6-luna", budget.Usage!.Last!.Model);
        Assert.Equal(.0000095m, budget.EstimatedUsd);
        Assert.Equal(0m, budget.Usage.Reserved);
        Assert.NotNull(budget.State!.Pending);
        budget.AcceptResponse();
        Assert.Null(budget.State.Outstanding);
        Assert.Equal(1, budget.Requests);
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
