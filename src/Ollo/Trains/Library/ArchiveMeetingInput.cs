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

public sealed record ArchiveMeetingInput
{
    public required string Sha256 { get; init; }

    /// <summary>True archives the meeting (off the timeline unless asked for), false restores it.</summary>
    public required bool Archived { get; init; }
}
