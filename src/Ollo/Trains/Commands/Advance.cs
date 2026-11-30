using System.Text.Json;
using System.Text.Json.Nodes;
using Ollo.Machines;
using Trax.StateMachine;
using Trax.StateMachine.Persistence;

namespace Ollo.Trains.Commands;

/// <summary>Fires one trigger on a system-owned machine, as the system, and turns its answer into a <see cref="MeetingAnswer"/>.</summary>
internal static class Advance
{
    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web)
    {
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true,
    };

    public static Task<MeetingAnswer> Meeting(
        IMachineInstances instances,
        string sha256,
        MeetingTrigger trigger,
        JsonNode? input,
        CancellationToken cancellationToken
    ) => Fire<MeetingMachine>(instances, MeetingMachine.KeyFor(sha256), trigger.ToString(), input, cancellationToken);

    /// <summary>Serializes <paramref name="input"/> the way the machine reads it (camelCase).</summary>
    public static JsonNode? Input<T>(T input) => JsonSerializer.SerializeToNode(input, Web);

    public static async Task<MeetingAnswer> Fire<TMachine>(
        IMachineInstances instances,
        MachineKey key,
        string trigger,
        JsonNode? input,
        CancellationToken cancellationToken
    )
        where TMachine : IMachine =>
        await instances.Advance<TMachine>(key, trigger, input, cancellationToken).ConfigureAwait(false) switch
        {
            AdvanceOutcome.Advanced advanced => new() { State = advanced.Snapshot.State },
            AdvanceOutcome.Rejected rejected => MeetingAnswer.Refused(rejected.Reason.ToWire()),
            AdvanceOutcome.NotFound => MeetingAnswer.Refused(RefusalCode.NotFound.ToWire()),
            AdvanceOutcome.Conflict => MeetingAnswer.Refused(RefusalCode.Conflict.ToWire()),
            AdvanceOutcome.LoadError error => MeetingAnswer.Refused(error.Code.ToWire()),
            _ => MeetingAnswer.Refused(RefusalCode.InternalError.ToWire()),
        };
}
