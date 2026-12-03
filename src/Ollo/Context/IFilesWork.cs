namespace Ollo.Context;

/// <summary>
/// A source that can take work out of a meeting: an action item or a decision, filed where you pick, only when you
/// click Send. What it sends is written by <see cref="FilingText.Body(WorkToFile, FilingOption)"/> from the option's
/// flags (plain words, the lines quoted when it takes them, the meeting named), which the page shows before you send it.
/// </summary>
public interface IFilesWork
{
    /// <summary>The ways it takes this kind of work (<see cref="WorkKinds"/>); none when it takes none.</summary>
    Task<IReadOnlyList<FilingOption>> Offers(string kind, CancellationToken ct);

    /// <summary>Files <paramref name="work"/> as you; throws when the source refuses it.</summary>
    Task<FiledWork> File(WorkToFile work, CancellationToken ct);
}
