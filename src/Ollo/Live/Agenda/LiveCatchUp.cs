namespace Ollo.Live.Agenda;

/// <summary>"Catch me up": a recap of the stretch from <see cref="From"/> to <see cref="To"/> (seconds from Record).</summary>
public sealed record LiveCatchUp
{
    public required double From { get; init; }

    public required double To { get; init; }

    /// <summary>True until the recap is in.</summary>
    public required bool Pending { get; init; }

    /// <summary>The recap, a few short lines; null while pending, or when it failed.</summary>
    public string? Recap { get; init; }

    /// <summary>
    /// Why there is no recap yet or at all: <c>WAITING_FOR_MODEL</c> (a summary holds it, or it is away) while
    /// pending, <c>FAILED</c> or <c>NOTHING_SAID</c> once done.
    /// </summary>
    public string? Problem { get; init; }
}
