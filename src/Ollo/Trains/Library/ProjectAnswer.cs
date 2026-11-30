using Ollo.Auth;
using Ollo.Machines;
using Ollo.Trains.Commands;
using Trax.Core.Functional;
using Trax.Effect.Attributes;
using Trax.Effect.Services.EffectJunction;
using Trax.Effect.Services.ServiceTrain;
using Trax.StateMachine.Persistence;

namespace Ollo.Trains.Library;

public sealed record ProjectAnswer
{
    /// <summary>The project's key, which meetings are filed under; null when refused before one existed.</summary>
    public string? Key { get; init; }

    public string? State { get; init; }

    /// <summary>Null when applied; otherwise <c>BAD_NAME</c>, <c>BAD_KEY</c> or the machine's code.</summary>
    public string? Problem { get; init; }

    public static ProjectAnswer From(string key, MeetingAnswer answer) =>
        new() { Key = key, State = answer.State, Problem = answer.Problem };
}
