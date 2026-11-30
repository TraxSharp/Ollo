using System.Text.Json;
using Ollo.Audio;
using Ollo.Auth;
using Ollo.Trains.Transcribe;
using Trax.Core.Functional;
using Trax.Core.Junction;
using Trax.Effect.Attributes;
using Trax.Effect.Services.ServiceTrain;

namespace Ollo.Trains.Library;

/// <summary>A meeting's transcript, line by line, read from the JSON Transcribe wrote.</summary>
[TraxAuthorize(Roles = OlloRoles.User)]
[TraxQuery(Namespace = "meetings", Description = "A meeting's speaker-labelled transcript")]
public class TranscriptTrain : ServiceTrain<TranscriptInput, TranscriptView>, ITranscriptTrain
{
    protected override Task<Either<Exception, TranscriptView>> Junctions() => Chain<ReadTranscript>().Resolve();
}
