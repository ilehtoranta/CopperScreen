using CopperPlay;

namespace CopperScreen;

internal sealed partial class CopperScreenGameLongplay
{
    internal sealed partial class Episode
    {
        private void PreviewControls(int parent,Experiment<GameLongplayAction>[] choices,EpisodeLimits limits)
        {
            const int horizon=36,interval=4;
            var n=Search.Positions[parent];
            if(n.Previews.Length!=0 || n.Result.SceneChange || n.Review!=null ||
                n.Action?.Hold==null || n.Effects.Length==0 || game.Fields+n.Time+horizon+1>MaxFields) return;
            var candidates=choices.Where(c=>c.Hold!=null && c.Inputs.Length==1)
                .OrderByDescending(c=>c.Window?.Priority ?? 0)
                .DistinctBy(c=>(c.Control,c.Target)).Take(4).ToArray();
            int copies=candidates.Length+1;
            if(copies<3 || Search.Fields+copies*(horizon+1)+2*(horizon+61)>limits.Fields ||
                n.SurveyFields+copies*(horizon+1)>15000 || Search.Transitions+copies+2>limits.Transitions) return;
            var start=Snapshot(parent);
            using var source=Copy(start);
            var before=Picture(source,Width,Height);
            n.Visual??=ObserveVisual(VisualMemory.Empty,before,default);
            MotionEstimate Sample(GameLongplayAction action,SoundProbe sound,out VisualMemory visual)
            {
                using var m=Copy(start);
                int elapsed=0;
                var samples=new List<int[]>(3);
                int[] end=[];
                GameLongplayAction.Apply(m,action with {Frames=horizon},()=>
                {
                    StepPrivate(m);
                    if(elapsed<horizon) sound.Add(m.AudioSamples.Span);
                    if(++elapsed>=horizon-2*interval && elapsed%interval==0) samples.Add(Picture(m,320,200));
                    if(elapsed==horizon) end=Picture(m,Width,Height);
                });
                visual=ObserveVisual(n.Visual,end,CameraMotion.Detect(before,end,Width,Height));
                return PredictiveControl.Measure(samples[0],samples[1],samples[2],320,interval);
            }
            var quiet=new SoundProbe();
            var idle=Sample(new("wait","",horizon),quiet,out var baseline);
            var previews=new List<ControlPreview>{new("wait","time",horizon,idle.Summary(),0,horizon)};
            foreach(var c in candidates)
            {
                var sound=new SoundProbe();
                var motion=Sample(c.Inputs[0],sound,out var visual);
                previews.Add(n.Visual.Compare(PredictiveControl.Evaluate(c.Control,c.Target,horizon,motion,idle),visual,baseline)
                    with {Sounds=sound.Compare(quiet)});
            }
            n.SurveyFields+=copies*(horizon+1);
            n.Previews=previews.ToArray();
        }
    }
}
