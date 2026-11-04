using System.Globalization;

namespace Innovayse.Hostpanel.Plugins.Ameriabank.Domain;

/// <summary>
/// The currencies a vPOS terminal charges in and the mapping between their ISO 4217 numeric and
/// alphabetic codes. The host speaks numeric codes; the bank may answer either form.
/// </summary>
internal static class AmeriabankCurrencies
{
    /// <summary>The numeric code used when the administrator picked none: Armenian dram.</summary>
    public const string DefaultNumeric = "051";

    /// <summary>Numeric code to alphabetic code, for the supported currencies.</summary>
    private static readonly Dictionary<string, string> NumericToAlpha = new(StringComparer.Ordinal)
    {
        ["051"] = "AMD",
        ["840"] = "USD",
        ["978"] = "EUR",
        ["643"] = "RUB",
    };

    /// <summary>Normalises a currency given as numeric or alphabetic code to the numeric code.</summary>
    /// <param name="value">A code such as <c>051</c>, <c>51</c> or <c>AMD</c>.</param>
    /// <returns>The three-digit numeric code, or <see langword="null"/> when the currency is not supported.</returns>
    public static string? ToNumeric(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var trimmed = value.Trim();
        if (int.TryParse(trimmed, NumberStyles.None, CultureInfo.InvariantCulture, out var number))
        {
            var padded = number.ToString("000", CultureInfo.InvariantCulture);
            return NumericToAlpha.ContainsKey(padded) ? padded : null;
        }

        foreach (var pair in NumericToAlpha)
        {
            if (string.Equals(pair.Value, trimmed, StringComparison.OrdinalIgnoreCase))
            {
                return pair.Key;
            }
        }

        return null;
    }
}
