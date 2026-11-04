namespace Innovayse.Hostpanel.Plugins.Ameriabank.Domain;

/// <summary>
/// Converts between the host's minor units (for AMD, luma) and the major-unit decimal the vPOS API
/// carries (<c>Amount: 10.50</c>). Every currency this plugin offers has two minor-unit digits.
/// </summary>
internal static class AmeriabankAmounts
{
    /// <summary>Minor units in one major unit of every supported currency.</summary>
    private const decimal MinorPerMajor = 100m;

    /// <summary>Converts minor units to the decimal the gateway expects.</summary>
    /// <param name="amountMinor">Amount in minor units.</param>
    /// <returns>The amount in major units with two decimals.</returns>
    public static decimal ToMajor(long amountMinor) => amountMinor / MinorPerMajor;

    /// <summary>Converts a gateway amount back to minor units, rounding half away from zero.</summary>
    /// <param name="amountMajor">Amount in major units.</param>
    /// <returns>The amount in minor units.</returns>
    public static long ToMinor(decimal amountMajor) =>
        (long)decimal.Round(amountMajor * MinorPerMajor, 0, MidpointRounding.AwayFromZero);
}
