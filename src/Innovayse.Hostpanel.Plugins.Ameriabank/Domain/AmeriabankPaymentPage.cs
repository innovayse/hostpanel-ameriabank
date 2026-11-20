namespace Innovayse.Hostpanel.Plugins.Ameriabank.Domain;

/// <summary>The address of the hosted payment page the payer is sent to. Building it needs no call to the bank.</summary>
internal static class AmeriabankPaymentPage
{
    /// <summary>The hosted payment page, below the environment's base address.</summary>
    private const string PagePath = "Payments/Pay";

    /// <summary>Builds the address of the hosted payment page for a registered payment.</summary>
    /// <param name="baseUrl">The environment base address including the <c>/VPOS</c> path; a trailing slash is ignored.</param>
    /// <param name="paymentId">The gateway's <c>PaymentID</c>.</param>
    /// <param name="language">The page language, one of <see cref="AmeriabankLanguages"/>.</param>
    /// <returns>The absolute address to redirect the payer to.</returns>
    public static string BuildUrl(string baseUrl, string paymentId, string language)
    {
        return $"{baseUrl.TrimEnd('/')}/{PagePath}?id={Uri.EscapeDataString(paymentId)}&lang={Uri.EscapeDataString(language)}";
    }
}
