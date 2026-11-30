using Ollo.Audio;
using Ollo.Catalog;
using Ollo.Summaries;
using Trax.Core.Junction;

namespace Ollo.Trains.Corrections;

/// <summary>The rules, and the summaries' suggestions that no rule covers yet and you have not dismissed.</summary>
public class ReadCorrections(MeetingCatalog catalog, MeetingPaths paths) : Junction<CorrectionsInput, CorrectionsView>
{
    private const int Most = 30;

    public override async Task<CorrectionsView> Run(CorrectionsInput input)
    {
        var corrections = await catalog.Corrections(CancellationToken).ConfigureAwait(false);
        var corrector = new Corrector(corrections.Rules);
        var dismissed = new HashSet<string>(corrections.Dismissed ?? [], StringComparer.OrdinalIgnoreCase);
        var suggestions = new List<SuggestionView>();
        foreach (var m in (await catalog.Timeline(CancellationToken).ConfigureAwait(false)).Meetings.Where(m => !string.Equals(m.State, "Discarded", StringComparison.Ordinal)))
        {
            if (suggestions.Count >= Most)
                break;
            var summary = await Stored.Read(paths.Summary(m.Sha256), CancellationToken).ConfigureAwait(false);
            foreach (var s in summary?.Suggestions ?? [])
                if (!dismissed.Contains(s.Heard) && string.Equals(corrector.Fix(s.Heard), s.Heard, StringComparison.Ordinal)
                    && !suggestions.Exists(x => string.Equals(x.Heard, s.Heard, StringComparison.OrdinalIgnoreCase)))
                    suggestions.Add(new SuggestionView { Heard = s.Heard, Meant = s.Meant, Line = s.Line, Sha256 = m.Sha256, Title = m.Title ?? Path.GetFileNameWithoutExtension(m.FileName) });
        }
        return new CorrectionsView { Rules = corrector.Rules, Suggestions = suggestions.Take(Most).ToList(), Dismissed = [.. corrections.Dismissed ?? []] };
    }
}
