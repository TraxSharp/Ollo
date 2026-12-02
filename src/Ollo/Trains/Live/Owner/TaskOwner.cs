namespace Ollo.Trains.Live.Owner;

/// <summary>Who took the task on: <c>You</c>, <c>SomeoneElse</c> or <c>Unclear</c>.</summary>
public sealed record TaskOwner(string Owner, double Confidence);
