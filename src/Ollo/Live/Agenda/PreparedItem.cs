using Ollo.Context;

namespace Ollo.Live.Agenda;

/// <summary>Something waiting on you about the meeting's repositories, read at Record with its card, for the meeting so far.</summary>
internal sealed record PreparedItem(BriefItem Item, ContextCard? Card);
