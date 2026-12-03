using Ollo.Catalog;
using Ollo.Summaries;

namespace Ollo.Mcp;

/// <summary>
/// One meeting's notes as an AI app reads them: corrected by the rules in Settings, and without the items you dismissed
/// in Review. <see cref="Notes"/> is null until the meeting is summarized. <see cref="References"/> are the issues and
/// pull requests it named, with the lines around each mention corrected too (empty for one summarized before them).
/// </summary>
public sealed record McpMeeting(TimelineMeeting Meeting, MeetingNotes? Notes, IReadOnlyList<McpAction> Actions, IReadOnlyList<MeetingReference> References);
