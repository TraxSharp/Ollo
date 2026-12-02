namespace Ollo.Live.Agenda;

/// <summary>One section of the meeting's type, and what was said for it so far.</summary>
public sealed record AgendaSection(string Name, IReadOnlyList<AgendaItem> Items);
