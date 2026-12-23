#if COPPERPLAY_COLD
using CopperPlay;

namespace CopperScreen;

internal sealed partial class CopperScreenGameLongplay
{
    internal sealed partial class Episode
    {
        internal ColdSearch<GameLongplayAction> ExploreCold(EpisodeLimits limits,
            Func<Position<GameLongplayAction>,ColdEvidence?>? assess=null)
        {
            if(Search.Positions.Count!=1) throw new InvalidOperationException("Expected a fresh episode.");
            var plan=new ColdSearch<GameLongplayAction>(Search,new(Digest(game._machine)));
            Experiment<GameLongplayAction>[] Menu(int index)
            {
                cancel.ThrowIfCancellationRequested();
                int reserve=index==0 ? RootSurveyReserve : SurveyReserve;
                if(limits.Fields-Search.Fields<reserve) return [];
                return Choices(index);
            }
            while(plan.Next(limits,Menu) is {} request)
            {
                cancel.ThrowIfCancellationRequested();
                int id=Try(request,limits);
                if(id<0) break;
                plan.Observe(id,assess?.Invoke(Search.Positions[id]));
            }
            return plan;
        }

        // Recreate the recording before the fork. Never reuse a cached branch for verification.
        internal ColdReplay CheckCold(ColdSearch<GameLongplayAction> plan,int id,
            Func<byte[],bool>? confirm=null)
        {
            using var source=new MemoryStream(game._origin,false);
            using var m=(game._replaySeed??game._machine).CreateStateCandidate(source);
            if(Digest(m)!=game._originPicture) throw new InvalidDataException("Cold origin mismatch.");
            foreach(var step in game.Steps)
            {
                if(step.Swap is {} disk) Swap(m,game._swapImages[disk],()=>StepPrivate(m));
                else GameLongplayAction.Apply(m,step.Action,()=>StepPrivate(m));
                if(Digest(m)!=step.Picture) throw new InvalidDataException("Cold prefix mismatch.");
            }
            if(Digest(m)!=plan.Evidence[0].State) throw new InvalidDataException("Wrong fork.");
            IEnumerable<string> Replay(GameLongplayAction[] route)
            {
                foreach(var input in route)
                {
                    GameLongplayAction.Apply(m,input,()=>StepPrivate(m));
                    yield return Digest(m);
                }
            }
            return plan.Verify(id,Replay,()=>confirm?.Invoke(Preview(m))==true);
        }
    }
}
#endif
