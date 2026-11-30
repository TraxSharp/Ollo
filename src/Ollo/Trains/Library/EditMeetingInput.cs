using Ollo.Audio;
using Ollo.Auth;
using Ollo.Catalog;
using Ollo.Machines;
using Ollo.Trains.Commands;
using Trax.Core.Functional;
using Trax.Effect.Attributes;
using Trax.Effect.Services.EffectJunction;
using Trax.Effect.Services.ServiceTrain;
using Trax.StateMachine.Persistence;

namespace Ollo.Trains.Library;

/// <summary>The whole filing form: every field is replaced, so a field left null is cleared.</summary>
public sealed record EditMeetingInput
{
    public required string Sha256 { get; init; }

    public string? Title { get; init; }

    public DateTimeOffset? RecordedAt { get; init; }

    public string? ProjectKey { get; init; }

    public IReadOnlyList<string>? Tags { get; init; }

    public string? Notes { get; init; }
}
