namespace Innovayse.Hostpanel.Plugins.Ameriabank.Domain;

/// <summary>
/// The rule for the address the bank sends the payer back to. The bank redirects the payer's browser to it after the
/// payment page, so an address that is not absolute https would send the payer, and the payment parameters in the
/// query, over plain text or to a place no browser can resolve. It is checked before anything is sent to the bank.
/// </summary>
internal static class AmeriabankReturnUrl
{
    /// <summary>Checks that an address is one the bank may send a payer back to.</summary>
    /// <param name="url">The return address the host passed in the payment instruction.</param>
    /// <returns><see langword="true"/> for an absolute https address with no embedded credentials; otherwise <see langword="false"/>.</returns>
    public static bool IsAllowed(string? url)
    {
        return Uri.TryCreate(url, UriKind.Absolute, out var uri)
            && uri.Scheme == Uri.UriSchemeHttps
            && uri.UserInfo.Length == 0;
    }
}
