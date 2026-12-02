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

    public const string Open = "Open";
    public const string Pending = "Pending";
    public const string Found = "Found";
    public const string Reverses = "Reverses";
    public const string Done = "Done";
    public const string Answered = "Answered";
    public const string Dropped = "Dropped";
}
