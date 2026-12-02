using System.ComponentModel.DataAnnotations;

namespace Ollo.Machines;

/// <summary>Your own meeting types. The built-in ones are in the code (<see cref="Summaries.MeetingTypes"/>), not here.</summary>
public sealed record MeetingTypesContext
{
    [MaxLength(MeetingTypesMachine.MostTypes)]
    public MeetingType[] Types { get; init; } = [];
}
