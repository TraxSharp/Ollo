namespace Ollo.Live.Agenda;

/// <summary>One check a live tick will run: its kind, what it is about (an item's id, a section's name), and how many questions it asks.</summary>
public sealed record PlannedAsk(AskKind Kind, string? Target, int Questions);
