using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;

namespace Ollo.Tests.Fakes;

/// <summary>Every line the host logs, at every level, with its exception: for tests that a secret never shows up in them.</summary>
public sealed class LogLines : ILoggerProvider
{
    public ConcurrentQueue<string> Lines { get; } = new();

    public ILogger CreateLogger(string categoryName) => new LogLine(categoryName, Lines);

    public void Dispose()
    {
        // Nothing to let go of.
    }
}
