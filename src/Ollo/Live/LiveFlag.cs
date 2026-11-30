namespace Ollo.Live;

/// <summary>
/// A moment the decision model flagged in a live transcript: <c>decision</c>, <c>action</c> or <c>question</c>, where
/// (seconds from Record), the lines it read, and how sure it was. <see cref="Strong"/> ones the page notes at once;
/// the rest it offers.
/// </summary>
public sealed record LiveFlag(int Index, string Kind, double At, string Text, double Probability, bool Strong);
