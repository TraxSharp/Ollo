namespace Ollo.Live.Agenda;

/// <summary>The kinds of <see cref="AgendaItem"/>, and the statuses they start with.</summary>
public static class AgendaKinds
{
    public const string Question = "question";
    public const string Brief = "brief";
    public const string Action = "action";
    public const string Decision = "decision";
    public const string Section = "section";
    public const string Recall = "recall";
    public const string Reversal = "reversal";

    /// <summary>An issue or pull request named in the meeting, with what the context sources know of it (Context/).</summary>
    public const string Context = "context";

    public const string Open = "Open";
    public const string Pending = "Pending";
    public const string Found = "Found";
    public const string Reverses = "Reverses";
    public const string Done = "Done";
    public const string Answered = "Answered";
    public const string Dropped = "Dropped";

    /// <summary>context: the sources are being asked.</summary>
    public const string Looking = "Looking";

    /// <summary>context: no source knows it.</summary>
    public const string Missing = "Missing";

    /// <summary>context: not looked up, because the recording's project keeps its meetings on this Mac; only its past shows.</summary>
    public const string Local = "Local";

    /// <summary>context: recognised from what was said, not its number (<see cref="Ollo.Context.ContextByMeaning"/>); looked up once you confirm it.</summary>
    public const string Suggested = "Suggested";
}
