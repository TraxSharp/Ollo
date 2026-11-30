using Ollo.Audio;

namespace Ollo.Trains.Transcribe.Junctions;

internal static class Tool
{
    /// <summary>Fails the junction with the end of the tool's error output, which is where the reason is.</summary>
    public static void Check(ToolResult result, string name)
    {
        if (result.ExitCode != 0)
            throw new InvalidOperationException(
                string.Create(
                    System.Globalization.CultureInfo.InvariantCulture,
                    $"{name} exited {result.ExitCode}: {Tail(result.Error)}"
                )
            );
    }

    private static string Tail(string text) => text.Length <= 2000 ? text : text[^2000..];
}
