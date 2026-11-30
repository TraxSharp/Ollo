using Ollo.Auth;
using Ollo.Machines;
using Ollo.Trains.Commands;
using Trax.Core.Functional;
using Trax.Effect.Attributes;
using Trax.Effect.Services.EffectJunction;
using Trax.Effect.Services.ServiceTrain;
using Trax.StateMachine.Persistence;

namespace Ollo.Trains.Library;

public sealed record ArchiveProjectInput
{
    public required string Key { get; init; }

    public required bool Archived { get; init; }
}
