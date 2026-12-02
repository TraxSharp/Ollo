namespace Ollo.Mcp;

/// <summary>One of a meeting's action items as an AI app reads it: who owns it (as you named them), and whether it is done.</summary>
public sealed record McpAction(string Owner, string Task, bool Mine, bool Done, bool Maybe);
