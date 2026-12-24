#if COPPERPLAY_COLD
using CopperPlay;

namespace CopperScreen;

internal sealed partial class CopperScreenGameLongplay
{
    internal sealed partial class Episode
    {
        private ColdOutcomes? coldObserver;
        internal Dictionary<int,OutcomeReading> Outcomes { get; } = [];
        private readonly Dictionary<int,int[]> signatures = [];
        private readonly Dictionary<int,int> horizons = [];
#if COPPERPLAY_COLD_PROGRESS
        private readonly ColdReadings readings=new();
#endif

        private static OutcomeFrame Frame(int[] pixels,ScreenNumber[] fields)
        {
            var lines=LongplayWords.ResultLines(pixels,Width,Height);
            var counters=new Dictionary<string,long>();
            var numbers=Read(pixels).Where(n=>n.Quality>=85 && n.Digits.Length<=18).ToArray();
            foreach(var field in fields)
            {
                var hits=numbers.Where(field.SameField).ToArray();
                if(hits.Length==1 && fields.Count(hits[0].SameField)==1)
                    counters[$"{field.Right},{field.Y}"]=hits[0].Value;
            }
            return new(lines,counters);
        }

        private static int[] Signature(int[] pixels) => Enumerable.Range(0,40*25)
            .Select(i=>pixels[(i/40*16+8)*Width+i%40*16+8]).ToArray();

        private void ObserveCold(int id,int parent,int[] before,int[] end,int[] later,List<int[]> omitted,int horizon)
        {
            signatures.TryAdd(parent,Signature(before));
            var current=signatures[id]=Signature(end);
            var delayed=Signature(later);
            static int Distance(int[] a,int[] b) => a.Where((v,i)=>v!=b[i]).Count();
            bool reset=false;
            for(int p=Search.Positions[parent].Parent;p>=0;p=Search.Positions[p].Parent)
            {
                var old=signatures[p];
                if(Distance(old,signatures[parent])>200 && Distance(old,current)<50 && Distance(old,delayed)<50)
                {
                    reset=true;
                    break;
                }
            }
            horizons[id]=horizon;
#if COPPERPLAY_COLD_PROGRESS
            Outcomes[id]=coldObserver!.Observe(id,parent,readings.Window(id,parent,Width,Height,before,end,later,omitted,reset));
#else
            var fields=Read(before).Where(n=>n.Quality>=85 && n.Digits.Length<=18).ToArray();
            Outcomes[id]=coldObserver!.Observe(id,parent,new(Frame(before,fields),Frame(end,fields),
                Frame(later,fields),omitted.Select(p=>Frame(p,fields)).ToArray(),reset));
#endif
        }

        internal ColdSearch<GameLongplayAction> ExploreCold(EpisodeLimits limits,
            Func<Position<GameLongplayAction>,ColdEvidence?>? assess=null)
        {
            if(Search.Positions.Count!=1) throw new InvalidOperationException("Expected a fresh episode.");
            var plan=new ColdSearch<GameLongplayAction>(Search,new(Digest(game._machine)));
            coldObserver=new();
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
                var node=Search.Positions[id];
                var evidence=assess?.Invoke(node);
                if(evidence==null && Outcomes.TryGetValue(id,out var reading))
                    evidence=plan.Interpret(id,reading);
                plan.Observe(id,evidence);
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
            bool VerifyGoal()
            {
                if(confirm!=null) return confirm(Preview(m));
                if(!horizons.TryGetValue(id,out int horizon)) return false;
                var endpoint=Frame(Picture(m,Width,Height),[]);
                for(int i=0;i<horizon;i++) StepPrivate(m);
                return ColdOutcomes.Stable(endpoint,Frame(Picture(m,Width,Height),[]))==OutcomeKind.Victory;
            }
            return plan.Verify(id,Replay,VerifyGoal);
        }
    }
}
#endif
