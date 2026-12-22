using System.Text.Json;
using System.Text.Json.Serialization;

namespace CopperScreen;

// Only the description goes to the planner. The exact tested inputs stay local.
internal sealed record VerifiedAction(string Id, LongplayPoint Aim, LongplayPoint Target,
    int Fields, CounterEffect[] JointCounters, [property: JsonIgnore] GameLongplayAction[] Inputs,
    ControlMemory? Observed = null, MotionTrack? Track = null)
{
    internal static VerifiedAction[] Menu(ControlSurvey? survey, LongplayPointer? pointer,
        int anchor, int fields, bool milestones, IReadOnlyList<LongplayTrialNote> history,
        IReadOnlyList<ControlMemory>? memory = null)
    {
        if (survey == null || pointer == null) return [];
        var menu = new List<VerifiedAction>();
        for (int i = 0; i < survey.Responses.Length; i++)
        {
            var response = survey.Responses[i];
            if (response.Sequence is not { } inputs || response.Aim == null ||
                response.JointCounters.Length == 0 || !LongplayTrialPlan.ValidActions(inputs,milestones) ||
                anchor + inputs.Length > CopperScreenGameLongplay.MaxSteps ||
                history.Any(n => n.Anchor == anchor && n.Actions.SequenceEqual(inputs)) ||
                menu.Any(m => m.Inputs.SequenceEqual(inputs))) continue;
            int duration = inputs.Sum(a => a.Frames+1);
            if (fields + duration > CopperScreenGameLongplay.MaxFields) continue;
            var target = new LongplayPoint(pointer.Cursor.X + inputs.Sum(a => a.X),
                pointer.Cursor.Y + inputs.Sum(a => a.Y));
            var suffix = response.Track == null ? "" : "-" + response.Track.Direction;
            menu.Add(new($"S{anchor}-{i+1}{suffix}",response.Aim,target,duration,response.JointCounters,inputs.ToArray(),
                memory?.FirstOrDefault(m => m.Matches(response.Aim,response.JointCounters[0])),response.Track));
        }
        return menu.ToArray();
    }
}

internal sealed partial class CopperScreenAiStartup
{
    internal static object TrialActionSchema(VerifiedAction[] menu,BeamOption[]? branches=null,bool cd32=false)
    {
        static object Primitive(string kind, string[] controls, int frames)
        {
            int delta = kind == "mouse" ? 100 : 0;
            var axis = new { type = "integer", minimum = -delta, maximum = delta };
            return new
            {
                type = "object",
                properties = new
                {
                    kind = new { type = "string", @enum = new[] { kind } },
                    control = new { type = "string", @enum = controls },
                    frames = new { type = "integer", minimum = 1, maximum = frames },
                    x = axis, y = axis
                },
                required = new[] { "kind", "control", "frames", "x", "y" },
                additionalProperties = false
            };
        }
        List<object> anyOf = [];
        var ids=menu.Select(m => m.Id).Concat((branches ?? []).Select(b => b.Id)).ToArray();
        if (ids.Length > 0) anyOf.Add(new
        {
            type = "object",
            properties = new
            {
                kind = new { type = "string", @enum = new[] { "sequence" } },
                control = new { type = "string", @enum = ids }
            },
            required = new[] { "kind", "control" },
            additionalProperties = false
        });
        anyOf.Add(Primitive("wait", [""], 649));
        anyOf.Add(Primitive("mouse", ["move", "left", "right"], 120));
        anyOf.Add(Primitive("key", GameLongplayAction.Keys, 120));
        anyOf.Add(Primitive("joystick", GameLongplayAction.DirectionsFor(cd32), 240));
        return new { anyOf };
    }

    internal static (GameLongplayAction[] Inputs, string? Selection) ResolveActions(
        JsonElement declared, VerifiedAction[] menu, bool milestones,BeamOption[]? branches=null)
    {
        if (declared.GetArrayLength() > (milestones ? LongplayTrialPlan.MaxMilestoneActions : LongplayTrialPlan.MaxActions))
            throw Unusable();
        if (declared.EnumerateArray().Any(a => a.GetProperty("kind").GetString() == "sequence"))
        {
            if (declared.GetArrayLength() != 1 || declared[0].EnumerateObject().Count() != 2) throw Unusable();
            string? id = declared[0].GetProperty("control").GetString();
            var inputs = menu.FirstOrDefault(m => m.Id == id)?.Inputs ??
                (milestones ? branches?.FirstOrDefault(b => b.Id==id)?.Inputs : null);
            if (inputs == null || !LongplayTrialPlan.ValidActions(inputs,milestones)) throw Unusable();
            return (inputs.ToArray(),id);
        }
        return (declared.EnumerateArray().Select(a => new GameLongplayAction(
            a.GetProperty("kind").GetString() ?? "", a.GetProperty("control").GetString() ?? "", a.GetProperty("frames").GetInt32(),
            a.GetProperty("x").GetInt32(), a.GetProperty("y").GetInt32())).ToArray(),null);
    }
}
