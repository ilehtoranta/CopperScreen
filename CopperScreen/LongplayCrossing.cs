#if COPPERPLAY_CHECKPOINT_CROSSING
using CopperPlay;

namespace CopperScreen;

internal sealed partial class CopperScreenGameLongplay
{
    internal LearnedCrossing? LearnCrossing(MemoryStream state,int recordedFields,
        ExtendedResult extension,CancellationToken cancel)
    {
        if(Budget.Paused || Budget.State?.Outstanding!=null || recordedFields<=0) return null;
        return CrossingLearning.Learn(extension,recordedFields,Replay,cancel);

        CrossingReplay Replay(InputSegment[] plan)
        {
            if(plan.Sum(p=>p.Fields)>MaxFields-Fields) return new([],[]);
            state.Position=0;
            using var branch=_machine.CreateStateCandidate(state);
            List<DemonstrationStep> history=[];
            List<CrossingFrame> frames=[];
            int elapsed=0;
            const int interval=10;
            bool cleared=false;
            foreach(var input in plan)
            {
                GameLongplayAction.Apply(branch,Hold(input),()=>
                {
                    cancel.ThrowIfCancellationRequested();
                    Step(branch);
                    int delta=++elapsed-recordedFields;
                    if(cleared || delta < -2*interval || delta%interval!=0) return;
                    var words=LongplayWords.ResultLines(Picture(branch,Width,Height),Width,Height);
                    frames.Add(new(elapsed,words,Digest(branch)));
                    if(frames.Count>=9 && CrossingLearning.Detect(frames.ToArray(),recordedFields)!=null)
                        cleared=true;
                });
                history.Add(new(input,Digest(branch)));
            }
            JourneyTrials++;
            return new(history.ToArray(),frames.ToArray());
        }
    }
}
#endif
