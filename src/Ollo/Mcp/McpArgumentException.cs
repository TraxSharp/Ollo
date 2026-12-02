namespace Ollo.Mcp;

/// <summary>A tool was called with an argument it can't use. The AI app gets the message as a tool error, to correct the call.</summary>
public sealed class McpArgumentException : Exception
{
    public McpArgumentException() { }

    public McpArgumentException(string message)
        : base(message) { }

    public McpArgumentException(string message, Exception inner)
        : base(message, inner) { }
}
