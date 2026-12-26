namespace CopperScreen;

internal sealed record LongplayView(int Step, string Label);

internal sealed record LongplayContext(string Attempts, string Verify, LongplayView[] Views)
{
    internal const int MaxViews = 4;
    internal const int MaxAttempts = 1200;
    internal const int MaxVerify = 200;
    internal const int MaxLabel = 120;
    internal const int MaxImageBytes = 512 * 1024;
    internal static readonly LongplayContext Empty = new("", "", []);

    internal bool IsValid(int steps) =>
        Attempts != null && CopperScreenGameLongplay.ValidText(Attempts, MaxAttempts, true) &&
        Verify != null && CopperScreenGameLongplay.ValidText(Verify, MaxVerify, true) &&
        Views != null && Views.Length <= MaxViews &&
        Views.All(view => view != null && view.Step >= 0 && view.Step <= steps &&
            view.Label != null && CopperScreenGameLongplay.ValidText(view.Label, MaxLabel)) &&
        Views.Select(view => view.Step).Distinct().Count() == Views.Length;
}

internal sealed record LongplayContextImage(string Label, int Step, byte[] Png);

internal sealed partial class CopperScreenGameLongplay
{
    private readonly Dictionary<int, byte[]> _contextViews = [];
    private byte[]? _beforeMove;
    private bool _restoring;
    internal LongplayContext Context { get; private set; } = LongplayContext.Empty;
    // Privacy/verification decisions are session-local and never restored from a file.
    internal bool ShareContext { get; set; }
    internal bool VerificationConfirmed { get; set; }

    internal void UpdateContext(string attempts, string verify)
    {
        var next = Context with { Attempts = attempts, Verify = verify };
        if (!next.IsValid(_steps.Count)) throw new InvalidDataException("Review the longplay context text.");
        if (next.Verify != Context.Verify) VerificationConfirmed = false;
        Context = next;
    }

    internal void RememberView(string label)
    {
        var view = new LongplayView(_steps.Count, label);
        var views = Context.Views.Where(v => v.Step != view.Step).Append(view).TakeLast(LongplayContext.MaxViews).ToArray();
        var next = Context with { Views = views };
        if (!next.IsValid(_steps.Count)) throw new InvalidDataException("Review the view label.");
        _contextViews[view.Step] = ContextPreview();
        foreach (int obsolete in _contextViews.Keys.Except(views.Select(v => v.Step)).ToArray()) _contextViews.Remove(obsolete);
        Context = next;
    }

    internal void ClearViews()
    {
        _contextViews.Clear();
        Context = Context with { Views = [] };
    }

    internal IReadOnlyList<LongplayContextImage> GetContextImages()
    {
        if (!ShareContext) return [];
        var images = Context.Views.Where(v => _contextViews.ContainsKey(v.Step))
            .Select(v => new LongplayContextImage("Saved guest view: " + v.Label, v.Step, _contextViews[v.Step])).ToList();
        if (_beforeMove != null && _steps.Count > 0 && images.All(v => v.Step != _steps.Count - 1))
            images.Add(new("Immediately before the last move", _steps.Count - 1, _beforeMove));
        return images;
    }

    private byte[] ContextPreview() => ContextPreviewOf(_machine);

    private static byte[] ContextPreviewOf(CopperMod.Amiga.Lightweight.LightweightA500Machine machine)
    {
        using var buffer = new MemoryStream();
        CopperScreenPng.Encode(buffer, Picture(machine, 480, 300), 480, 300);
        if (buffer.Length > LongplayContext.MaxImageBytes) throw new InvalidDataException("The saved guest view is too large.");
        return buffer.ToArray();
    }

    private void RestoreContextView()
    {
        if (Context.Views.Any(v => v.Step == _steps.Count)) _contextViews[_steps.Count] = ContextPreview();
    }
}
