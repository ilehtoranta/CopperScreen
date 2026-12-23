namespace CopperScreen;

internal sealed record ControlResponse(GameLongplayAction Input, LongplayPoint? Aim,
    int RepeatedPixels, LongplayPoint EffectCentre, CounterEffect[] DirectCounters, GameLongplayAction[]? Sequence,
    CounterEffect[] JointCounters, MotionTrack? Track = null);

internal sealed record ControlSurvey(int Tested, int Fields, ControlResponse[] Responses);

internal sealed partial class CopperScreenGameLongplay
{
    private (int Steps, int Fields, ControlSurvey Survey)? lastSurvey;

    internal static IEnumerable<LongplayPoint> ControlLocations(LongplayPointer pointer, ScreenNumber[] numbers)
    {
        // Repeated, aligned labels suggest a row or column of controls.
        var labels = numbers.Where(n => n.Quality >= 80).ToArray();
        int Neighbours(ScreenNumber n) => labels.Count(b => Math.Abs(b.Height-n.Height) <= 2 &&
            (Math.Abs(b.Y-n.Y) <= 2 || Math.Abs(b.X-n.X) <= 2));
        return labels.Where(n => Neighbours(n) >= 3).OrderByDescending(Neighbours)
            .Select(pointer.NumberCentre).Distinct();
    }

    internal static GameLongplayAction[] Travel(LongplayPoint from, LongplayPoint to)
    {
        int x = to.X-from.X, y = to.Y-from.Y;
        var moves = new List<GameLongplayAction>();
        while (x != 0 || y != 0)
        {
            int dx = Math.Clamp(x,-100,100), dy = Math.Clamp(y,-100,100);
            moves.Add(new("mouse","move",3,dx,dy));
            x -= dx;
            y -= dy;
        }
        return moves.ToArray();
    }

    // Only count pixels with an identical transition in both
    // experiments. Shared animation and the matched pointer path cancel out.
    internal static (int Count, LongplayPoint? Centre) RepeatedResponse(
        int[] first, int[] baseline, int[] second, int[] control)
    {
        int count = 0;
        long x = 0, y = 0;
        for (int i=0; i<first.Length; i++)
        {
            if (first[i] == baseline[i] || first[i] != second[i] || baseline[i] != control[i]) continue;
            x += i%Width;
            y += i/Width;
            count++;
        }
        return (count,count == 0 ? null : new((int)(x/count),(int)(y/count)));
    }

    internal static CounterEffect[] JointEffects(CounterEffect[] withoutTarget, CounterEffect[] withoutSelection) =>
        withoutTarget.Intersect(withoutSelection).Where(c => c.Before == c.Control).ToArray();

    private static LongplayPoint PredictPress(LongplayPoint aim, LongplayMotion motion, int setupFields)
    {
        int elapsed=setupFields+Travel(aim,motion.At12).Sum(a => a.Frames+1)+1;
        int Predict(int pos,int drift) => pos+(int)Math.Round(drift*(elapsed-LongplayPointer.Interval)/
            (double)LongplayPointer.Interval);
        return new(Predict(motion.At12.X,motion.DriftPer12.X),Predict(motion.At12.Y,motion.DriftPer12.Y));
    }

    private static CounterEffect[] ComparePair(ScreenNumber[] before,
        (int[] Now,int[] Mid,int[] End) both, (int[] Now,int[] Mid,int[] End) selectionOnly,
        (int[] Now,int[] Mid,int[] End) targetOnly)
    {
        static ScreenNumber[] Read(int[] pixels) => LongplayNumbers.Read(pixels,Width,Height);
        var mid = Read(both.Mid);
        var end = Read(both.End);
        var a = LongplayCounters.Compare(before,mid,end,Read(selectionOnly.Mid),Read(selectionOnly.End));
        var b = LongplayCounters.Compare(before,mid,end,Read(targetOnly.Mid),Read(targetOnly.End));
        return JointEffects(a,b);
    }

    internal ControlSurvey DiscoverControls(LongplayPointer? pointer, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (!SupportsTrials || Faulted) return new(0,0,[]);
        if (lastSurvey is { } cached && cached.Steps == Steps.Count && cached.Fields == Fields)
            return cached.Survey;
        const int horizon = 16;
        int limit = 3200;
        using var origin = new ExperimentOrigin(this);
        ScreenNumber[] Read(int[] pixels) => LongplayNumbers.Read(pixels,Width,Height);
        var before = Read(Picture(_machine,Width,Height));
        var responses = new List<ControlResponse>();
        int tested = 0;
        bool Fits(GameLongplayAction[] a,int copies)
        {
            int length = a.Sum(x => x.Frames+1)+horizon;
            return LongplayTrialPlan.ValidActions(a,true) && Steps.Count+a.Length <= MaxSteps &&
                Fields+length <= MaxFields && origin.Fields+copies*length <= limit;
        }
        IEnumerable<(LongplayPoint? Aim, GameLongplayAction Input)> Candidates()
        {
            if (pointer != null)
            {
                foreach (var point in ControlLocations(pointer,before).Take(10))
                    yield return (point,new("mouse","left",5));
                // Include proposed clicks even in interfaces without numeric labels.
                foreach (var note in TrialMemory.Reverse().Where(n => n.Anchor == Steps.Count))
                {
                    var position = pointer.Cursor;
                    foreach (var action in note.Actions)
                    {
                        if (action.Kind != "mouse") continue;
                        position = new(position.X+action.X,position.Y+action.Y);
                        if (position.X < 0 || position.Y < 0 || position.X >= pointer.Width || position.Y >= pointer.Height) break;
                        if (action.Control != "move")
                            yield return (position,new("mouse",action.Control,5));
                    }
                }
            }
            foreach (var action in TrialMemory.SelectMany(n => n.Actions)
                .Where(a => a.Kind is "key" or "joystick" && a.Supported(IsCd32)).DistinctBy(a => (a.Kind,a.Control)))
                yield return (null,action with { Frames=5 });
            if (pointer == null || !ControlLocations(pointer,before).Any())
            {
                foreach (var direction in new[] { "left","right","up","down","fire" })
                    yield return (null,new("joystick",direction,5));
                if (!IsCd32)
                    foreach (var key in new[] { "CursorLeft","CursorRight","CursorUp","CursorDown","Space" })
                        yield return (null,new("key",key,5));
            }
        }
        foreach (var (aim,input) in Candidates().Distinct().Take(12))
        {
            GameLongplayAction[] moves = aim == null ? [] : Travel(pointer!.Cursor,aim);
            GameLongplayAction[] withdraw = aim == null ? [] : Travel(aim,pointer!.Cursor);
            GameLongplayAction[] probe = [..moves,input,..withdraw];
            GameLongplayAction[] longer = [..moves,input with { Frames=9 },..withdraw];
            if (!Fits(longer,4)) continue;
            tested++;
            var first = origin.Simulate(probe,horizon,token);
            var baseline = origin.Simulate(TrialVariants.Control(probe),horizon,token);
            if (first.End.AsSpan().SequenceEqual(baseline.End)) continue;
            var second = origin.Simulate(longer,horizon,token);
            var control = origin.Simulate(TrialVariants.Control(longer),horizon,token);
            var repeat = RepeatedResponse(first.End,baseline.End,second.End,control.End);
            if (repeat.Count < 4 || repeat.Centre == null) continue;
            var direct = LongplayCounters.Compare(before,Read(first.Mid),Read(first.End),Read(baseline.Mid),Read(baseline.End));
            if (direct.Length > 0)
            {
                var check = LongplayCounters.Compare(before,Read(second.Mid),Read(second.End),Read(control.Mid),Read(control.End));
                direct = direct.Intersect(check).ToArray();
            }
            var response = new ControlResponse(input,aim,repeat.Count,repeat.Centre,direct,null,[]);
            var primary = pointer?.Tracks.FirstOrDefault(t => t.WaitFields == 0);
            if ((primary?.Start ?? pointer?.Motion.FirstOrDefault()) is { } motion)
                response = TestTarget(response,motion,primary) ?? response;
            if (response.Sequence == null)
                Remember(ControlMemory.Direct(input,aim,repeat.Count,first.End,baseline.End,second.End,control.End));
            responses.Add(response);
        }
        // Preserve the full base survey before spending a separate bounded
        // allowance on the earliest alternative heading.
        if (pointer != null)
        {
            var primary = pointer.Tracks.FirstOrDefault(t => t.WaitFields == 0);
            var alternate = pointer.Tracks.FirstOrDefault(t => t != primary);
            if (alternate != null)
            {
                limit += 3200;
                foreach (var item in responses.OrderByDescending(r => r.Sequence != null).ToArray())
                    if (TestTarget(item,alternate.Start,alternate) is { } verified)
                        responses.Add(verified);
            }
        }
        ControlResponse? TestTarget(ControlResponse item,LongplayMotion motion,MotionTrack? track)
        {
            var input = item.Input;
            if (item.Aim is { } aim && input.Control == "left" && pointer != null)
            {
                var moves = Travel(pointer.Cursor,aim);
                if (track is { WaitFields: > 0 })
                    moves = [new("wait","",track.WaitFields-1),..moves];
                int delay = track?.WaitFields ?? 0;
                var target=PredictPress(aim,motion,moves.Sum(a => a.Frames+1)-delay+input.Frames+1);
                GameLongplayAction[] pair = [..moves,input,..Travel(aim,target),input,new("wait","",24)];
                if (target.X >= 0 && target.Y >= 0 && target.X < pointer.Width && target.Y < pointer.Height && Fits(pair,3))
                {
                    var omitSelection = pair.ToArray();
                    omitSelection[moves.Length] = input with { Control="move" };
                    var both = origin.Simulate(pair,horizon,token);
                    var selectionOnly = origin.Simulate(TrialVariants.Control(pair),horizon,token);
                    var targetOnly = origin.Simulate(omitSelection,horizon,token);
                    var joint = ComparePair(before,both,selectionOnly,targetOnly);
                    if (joint.Length > 0)
                    {
                        var centre = new LongplayPoint(target.X*Width/pointer.Width,target.Y*Height/pointer.Height);
                        Remember(ControlMemory.Observe(aim,centre,joint[0],both,selectionOnly,targetOnly));
                        return item with { Sequence=pair, JointCounters=joint, Track=track };
                    }
                }
            }
            return null;
        }
        var survey = new ControlSurvey(tested,origin.Fields,responses.ToArray());
        lastSurvey = (Steps.Count,Fields,survey);
        return survey;
    }
}
