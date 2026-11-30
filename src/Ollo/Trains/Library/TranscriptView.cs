using System.Text.Json;
using Ollo.Audio;
using Ollo.Auth;
using Ollo.Trains.Transcribe;
using Trax.Core.Functional;
using Trax.Core.Junction;
using Trax.Effect.Attributes;
using Trax.Effect.Services.ServiceTrain;

namespace Ollo.Trains.Library;

public sealed record TranscriptView
{
    /// <summary>False until the meeting is transcribed (or for a hash with no transcript).</summary>
    public required bool Ready { get; init; }

    public required IReadOnlyList<TranscriptLineView> Lines { get; init; }
}
