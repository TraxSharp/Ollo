namespace Ollo.Audio;

/// <summary>Runs ffmpeg and sherpa-onnx. Behind an interface so the trains are tested without them.</summary>
public interface IToolRunner
{
    Task<ToolResult> Run(string file, IReadOnlyList<string> arguments, CancellationToken cancellationToken);
}
