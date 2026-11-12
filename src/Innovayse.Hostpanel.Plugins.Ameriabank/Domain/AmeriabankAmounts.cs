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

    /// <summary>
    /// Converts a gateway amount back to minor units without rounding: a rounded sum is not the sum the bank took.
    /// </summary>
    /// <param name="amountMajor">Amount in major units.</param>
    /// <returns>
    /// The amount in minor units, or <see langword="null"/> when it has more than two decimals or does not fit a <see
    /// cref="long"/>.
    /// </returns>
    public static long? ToMinor(decimal amountMajor)
    {
        if (Math.Abs(amountMajor) > long.MaxValue / MinorPerMajor)
        {
            return null;
        }

        var minor = amountMajor * MinorPerMajor;
        return minor == decimal.Truncate(minor) ? (long)minor : null;
    }
}
