namespace Ollo.Trains.Live.Questions;

/// <summary>What the newest lines did with an open question: <c>Answered</c>, <c>Dropped</c> or <c>StillOpen</c>.</summary>
public sealed record QuestionFollowUp(string Fate, double Confidence);
