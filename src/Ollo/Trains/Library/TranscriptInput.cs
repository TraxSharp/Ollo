using System.Text.Json;
using Ollo.Audio;
using Ollo.Auth;
using Ollo.Trains.Transcribe;
using Trax.Core.Functional;
using Trax.Core.Junction;
using Trax.Effect.Attributes;
using Trax.Effect.Services.ServiceTrain;

namespace Ollo.Trains.Library;

public sealed record TranscriptInput
{
    public required string Sha256 { get; init; }
}
