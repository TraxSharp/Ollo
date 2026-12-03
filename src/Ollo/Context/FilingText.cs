using System.Globalization;
using System.Text;

namespace Ollo.Context;

/// <summary>
/// How filed work reads wherever it goes: the item in plain words, who took it on, the meeting it came from (its title
/// and day, recorded with Ollo), and the lines it was said in, quoted. Never more of the transcript than those lines.
/// </summary>
public static class FilingText
{
    /// <summary>The longest default title: GitHub's own list cuts there or before.</summary>
    public const int MostTitle = 100;

    /// <summary>The most lines quoted, and the most of each.</summary>
    public const int MostQuotes = 4;

    public const int MostQuote = 500;

    private static readonly char[] Space = [' ', '\t', '\r', '\n', '\u00a0'];

    /// <summary>The title it is offered with: the task, or "Decided: …".</summary>
    public static string Title(string kind, string text)
    {
        var flat = Flat(text);
        return Cut(string.Equals(kind, WorkKinds.Decision, StringComparison.Ordinal) ? "Decided: " + flat : flat, MostTitle);
    }

    /// <summary>The day, as <c>2026-12-03</c>.</summary>
    public static string Day(DateTimeOffset date) => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    /// <summary>"From the meeting “Weekly sync” on 2026-12-03, recorded with Ollo."</summary>
    public static string From(WorkToFile work) => $"From the meeting “{Flat(work.Meeting)}” on {Day(work.Date)}, recorded with Ollo.";

    /// <summary>The whole text, for an issue or a comment: Markdown that reads as plain text, with the lines quoted.</summary>
    public static string Body(WorkToFile work) => Body(work, Quotes(work.Evidence));

    /// <summary>
    /// The text an option sends: the whole text when it takes quotes (<see cref="FilingOption.Quotes"/>), else only the
    /// item and its owner (the meeting goes beside it); within its <see cref="FilingOption.MaxLength"/>, the last quotes
    /// left out first, then cut.
    /// </summary>
    public static string Body(WorkToFile work, FilingOption option)
    {
        if (!option.Quotes)
            return Within(Item(work).ToString().TrimEnd(), option.MaxLength);
        var quotes = Quotes(work.Evidence);
        var text = Body(work, quotes);
        for (var n = quotes.Count - 1; option.MaxLength > 0 && text.Length > option.MaxLength && n >= 0; n--)
            text = Body(work, quotes.Take(n).ToList());
        return Within(text, option.MaxLength);
    }

    private static string Body(WorkToFile work, IReadOnlyList<string> quotes)
    {
        var text = Item(work);
        text.Append('\n').Append(From(work)).Append('\n');
        if (quotes.Count > 0)
        {
            text.Append("\nWhat was said:\n\n");
            foreach (var quote in quotes)
                text.Append("> ").Append(quote).Append('\n');
        }
        return text.ToString().TrimEnd();
    }

    /// <summary>"Decided: …", or "Action item: …" and its owner.</summary>
    private static StringBuilder Item(WorkToFile work)
    {
        var text = new StringBuilder();
        if (string.Equals(work.Kind, WorkKinds.Decision, StringComparison.Ordinal))
            text.Append("Decided: ").Append(Flat(work.Text)).Append('\n');
        else
        {
            text.Append("Action item: ").Append(Flat(work.Text)).Append('\n');
            if (!string.IsNullOrWhiteSpace(work.Owner))
                text.Append("Owner: ").Append(Flat(work.Owner)).Append('\n');
        }
        return text;
    }

    private static string Within(string text, int most) => most > 0 ? Cut(text, most) : text;

    /// <summary>The lines it was said in, each on one line and cut short, a few at most.</summary>
    public static IReadOnlyList<string> Quotes(IReadOnlyList<string> evidence) =>
        evidence.Select(Flat).Where(e => e.Length > 0).Take(MostQuotes).Select(e => Cut(e, MostQuote)).ToList();

    /// <summary>One line: runs of white space as one space.</summary>
    public static string Flat(string text) => string.Join(' ', text.Split(Space, StringSplitOptions.RemoveEmptyEntries));

    public static string Cut(string text, int most) => text.Length <= most ? text : text[..(most - 1)].TrimEnd() + "…";
}
