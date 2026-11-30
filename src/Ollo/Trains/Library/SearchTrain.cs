using Ollo.Auth;
using Trax.Core.Functional;
using Trax.Effect.Attributes;
using Trax.Effect.Services.ServiceTrain;

namespace Ollo.Trains.Library;

/// <summary>Searches every meeting's title, notes, summary, decisions, action items and transcript.</summary>
[TraxAuthorize(Roles = OlloRoles.User)]
[TraxQuery(Namespace = "meetings", Description = "Searches titles, notes, summaries and transcripts")]
public class SearchTrain : ServiceTrain<SearchInput, SearchView>, ISearchTrain
{
    protected override Task<Either<Exception, SearchView>> Junctions() => Chain<RunSearch>().Resolve();
}
