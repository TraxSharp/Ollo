namespace Ollo.Tests.Eval;

/// <summary>
/// One question's outcome in one run of the evaluation: the model's own answer (<see cref="Choice"/>, the confidence in
/// it, and for a yes/no the probability of yes), what Ollo made of it past the train's bar (<see cref="Routed"/>), and
/// the request it went out in (its batch, the questions in it, and how long it took).
/// </summary>
public sealed record EvalRecord
{
    public required string Model { get; init; }

    public required string Mode { get; init; }

    public required string Scene { get; init; }

    public required string Check { get; init; }

    public required string Kind { get; init; }

    public string? Gold { get; init; }

    /// <summary>The model's answer: Yes or No (a probability of yes at 0.5 or more), or an option; null when it gave none.</summary>
    public string? Choice { get; init; }

    /// <summary>How sure the model is of <see cref="Choice"/>: for a yes/no, the larger of p and 1 - p.</summary>
    public double? Confidence { get; init; }

    /// <summary>For a yes/no, the probability of yes.</summary>
    public double? Probability { get; init; }

    /// <summary>What the train made of it: Yes or No past its bar, or the option it routed to; null when it failed.</summary>
    public string? Routed { get; init; }

    public string? Error { get; init; }

    public required int Round { get; init; }

    public required int Batch { get; init; }

    public required int BatchQuestions { get; init; }

    public required double BatchMs { get; init; }
}
