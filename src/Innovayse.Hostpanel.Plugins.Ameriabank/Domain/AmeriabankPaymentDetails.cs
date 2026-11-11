namespace Innovayse.Hostpanel.Plugins.Ameriabank.Domain;

/// <summary>The parts of a <c>GetPaymentDetails</c> answer this plugin acts on.</summary>
/// <param name="ResponseCode">The text <c>ResponseCode</c>; "00" is approved.</param>
/// <param name="OrderStatus">The numeric <c>OrderStatus</c>, or <see langword="null"/> when the gateway sent none.</param>
/// <param name="PaymentState">The bank's <c>PaymentState</c> text, kept for diagnostics only.</param>
/// <param name="Amount">The registered amount, in major units.</param>
/// <param name="ApprovedAmount">The authorised amount, in major units.</param>
/// <param name="DepositedAmount">The captured amount, in major units.</param>
/// <param name="Currency">The currency exactly as the gateway wrote it (numeric or alphabetic).</param>
/// <param name="Rrn">The retrieval reference number of the card transaction.</param>
/// <param name="ApprovalCode">The issuer's approval code.</param>
/// <param name="RefundedAmount">
/// The total already refunded, in major units (<c>RefundedAmount</c>); <see langword="null"/> when the answer carries
/// none, which the refund rule reads as nothing refunded.
/// </param>
/// <param name="PaymentId">
/// The gateway's <c>PaymentID</c> the answer is about, or <see langword="null"/> when the answer carries none. A paid
/// status is held as pending when it names another payment than the one the host asked about.
/// </param>
internal sealed record AmeriabankPaymentDetails(
    string? ResponseCode,
    int? OrderStatus,
    string? PaymentState,
    decimal? Amount,
    decimal? ApprovedAmount,
    decimal? DepositedAmount,
    string? Currency,
    string? Rrn,
    string? ApprovalCode,
    decimal? RefundedAmount = null,
    string? PaymentId = null);
