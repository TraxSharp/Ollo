using System.Globalization;

namespace Ollo.Summaries;

/// <summary>One speaker's turn as the model reads it, numbered so the notes can cite it: <c>#12 [3:04] Dana: words</c>.</summary>
public sealed record Turn(int Id, double Start, string Speaker, string Text)
{
    public string Line
    {
        get
        {
            var t = TimeSpan.FromSeconds(Math.Floor(Start));
            return string.Create(CultureInfo.InvariantCulture, $"#{Id} [{(int)t.TotalMinutes}:{t.Seconds:00}] {Speaker}: {Text}");
        }
    }
}
