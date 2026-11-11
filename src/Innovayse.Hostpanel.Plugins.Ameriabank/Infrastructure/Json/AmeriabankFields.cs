namespace Innovayse.Hostpanel.Plugins.Ameriabank.Infrastructure.Json;

/// <summary>
/// The member names of the vPOS JSON bodies, spelled exactly as the bank spells them (including its own casing, such
/// as <c>rrn</c> beside <c>PaymentID</c>). Reads ignore case, so a casing difference in an answer is harmless, but the
/// names sent in a request body are used as written here.
/// </summary>
internal static class AmeriabankFields
{
    /// <summary>Request: the merchant's <c>ClientID</c>.</summary>
    public const string ClientId = "ClientID";

    /// <summary>Request: the API user name.</summary>
    public const string Username = "Username";

    /// <summary>Request: the API password.</summary>
    public const string Password = "Password";

    /// <summary>Request: the numeric merchant order id.</summary>
    public const string OrderId = "OrderID";

    /// <summary>Request and answer: the amount in major units.</summary>
    public const string Amount = "Amount";

    /// <summary>Request and answer: the currency.</summary>
    public const string Currency = "Currency";

    /// <summary>Request: the address the payer returns to.</summary>
    public const string BackUrl = "BackURL";

    /// <summary>Request: the payment service type (one-stage or two-stage).</summary>
    public const string PaymentServiceType = "PaymentServiceType";

    /// <summary>Request: the optional description shown to the payer.</summary>
    public const string Description = "Description";

    /// <summary>Request: the optional merchant data the bank hands back with the payment details.</summary>
    public const string Opaque = "Opaque";

    /// <summary>Request: the gateway's payment id; the bank's help page lists no such member in the details answer.</summary>
    public const string PaymentId = "PaymentID";

    /// <summary>Answer: the outcome code of the operation.</summary>
    public const string ResponseCode = "ResponseCode";

    /// <summary>Answer: the numeric order status.</summary>
    public const string OrderStatus = "OrderStatus";

    /// <summary>Answer: the bank's payment state text, kept for diagnostics only.</summary>
    public const string PaymentState = "PaymentState";

    /// <summary>Answer: the authorised amount in major units.</summary>
    public const string ApprovedAmount = "ApprovedAmount";

    /// <summary>Answer: the captured amount in major units.</summary>
    public const string DepositedAmount = "DepositedAmount";

    /// <summary>Answer: the total already refunded in major units; read when the bank sends it.</summary>
    public const string RefundedAmount = "RefundedAmount";

    /// <summary>Answer: the retrieval reference number of the card transaction.</summary>
    public const string Rrn = "rrn";

    /// <summary>Answer: the issuer's approval code.</summary>
    public const string ApprovalCode = "ApprovalCode";
}
