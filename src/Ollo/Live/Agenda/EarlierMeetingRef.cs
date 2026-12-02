namespace Ollo.Live.Agenda;

/// <summary>An earlier meeting of the project, to link to (<c>/?meeting=&lt;sha256&gt;</c>).</summary>
public sealed record EarlierMeetingRef(string Sha256, string Title, DateTimeOffset Date);
