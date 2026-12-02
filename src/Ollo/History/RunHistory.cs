using Ollo.Trains.Health;
using Ollo.Trains.Notes;
using Trax.Effect.Provider.Parameter.Configuration;

namespace Ollo.History;

/// <summary>
/// What Trax keeps of each run in its history (the metadata table, which the console shows): the row itself, its train,
/// when it ran and how it ended, always; its input and output only for the trains named here, whose input and output
/// carry counts and model names, never a meeting's words. Every other train's input and output (transcript lines,
/// summaries, questions, search text, live lines) is not written at all. A train is left out unless it is listed,
/// so a new train keeps nothing until someone decides it is harmless.
/// </summary>
public static class RunHistory
{
    /// <summary>The trains whose input and output are kept, by the interface their runs are named after.</summary>
    /// <remarks>The live agenda's labels (keep or dismiss) carry a run id, a kind, a status and a yes or no.</remarks>
    public static readonly IReadOnlyList<string> Kept =
    [
        Name(typeof(IHealthTrain)),
        Name(typeof(IExportNotesTrain)),
        Name(typeof(Trains.Live.Label.ILabelLiveItemTrain)),
    ];

    /// <summary>Whether the run named <paramref name="trainName"/> (Trax's <c>Metadata.Name</c>) keeps its input and output.</summary>
    public static bool Keeps(string trainName) => Kept.Any(kept => trainName.Contains(kept, StringComparison.Ordinal));

    /// <summary>For <c>SaveTrainParameters</c>: save inputs and outputs only for <see cref="Kept"/>.</summary>
    public static void Configure(ParameterEffectConfiguration parameters)
    {
        parameters.ShouldSaveInputs = Keeps;
        parameters.ShouldSaveOutputs = Keeps;
    }

    private static string Name(Type train) => train.FullName ?? train.Name;
}
