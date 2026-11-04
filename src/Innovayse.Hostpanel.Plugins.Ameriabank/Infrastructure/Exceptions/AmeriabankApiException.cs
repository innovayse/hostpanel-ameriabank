using Innovayse.Hostpanel.Plugins.Ameriabank.Domain.Enums;

namespace Innovayse.Hostpanel.Plugins.Ameriabank.Infrastructure.Exceptions;

/// <summary>
/// Raised for every failure of a vPOS call: a refusal by the gateway, a transport problem or rejected
/// credentials. It is the only exception type <see cref="AmeriabankApiClient"/> throws, so callers catch one type.
/// The message names the operation and the code only; the gateway's own text is neither logged nor put in the exception.
/// </summary>
internal sealed class AmeriabankApiException : Exception
{
    /// <summary>Initializes the exception.</summary>
    /// <param name="kind">Why the call failed.</param>
    /// <param name="message">A message naming the operation and the failure, with no gateway text.</param>
    /// <param name="gatewayCode">The response code the gateway answered, for a <see cref="AmeriabankFailureKind.Gateway"/> failure.</param>
    /// <param name="innerException">The original transport or parsing exception, when there is one.</param>
    public AmeriabankApiException(
        AmeriabankFailureKind kind, string message, string? gatewayCode = null, Exception? innerException = null)
        : base(message, innerException)
    {
        Kind = kind;
        GatewayCode = gatewayCode;
    }

    /// <summary>Gets why the call failed.</summary>
    public AmeriabankFailureKind Kind { get; }

    /// <summary>Gets the response code the gateway answered, or <see langword="null"/> when it did not answer one.</summary>
    public string? GatewayCode { get; }
}
