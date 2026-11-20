namespace Innovayse.Hostpanel.Plugins.Ameriabank.Domain;

/// <summary>Input for charging a card binding without the payer (<c>MakeBindingPayment</c>).</summary>
/// <param name="CardHolderId">The <c>CardHolderID</c> the card was bound under.</param>
/// <param name="OrderId">Numeric merchant order id, one per charge attempt (see <see cref="AmeriabankOrderIds"/>).</param>
/// <param name="Amount">Amount in major units.</param>
/// <param name="Currency">ISO 4217 numeric currency code.</param>
/// <param name="BackUrl">Absolute address the payer would return to after authenticating; null when the host gave none.</param>
/// <param name="Description">Optional description, already sanitised.</param>
/// <param name="Opaque">Optional merchant data the bank hands back with the payment details.</param>
internal sealed record AmeriabankBindingRequest(
    string CardHolderId,
    long OrderId,
    decimal Amount,
    string Currency,
    string? BackUrl,
    string? Description,
    string? Opaque);
