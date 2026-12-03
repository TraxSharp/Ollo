namespace Ollo.Tests.Eval;

/// <summary>One live tick: its first round of checks (in <c>LivePlan.First</c>'s order) and its second (<c>LivePlan.Second</c>'s).</summary>
public sealed record EvalScene(string Id, string Type, IReadOnlyList<EvalCheck> First, IReadOnlyList<EvalCheck> Second);
