namespace Ollo.Trains.Checks.FollowUp;

/// <summary>What today's meeting said about the item: <c>Done</c>, <c>Progressed</c>, <c>Blocked</c>, <c>NotMentioned</c> or <c>Unclear</c>.</summary>
public sealed record ItemFollowUp(string Status, double Confidence);
