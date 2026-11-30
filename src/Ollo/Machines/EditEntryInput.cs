using System.ComponentModel.DataAnnotations;
using System.Text.Json.Nodes;
using Trax.StateMachine;
using Trax.StateMachine.Persistence;
using static Trax.StateMachine.Rules;

namespace Ollo.Machines;

/// <summary>An edit replaces every field the user files a meeting by, so the page sends the whole form.</summary>
public sealed record EditEntryInput
{
    public string? Title { get; init; }

    public string? RecordedAt { get; init; }

    public string? ProjectKey { get; init; }

    public string[] Tags { get; init; } = [];

    public string? Notes { get; init; }
}
