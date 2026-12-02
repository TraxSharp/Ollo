using System.Globalization;

namespace Ollo.Live.Agenda;

/// <summary>Talk time from the live lines: how long each side's finished stretches of speech last. No model.</summary>
public static class TalkTime
{
    /// <summary>How long you talk, since the call side last spoke, before the quiet note.</summary>
    public static readonly TimeSpan Monologue = TimeSpan.FromMinutes(3);

    public static LiveTalk Of(IReadOnlyList<LiveLine> lines, bool notes)
    {
        double you = 0, call = 0, sinceCall = 0;
        foreach (var line in lines.OrderBy(l => l.Start))
        {
            var length = Math.Max(0, line.End - line.Start);
            if (string.Equals(line.Speaker, "You", StringComparison.Ordinal))
            {
                you += length;
                sinceCall += length;
            }
            else
            {
                call += length;
                sinceCall = 0;
            }
        }
        var total = you + call;
        var talk = new LiveTalk(Math.Round(you, 1, MidpointRounding.AwayFromZero), Math.Round(call, 1, MidpointRounding.AwayFromZero), total > 0 ? Math.Round(you / total, 3, MidpointRounding.AwayFromZero) : 0, total > 0 ? Math.Round(call / total, 3, MidpointRounding.AwayFromZero) : 0);
        if (!notes || sinceCall < Monologue.TotalSeconds)
            return talk;
        var minutes = (int)(sinceCall / 60);
        return talk with { Note = string.Create(CultureInfo.InvariantCulture, $"You've talked for {minutes} minutes without the call side speaking.") };
    }
}
