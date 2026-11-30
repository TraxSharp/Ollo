using Ollo.Auth;
using Trax.Core.Functional;
using Trax.Effect.Attributes;
using Trax.Effect.Services.ServiceTrain;

namespace Ollo.Trains.Corrections;

/// <summary>The correction rules, for the page to show and change.</summary>
[TraxAuthorize(Roles = OlloRoles.User)]
[TraxQuery(Namespace = "app", Description = "The corrections for words the transcripts get wrong")]
public class CorrectionsTrain : ServiceTrain<CorrectionsInput, CorrectionsView>, ICorrectionsTrain
{
    protected override Task<Either<Exception, CorrectionsView>> Junctions() => Chain<ReadCorrections>().Resolve();
}
