namespace Ollo.Tests.Eval;

/// <summary>
/// One labelled question of a check: the kind the report groups it under (<c>TagLive.Decision</c>, <c>FollowQuestion</c>…),
/// the key the train asks it under, and the gold answer (<c>Yes</c>/<c>No</c>, or an option's name). A null gold is asked
/// but not scored.
/// </summary>
public sealed record EvalLabel(string Kind, string Key, string? Gold);
