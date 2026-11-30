using Ollo.Catalog;
using Trax.Core.Junction;

namespace Ollo.Trains.Corrections;

public class ReadCorrections(MeetingCatalog catalog) : Junction<CorrectionsInput, CorrectionsView>
{
    public override async Task<CorrectionsView> Run(CorrectionsInput input) =>
        new() { Rules = (await catalog.Corrector(CancellationToken).ConfigureAwait(false)).Rules };
}
