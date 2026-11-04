using Innovayse.Hostpanel.Plugins.Ameriabank.Domain;

namespace Innovayse.Hostpanel.Plugins.Ameriabank.Application.Interfaces;

/// <summary>The calls this plugin makes to the Ameriabank vPOS. The application layer depends on this port, never on the HTTP client behind it.</summary>
internal interface IAmeriabankApi
{
    /// <summary>Registers a one-stage payment and returns the id the payer is sent to the payment page with.</summary>
    /// <param name="request">The payment to register.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The gateway's <c>PaymentID</c>.</returns>
    Task<string> InitPaymentAsync(AmeriabankInitRequest request, CancellationToken ct);

    /// <summary>Builds the address of the hosted payment page for a registered payment.</summary>
    /// <param name="paymentId">The gateway's <c>PaymentID</c>.</param>
    /// <param name="language">The page language, one of <see cref="AmeriabankLanguages"/>.</param>
    /// <returns>The absolute address to redirect the payer to.</returns>
    string BuildPaymentPageUrl(string paymentId, string language);

    /// <summary>Reads the current state of a payment.</summary>
    /// <param name="paymentId">The gateway's <c>PaymentID</c>.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The parsed state. Business outcomes are not thrown here: the caller maps them.</returns>
    Task<AmeriabankPaymentDetails> GetPaymentDetailsAsync(string paymentId, CancellationToken ct);

    /// <summary>Refunds a captured payment, fully or partially.</summary>
    /// <param name="paymentId">The gateway's <c>PaymentID</c>.</param>
    /// <param name="amount">The amount to give back, in major units.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>A task that completes when the gateway accepted the refund.</returns>
    Task RefundPaymentAsync(string paymentId, decimal amount, CancellationToken ct);

    /// <summary>Reverses a payment that is not settled yet, releasing the whole amount.</summary>
    /// <param name="paymentId">The gateway's <c>PaymentID</c>.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>A task that completes when the gateway reversed the payment.</returns>
    Task CancelPaymentAsync(string paymentId, CancellationToken ct);
}
