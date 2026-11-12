using Innovayse.Hostpanel.Plugins.Ameriabank.Application;
using Microsoft.Extensions.Logging;

namespace Innovayse.Hostpanel.Plugins.Ameriabank.Tests.Fixtures;

/// <summary>
/// Presents a <see cref="RecordingLogger"/> as the typed logger the gateway asks for, so its lines land in one list.
/// </summary>
internal sealed class TypedLogger : ILogger<AmeriabankPaymentGateway>
{
    /// <summary>The logger every call is forwarded to.</summary>
    private readonly RecordingLogger _inner;

    /// <summary>Initializes a new instance of the <see cref="TypedLogger"/> class.</summary>
    /// <param name="inner">The logger that keeps the lines.</param>
    public TypedLogger(RecordingLogger inner)
    {
        _inner = inner;
    }

    /// <inheritdoc/>
    public IDisposable? BeginScope<TState>(TState state)
        where TState : notnull
    {
        return _inner.BeginScope(state);
    }

    /// <inheritdoc/>
    public bool IsEnabled(LogLevel logLevel)
    {
        return _inner.IsEnabled(logLevel);
    }

    /// <inheritdoc/>
    public void Log<TState>(
        LogLevel logLevel,
        EventId eventId,
        TState state,
        Exception? exception,
        Func<TState, Exception?, string> formatter)
    {
        _inner.Log(logLevel, eventId, state, exception, formatter);
    }
}
