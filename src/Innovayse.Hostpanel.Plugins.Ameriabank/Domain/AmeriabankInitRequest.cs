namespace Innovayse.Hostpanel.Plugins.Ameriabank.Domain;

/// <summary>Input for registering a payment with the vPOS (<c>InitPayment</c>).</summary>
/// <param name="OrderId">Numeric merchant order id, unique per attempt (see <see cref="AmeriabankOrderIds"/>).</param>
/// <param name="Amount">Amount in major units, for example 1200.00.</param>
/// <param name="Currency">ISO 4217 numeric currency code.</param>
/// <param name="BackUrl">Absolute address the payer returns to.</param>
/// <param name="Description">Optional description, already sanitised.</param>
/// <param name="Opaque">Optional merchant data the bank hands back with the payment details.</param>
/// <param name="CardHolderId">
/// The <c>CardHolderID</c> to bind the payer's card under; null for a payment that does not save the card.
/// </param>
/// <param name="TimeoutSeconds">
/// How long the payer has to pay, in seconds (see <see cref="AmeriabankTimeouts"/>); null leaves the bank's default.
/// </param>
internal sealed record AmeriabankInitRequest(
    long OrderId,
    decimal Amount,
    string Currency,
    string BackUrl,
    string? Description,
    string? Opaque,
    string? CardHolderId = null,
    int? TimeoutSeconds = null);
