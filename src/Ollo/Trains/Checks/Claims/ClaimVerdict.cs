namespace Ollo.Trains.Checks.Claims;

/// <summary>Whether the cited turns back the item up: <see cref="Maybe"/> when they do not clearly.</summary>
public sealed record ClaimVerdict(bool Maybe, double Probability);
