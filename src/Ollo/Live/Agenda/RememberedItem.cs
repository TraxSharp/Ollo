namespace Ollo.Live.Agenda;

/// <summary>
/// A decision or action item from an earlier meeting of the project, for a recall card or a reversal check, with its
/// vector from the meeting's search index when there is one.
/// </summary>
public sealed record RememberedItem(string Kind, string Text, EarlierMeetingRef From, float[]? Vector);
