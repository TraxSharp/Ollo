namespace Ollo.Live.Agenda;

/// <summary>An action item of an earlier meeting: whose (a speaker's name, or You), what, and whether it was ticked done.</summary>
public sealed record PastAction(string Owner, string Task, bool Done);
