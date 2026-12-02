using Ollo.Audio;
using Ollo.Catalog;
using Trax.Core.Junction;

namespace Ollo.Trains.Brief.Junctions;

/// <summary>Reads the project's last summarized meetings (<see cref="ProjectBrief"/>).</summary>
public class ReadBrief(MeetingCatalog catalog, MeetingPaths paths) : Junction<BriefInput, BriefView>
{
    public override Task<BriefView> Run(BriefInput input) => ProjectBrief.Read(catalog, paths, input.ProjectKey, CancellationToken);
}
