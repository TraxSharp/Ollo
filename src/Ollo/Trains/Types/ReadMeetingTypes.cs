using Ollo.Catalog;
using Ollo.Machines;
using Ollo.Summaries;
using Trax.Core.Junction;

namespace Ollo.Trains.Types;

/// <summary>The built-in meeting types, then yours.</summary>
public class ReadMeetingTypes(MeetingCatalog catalog) : Junction<MeetingTypesInput, MeetingTypesView>
{
    public override async Task<MeetingTypesView> Run(MeetingTypesInput input)
    {
        var custom = await catalog.MeetingTypes(CancellationToken).ConfigureAwait(false);
        return new MeetingTypesView
        {
            Types = [.. MeetingTypes.BuiltIn.Select(t => View(t, builtIn: true)), .. custom.Select(t => View(t, builtIn: false))],
        };
    }

    private static MeetingTypeView View(MeetingType t, bool builtIn) =>
        new() { Key = t.Key, Name = t.Name, BuiltIn = builtIn, Sections = t.Sections };
}
