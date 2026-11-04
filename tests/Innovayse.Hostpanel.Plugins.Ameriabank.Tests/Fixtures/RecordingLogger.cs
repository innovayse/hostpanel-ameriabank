using Microsoft.Extensions.Logging;

namespace Innovayse.Hostpanel.Plugins.Ameriabank.Tests.Fixtures;

/// <summary>A logger that keeps every formatted line, so a test can assert what a log line does and does not carry.</summary>
public sealed class RecordingLogger : ILogger
{
    /// <summary>The formatted log lines, oldest first.</summary>
    private readonly List<string> _messages = [];

    /// <summary>Gets the formatted log lines written so far, oldest first.</summary>
    public IReadOnlyList<string> Messages => _messages;

    /// <inheritdoc/>
    public IDisposable? BeginScope<TState>(TState state)
        where TState : notnull
    {
        return null;
    }

    /// <inheritdoc/>
    public bool IsEnabled(LogLevel logLevel)
    {
        return true;
    }

    /// <inheritdoc/>
    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
    {
        _messages.Add(formatter(state, exception));
    }
}
