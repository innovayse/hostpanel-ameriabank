namespace Innovayse.Hostpanel.Plugins.Ameriabank.Infrastructure;

/// <summary>Addresses of the Ameriabank vPOS 3.x environments and the operations used by <see cref="AmeriabankApiClient"/>.</summary>
internal static class AmeriabankEndpoints
{
    /// <summary>Base address of the bank's test environment (it serves the API help page too).</summary>
    public const string TestBaseUrl = "https://servicestest.ameriabank.am/VPOS";

    /// <summary>Base address of the live environment.</summary>
    public const string LiveBaseUrl = "https://services.ameriabank.am/VPOS";

    /// <summary>Registers a payment and returns its <c>PaymentID</c>.</summary>
    public const string InitPayment = "api/VPOS/InitPayment";

    /// <summary>Reads the current state of a payment.</summary>
    public const string GetPaymentDetails = "api/VPOS/GetPaymentDetails";

    /// <summary>Refunds a captured payment, fully or partially.</summary>
    public const string RefundPayment = "api/VPOS/RefundPayment";

    /// <summary>Reverses (cancels) a payment that is not settled yet.</summary>
    public const string CancelPayment = "api/VPOS/CancelPayment";

    /// <summary>The hosted payment page the payer is redirected to, below the base address.</summary>
    public const string PaymentPage = "Payments/Pay";
}
