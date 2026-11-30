namespace Ollo.Audio;

/// <summary>What one run of a command-line tool printed, and how it exited.</summary>
public sealed record ToolResult(int ExitCode, string Output, string Error);
