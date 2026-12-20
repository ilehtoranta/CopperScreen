using CopperPlay;

namespace CopperScreen;

internal sealed record ControlBranch(LongplayPoint Cursor, GameLongplayAction[] Inputs,
    CounterEffect[] Counters, Evaluation Evaluation);

internal sealed partial class CopperScreenGameLongplay
{
    // Offline integration exercise. Keep action prefixes instead of retaining a
    // machine for every alternative. Each transition replays from a private origin.
    internal SearchResult<ControlBranch,LongplayPoint> SearchControlPairs(LongplayPointer pointer,
        CancellationToken token)
    {
        if (!SupportsTrials || Faulted) throw new InvalidOperationException("Private trials unavailable.");
        token.ThrowIfCancellationRequested();
        const int horizon=16, maxFields=3200;
        using var origin=new ExperimentOrigin(this);
        ScreenNumber[] Read(int[] pixels) => LongplayNumbers.Read(pixels,Width,Height);
        var before=Read(Picture(_machine,Width,Height));
        var controls=ControlLocations(pointer,before).Take(10).ToArray();
        var press=new GameLongplayAction("mouse","left",5);

        IEnumerable<LongplayPoint> Actions(ControlBranch parent)
        {
            if (parent.Inputs.Length==0) return controls;
            int fields=parent.Inputs.Sum(a => a.Frames+1);
            return pointer.Motion.Select(m => PredictPress(parent.Cursor,m,fields))
                .Where(p => p.X>=0 && p.Y>=0 && p.X<pointer.Width && p.Y<pointer.Height)
                .Distinct().Take(2);
        }

        ControlBranch Advance(ControlBranch parent,LongplayPoint target,CancellationToken cancel)
        {
            bool first=parent.Inputs.Length==0;
            GameLongplayAction[] inputs=[..parent.Inputs,..Travel(parent.Cursor,target),press];
            if (!first) inputs=[..inputs,new("wait","",24)];
            int length=inputs.Sum(a => a.Frames+1)+horizon;
            if (!LongplayTrialPlan.ValidActions(inputs,true) || Steps.Count+inputs.Length>MaxSteps ||
                Fields+length>MaxFields || origin.Fields+(first ? 2 : 3)*length>maxFields)
                return new(target,inputs,[],new(0,BranchStatus.DeadEnd));

            var actual=origin.Simulate(inputs,horizon,cancel);
            var withoutLast=origin.Simulate(TrialVariants.Control(inputs),horizon,cancel);
            if (first)
            {
                var direct=LongplayCounters.Compare(before,Read(actual.Mid),Read(actual.End),
                    Read(withoutLast.Mid),Read(withoutLast.End));
                // This exercise explicitly seeks a neutral setup. A direct
                // counter effect belongs to a different experiment.
                return new(target,inputs,direct,new(0,direct.Length==0 ? BranchStatus.Continue : BranchStatus.DeadEnd));
            }
            var omitFirst=inputs.ToArray();
            omitFirst[parent.Inputs.Length-1]=press with { Control="move" };
            var withoutFirst=origin.Simulate(omitFirst,horizon,cancel);
            var joint=ComparePair(before,actual,withoutLast,withoutFirst);
            return new(target,inputs,joint,new(joint.Length,joint.Length>0 ? BranchStatus.Goal : BranchStatus.DeadEnd));
        }

        return BeamSearch.Run<ControlBranch,LongplayPoint>(new(pointer.Cursor,[],[],new(0)),
            Actions,Advance,b => b.Evaluation,new(MaxDepth:2,BeamWidth:10,MaxSimulations:30),
            cancellationToken:token);
    }
}
