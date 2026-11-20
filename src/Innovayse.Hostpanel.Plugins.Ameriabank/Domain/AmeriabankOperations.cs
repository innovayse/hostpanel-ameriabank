namespace Innovayse.Hostpanel.Plugins.Ameriabank.Domain;

/// <summary>
/// The names of the vPOS operations, as the bank spells them. Infrastructure builds the request addresses from them and
/// Application names an operation in a message or a log line through them, so neither layer repeats a literal.
/// </summary>
internal static class AmeriabankOperations
{
    /// <summary>Registers a payment and returns its <c>PaymentID</c>.</summary>
    public const string InitPayment = "InitPayment";

    /// <summary>Reads the current state of a payment.</summary>
    public const string GetPaymentDetails = "GetPaymentDetails";

    /// <summary>Refunds a captured payment, fully or partially.</summary>
    public const string RefundPayment = "RefundPayment";

    /// <summary>Reverses a payment that is not settled yet.</summary>
    public const string CancelPayment = "CancelPayment";

    /// <summary>Finds the payment registered under a merchant order id.</summary>
    public const string GetPaymentId = "GetPaymentId";

    /// <summary>Lists the card bindings of the merchant.</summary>
    public const string GetBindings = "GetBindings";

    /// <summary>Deactivates a card binding.</summary>
    public const string DeactivateBinding = "DeactivateBinding";

    /// <summary>Charges a card binding without the payer.</summary>
    public const string MakeBindingPayment = "MakeBindingPayment";
}
