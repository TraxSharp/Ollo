using System.Text.Json;
using Ollo.Audio;
using Ollo.Auth;
using Ollo.Trains.Transcribe;
using Trax.Core.Functional;
using Trax.Core.Junction;
using Trax.Effect.Attributes;
using Trax.Effect.Services.ServiceTrain;

namespace Ollo.Trains.Library;

public sealed record TranscriptLineView
{
    public required double Start { get; init; }

    public required double End { get; init; }

    /// <summary>"Speaker 1", "Speaker 2"…, numbered by first appearance.</summary>
    public required string Speaker { get; init; }

    public required string Text { get; init; }
}
