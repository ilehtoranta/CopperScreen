#if COPPERPLAY_ROUTE_TIMING
using CopperPlay;

namespace CopperScreen;

// Freeze the instrument and deadlines on the reference. Never rediscover a
// more favourable gauge on a challenger, or count every decision equally.
internal sealed class SectionPace
{
    private readonly PaceTrace gauge;
    private readonly PaceObservation[] reference;
    private readonly int[] times;
    private readonly double[] baseline;

    private SectionPace(int[] times,PaceObservation[] samples,PaceTrace gauge,double[] readings)
    {
        this.times=times;
        reference=samples;
        this.gauge=gauge;
        baseline=readings;
    }

    internal static SectionPace? Learn(int[] times,PaceObservation[] samples)
    {
        if(times.Length<16 || times.Length!=samples.Length || times[0]!=0 ||
           times.Zip(times.Skip(1)).Any(p=>p.First>=p.Second)) return null;
        var trace=PaceTrace.Learn(samples.Select(s=>s.Bars).ToArray());
        return trace!=null && Read(trace,times,samples) is {} values ? new(times,samples,trace,values) : null;
    }

    static double[]? Read(PaceTrace trace,int[] times,PaceObservation[] samples)
    {
        var v=samples.Select(s=>trace.Read(s.Bars)).ToArray();
        if(v[0]==null || v[^1]==null || v.Count(x=>x==null)*20>v.Length) return null;
        var result=new double[v.Length];
        for(int i=0;i<v.Length;i++)
        {
            if(v[i] is long value) result[i]=(double)value/trace.Extent;
            else if(v[i-1] is long a && v[i+1] is long b)
                result[i]=(a+(double)(b-a)*(times[i]-times[i-1])/(times[i+1]-times[i-1]))/trace.Extent;
            else return null;
        }
        return result;
    }

    internal double? Score(PaceObservation[] samples)
    {
        if(samples.Length!=times.Length || Read(gauge,times,samples) is not {} values ||
           values[0]!=baseline[0] || Journey.Error(samples[^1].Picture,reference[^1].Picture)>.065) return null;
        var progress=RouteProgress.Measure(reference,samples,times);
        if(progress is {Aligned:true,LeadFields:<0} || progress is {DistanceGain:<0}) return null;
        double Mean(double[] v,int start)=>SustainedPace.Measure(v[start],
            times[(start+1)..].Select(t=>t-times[start]).ToArray(),v[(start+1)..]).Mean;
        // A brief advantage that leaves the next decision worse off is
        // not an improvement. Compare the exit interval, not a single frame.
        int exit=times.Length-1-Math.Max(3,times.Length/8);
        if(Mean(values,exit)<Mean(baseline,exit)) return null;
        // A single bright frame can inflate a bar reading. An advantage
        // must survive removal of its largest positive sample contribution.
        double gain=0,peak=0;
        for(int i=1;i<times.Length;i++)
        {
            double span=(times[Math.Min(i+1,times.Length-1)]-times[i-1])*.5;
            double contribution=span*(values[i]-baseline[i]);
            gain+=contribution;
            peak=Math.Max(peak,contribution);
        }
        if(peak>0 && gain<=peak) return null;
        return Mean(values,0);
    }

    // When no encounter supplied a proposal, probe both directions around
    // transitions followed by sustained losses. Rotate ties across retries.
    internal IEnumerable<TimingEdit> Alternatives(TimingStep[] route,int round)
    {
        List<(int Step,double Loss)> edges=[];
        int elapsed=0;
        for(int i=0;i<route.Length-1;i++)
        {
            var a=route[i].Input;
            var b=route[i+1].Input;
            elapsed+=a.Fields;
            if(a.X!=0 || a.Y!=0 || b.X!=0 || b.Y!=0 ||
               DemonstrationPolicy.Same(a,b) || a.Fields+b.Fields<3) continue;
            int k=Array.FindLastIndex(times,t=>t<=elapsed);
            if(k<0 || k+3>=times.Length) continue;
            double loss=0;
            for(int j=k+1;j<times.Length && times[j]<=elapsed+InputMacro.MaxDuration;j++)
                loss+=(times[j]-Math.Max(elapsed,times[j-1]))*Math.Max(0,baseline[k]-baseline[j]);
            edges.Add((i,loss));
        }
        var ranked=edges.OrderByDescending(e=>e.Loss).ToArray();
        for(int k=0;k<Math.Min(2,ranked.Length);k++)
        {
            int i=ranked[((long)round*2+k)%ranked.Length].Step;
            var a=route[i].Input;
            var b=route[i+1].Input;
            int shift=Math.Max(1,Math.Min(a.Fields,b.Fields)/3);
            foreach(int delta in new[]{-shift,shift})
                if(a.Fields+delta is >0 and <=InputMacro.MaxDuration &&
                   b.Fields-delta is >0 and <=InputMacro.MaxDuration)
                    yield return new(i,route[i].Source,[a with {Fields=a.Fields+delta},b with {Fields=b.Fields-delta}]);
        }
    }
}
#endif
