using Innovayse.Hostpanel.Plugins.Ameriabank.Domain;

namespace Innovayse.Hostpanel.Plugins.Ameriabank.Infrastructure;

/// <summary>Addresses of the Ameriabank vPOS 3.x environments and the operations used by <see cref="AmeriabankApiClient"/>.</summary>
internal static class AmeriabankEndpoints
{
    /// <summary>Base address of the bank's test environment (it serves the API help page too).</summary>
    public const string TestBaseUrl = "https://servicestest.ameriabank.am/VPOS";

    /// <summary>Base address of the live environment.</summary>
    public const string LiveBaseUrl = "https://services.ameriabank.am/VPOS";

    /// <summary>The path every operation sits under, below the base address.</summary>
    private const string OperationPath = "api/VPOS/";

    /// <summary>Registers a payment and returns its <c>PaymentID</c>.</summary>
    public const string InitPayment = OperationPath + AmeriabankOperations.InitPayment;

    /// <summary>Reads the current state of a payment.</summary>
    public const string GetPaymentDetails = OperationPath + AmeriabankOperations.GetPaymentDetails;

    /// <summary>Refunds a captured payment, fully or partially.</summary>
    public const string RefundPayment = OperationPath + AmeriabankOperations.RefundPayment;

    /// <summary>Reverses (cancels) a payment that is not settled yet.</summary>
    public const string CancelPayment = OperationPath + AmeriabankOperations.CancelPayment;

    /// <summary>Finds the payment registered under a merchant order id.</summary>
    public const string GetPaymentId = OperationPath + AmeriabankOperations.GetPaymentId;

    /// <summary>Lists the card bindings of the merchant.</summary>
    public const string GetBindings = OperationPath + AmeriabankOperations.GetBindings;

    /// <summary>Deactivates a card binding.</summary>
    public const string DeactivateBinding = OperationPath + AmeriabankOperations.DeactivateBinding;

    /// <summary>Charges a card binding without the payer.</summary>
    public const string MakeBindingPayment = OperationPath + AmeriabankOperations.MakeBindingPayment;
}
