namespace Ollo.Tests.Eval;

/// <summary>
/// One run of one of Ollo's trains in a scene, as <c>LiveChecks</c> would run it: <see cref="Run"/> runs the real train
/// in a scope of its own and answers what Ollo makes of it per question key (<c>Yes</c>/<c>No</c> past the train's bar,
/// or the option the train routed to).
/// </summary>
public sealed record EvalCheck(
    string Id,
    string Scene,
    IReadOnlyList<EvalLabel> Labels,
    Func<IServiceProvider, CancellationToken, Task<IReadOnlyDictionary<string, string>>> Run
)
{
    public int Questions => Labels.Count;
}
