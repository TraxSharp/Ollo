namespace Ollo.Trains.Live.Tag;

/// <summary>How likely the last lines hold a decision, a task someone took on, and a question left open.</summary>
public sealed record LiveTags(double Decision, double Action, double Question);
