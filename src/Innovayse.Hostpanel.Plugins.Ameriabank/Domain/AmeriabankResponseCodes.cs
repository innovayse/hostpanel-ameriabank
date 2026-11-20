namespace Innovayse.Hostpanel.Plugins.Ameriabank.Domain;

/// <summary>The response codes the vPOS API uses to say an operation succeeded.</summary>
internal static class AmeriabankResponseCodes
{
    /// <summary><c>InitPayment</c> answers an integer <c>ResponseCode</c>; 1 means the payment was registered.</summary>
    public const int InitPaymentSuccess = 1;

    /// <summary>Every other operation answers a text <c>ResponseCode</c>; "00" means approved.</summary>
    public const string OperationSuccess = "00";

    /// <summary>
    /// What <c>GetPaymentId</c> answers, with no <c>PaymentID</c>, for a merchant order id the bank has never seen. This
    /// value is an assumption (see the README); every other code on an answer without a payment is a refusal of the
    /// question, never a statement that the order does not exist.
    /// </summary>
    public const string OrderNotFound = "12";
}
