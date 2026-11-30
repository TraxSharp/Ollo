using System.Diagnostics;
using Microsoft.Extensions.Options;

namespace Ollo.Audio;

/// <summary>
/// Starts the tool with an argument list (never a shell string), with sherpa-onnx's libraries on the path, and kills
/// the whole process tree when the run is cancelled, so leaving <c>Transcribing</c> stops the CPU work too.
/// </summary>
public sealed class ProcessToolRunner(IOptions<OlloOptions> options) : IToolRunner
{
    public async Task<ToolResult> Run(
        string file,
        IReadOnlyList<string> arguments,
        CancellationToken cancellationToken
    )
    {
        var start = new ProcessStartInfo(file)
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        foreach (var argument in arguments)
            start.ArgumentList.Add(argument);
        start.Environment["LD_LIBRARY_PATH"] = Path.Combine(
            options.Value.SttRoot,
            options.Value.SherpaDir,
            "lib"
        );

        using var process =
            Process.Start(start)
            ?? throw new InvalidOperationException($"Could not start {file}.");
        var output = process.StandardOutput.ReadToEndAsync(cancellationToken);
        var error = process.StandardError.ReadToEndAsync(cancellationToken);
        try
        {
            await process.WaitForExitAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            process.Kill(entireProcessTree: true);
            throw;
        }
        return new ToolResult(
            process.ExitCode,
            await output.ConfigureAwait(false),
            await error.ConfigureAwait(false)
        );
    }
}
