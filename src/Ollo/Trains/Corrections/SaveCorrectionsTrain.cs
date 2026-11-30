using Ollo.Auth;
using Ollo.Trains.Commands;
using Trax.Core.Functional;
using Trax.Effect.Attributes;
using Trax.Effect.Services.ServiceTrain;

namespace Ollo.Trains.Corrections;

/// <summary>Sets the correction rules; every transcript, summary and note reads with them from then on.</summary>
[TraxAuthorize(Roles = OlloRoles.User)]
[TraxMutation(GraphQLOperation.Run, Description = "Sets the corrections for words the transcripts get wrong")]
public class SaveCorrectionsTrain : ServiceTrain<SaveCorrectionsCommand, MeetingAnswer>, ISaveCorrectionsTrain
{
    protected override Task<Either<Exception, MeetingAnswer>> Junctions() => Chain<FireCorrections>().Resolve();
}
