using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;

namespace Ollo.Tests.Fakes;

/// <summary>One category's logger for <see cref="LogLines"/>: writes the message, its state and any exception.</summary>
public sealed class LogLine(string category, ConcurrentQueue<string> lines) : ILogger
{
    public IDisposable? BeginScope<TState>(TState state)
        where TState : notnull => null;

    public bool IsEnabled(LogLevel logLevel) => true;

    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
    {
        lines.Enqueue($"{category} {logLevel}: {formatter(state, exception)} {state} {exception}");
    }
}
