using Innovayse.Hostpanel.Plugins.Ameriabank.Domain;

namespace Innovayse.Hostpanel.Plugins.Ameriabank.Application.Interfaces;

/// <summary>The calls this plugin makes to the Ameriabank vPOS. The application layer depends on this port, never on the HTTP client behind it.</summary>
internal interface IAmeriabankApi
{
    /// <summary>Registers a one-stage payment and returns the id the payer is sent to the payment page with.</summary>
    /// <param name="request">The payment to register; a card holder id in it asks the bank to bind the card.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The gateway's <c>PaymentID</c>.</returns>
    Task<string> InitPaymentAsync(AmeriabankInitRequest request, CancellationToken ct);

    /// <summary>Reads the current state of a payment.</summary>
    /// <param name="paymentId">The gateway's <c>PaymentID</c>.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>
    /// The parsed state. Business outcomes are not thrown here: the caller maps them. The one exception is an answer
    /// that names no order status and carries an error code, which is the bank refusing the question and throws.
    /// </returns>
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

    /// <summary>Finds the payment registered under a merchant order id.</summary>
    /// <param name="orderId">The numeric merchant order id.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The gateway's <c>PaymentID</c>, or <see langword="null"/> only when the bank answered that it does not know the order.</returns>
    Task<string?> FindPaymentIdAsync(long orderId, CancellationToken ct);

    /// <summary>Lists every card binding of the merchant.</summary>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The bindings, active and inactive.</returns>
    Task<IReadOnlyList<AmeriabankBinding>> GetBindingsAsync(CancellationToken ct);

    /// <summary>Deactivates the card binding of a card holder.</summary>
    /// <param name="cardHolderId">The <c>CardHolderID</c> the card was bound under.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>A task that completes when the bank deactivated the binding.</returns>
    Task DeactivateBindingAsync(string cardHolderId, CancellationToken ct);

    /// <summary>Charges a card binding without the payer.</summary>
    /// <param name="request">The binding, the order id and the amount.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>What the bank answered; the payment itself is read afterwards with <see cref="GetPaymentDetailsAsync"/>.</returns>
    Task<AmeriabankBindingAnswer> MakeBindingPaymentAsync(AmeriabankBindingRequest request, CancellationToken ct);
}
