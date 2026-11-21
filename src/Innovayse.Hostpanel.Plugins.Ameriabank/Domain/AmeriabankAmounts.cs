using System.Globalization;
using Hostpanel.Sdk.Plugins.Payment;

namespace Innovayse.Hostpanel.Plugins.Ameriabank.Domain;

/// <summary>
/// Converts between the host's minor units (for AMD, luma) and the major-unit decimal the vPOS API carries
/// (<c>Amount: 10.50</c>). The digits of a currency's minor unit come from <see cref="PluginMoney"/>; only the bridge
/// to the gateway's decimal number lives here.
/// </summary>
internal static class AmeriabankAmounts
{
    /// <summary>Converts minor units to the decimal the gateway expects.</summary>
    /// <param name="amountMinor">Amount in minor units.</param>
    /// <param name="currency">The ISO 4217 numeric code of the currency, for example <c>051</c>.</param>
    /// <returns>The amount in major units, with the decimals of the currency.</returns>
    /// <exception cref="ArgumentException"><paramref name="currency"/> is not a currency the SDK knows.</exception>
    public static decimal ToMajor(long amountMinor, string currency)
    {
        return decimal.Parse(PluginMoney.ToDecimalText(amountMinor, currency), CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// Converts a gateway amount back to minor units without rounding: a rounded sum is not the sum the bank took.
    /// </summary>
    /// <param name="amountMajor">Amount in major units.</param>
    /// <param name="currency">The ISO 4217 numeric code of the currency, for example <c>051</c>.</param>
    /// <returns>
    /// The amount in minor units, or <see langword="null"/> when it has more decimals than the currency or does not fit
    /// a <see cref="long"/>.
    /// </returns>
    public static long? ToMinor(decimal amountMajor, string currency)
    {
        try
        {
            return PluginMoney.ToMinorUnits(amountMajor.ToString(CultureInfo.InvariantCulture), currency);
        }
        catch (Exception error) when (error is FormatException or OverflowException)
        {
            return null;
        }
    }
}
