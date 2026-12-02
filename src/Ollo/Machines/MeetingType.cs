using System.ComponentModel.DataAnnotations;

namespace Ollo.Machines;

/// <summary>
/// A kind of meeting (General, Standup, Interview, or one of yours), and the sections it adds to the summary. The key
/// stays when you rename the type, so meetings and projects keep pointing at it.
/// </summary>
public sealed record MeetingType
{
    [MaxLength(MeetingTypesMachine.LongestKey)]
    public string Key { get; init; } = "";

    [MaxLength(MeetingTypesMachine.LongestName)]
    public string Name { get; init; } = "";

    [MaxLength(MeetingTypesMachine.MostSections)]
    public TypeSection[] Sections { get; init; } = [];
}
