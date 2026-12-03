using Ollo.Trains.Commands;
using Trax.Core.Functional;
using Trax.Effect.Services.ServiceTrain;

namespace Ollo.Trains.Filing;

/// <summary>
/// Records on the meeting's entry that one of its action items or decisions was filed out of it (an issue, a comment,
/// an idea…) and where, so it isn't filed there twice and the page links to it. Run by <c>POST /meetings/{sha256}/file</c>
/// once the source took it; not on the schema.
/// </summary>
public class RecordFiledTrain : ServiceTrain<RecordFiledCommand, MeetingAnswer>, IRecordFiledTrain
{
    protected override Task<Either<Exception, MeetingAnswer>> Junctions() => Chain<FireRecordFiled>().Resolve();
}
