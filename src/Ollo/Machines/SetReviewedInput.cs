namespace Ollo.Machines;

/// <summary>
/// What <see cref="EntryTrigger.SetReviewed"/> carries: one of the summary's items, kept or dismissed, or with no
/// <see cref="Keep"/> to be reviewed again. It replaces any choice made before for the same item.
/// </summary>
public sealed record SetReviewedInput
{
    public string Kind { get; init; } = "";

    public string Text { get; init; } = "";

    public bool? Keep { get; init; }
}
