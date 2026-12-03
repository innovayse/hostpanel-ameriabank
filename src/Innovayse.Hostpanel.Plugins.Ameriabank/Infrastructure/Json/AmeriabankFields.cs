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

    /// <summary>Request: how long the payer has to pay, in seconds.</summary>
    public const string Timeout = "Timeout";

    /// <summary>Request: the optional description shown to the payer.</summary>
    public const string Description = "Description";

    /// <summary>Request: the optional merchant data the bank hands back with the payment details.</summary>
    public const string Opaque = "Opaque";

    /// <summary>Request and the <c>InitPayment</c> answer: the gateway's payment id.</summary>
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

    /// <summary>Request and answer: the merchant's id for the card holder a card is bound under.</summary>
    public const string CardHolderId = "CardHolderID";

    /// <summary>Request: the payment type of a binding operation.</summary>
    public const string PaymentType = "PaymentType";

    /// <summary>Answer: the masked card number.</summary>
    public const string CardNumber = "CardNumber";

    /// <summary>Answer: the card expiry.</summary>
    public const string ExpDate = "ExpDate";

    /// <summary>Answer: the bank's id of a card binding.</summary>
    public const string BindingId = "BindingID";

    /// <summary>Answer of <c>MakeBindingPayment</c>: the address of a 3-D Secure step, when the bank asks for one.</summary>
    public const string AcsUrl = "AcsUrl";

    /// <summary>Answer of <c>GetBindings</c>: the list of bindings, spelled as the bank spells it.</summary>
    public const string CardBindings = "CardBindingFileds";

    /// <summary>Answer of <c>GetBindings</c>: the masked card number of a binding.</summary>
    public const string CardPan = "CardPan";

    /// <summary>Answer of <c>GetBindings</c>: whether a binding is active, spelled as the bank spells it.</summary>
    public const string IsActive = "IsAvtive";
}
