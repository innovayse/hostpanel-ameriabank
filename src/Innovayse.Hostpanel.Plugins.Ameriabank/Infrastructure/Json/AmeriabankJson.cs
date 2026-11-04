using System.Globalization;
using System.Text.Json;

namespace Innovayse.Hostpanel.Plugins.Ameriabank.Infrastructure.Json;

/// <summary>
/// Lenient readers for the vPOS JSON bodies. The same field arrives as a number from one operation and as
/// text from another (<c>ResponseCode</c> is an integer on <c>InitPayment</c> and text elsewhere), and member
/// casing differs (<c>rrn</c> beside <c>PaymentID</c>), so every read accepts both.
/// </summary>
internal static class AmeriabankJson
{
    /// <summary>Finds a member of an object ignoring case.</summary>
    /// <param name="root">The element to search; anything that is not an object has no members.</param>
    /// <param name="name">The member name.</param>
    /// <param name="value">The member's value when found.</param>
    /// <returns><see langword="true"/> when the member exists.</returns>
    public static bool TryFind(JsonElement root, string name, out JsonElement value)
    {
        if (root.ValueKind == JsonValueKind.Object)
        {
            foreach (var property in root.EnumerateObject())
            {
                if (string.Equals(property.Name, name, StringComparison.OrdinalIgnoreCase))
                {
                    value = property.Value;
                    return true;
                }
            }
        }

        value = default;
        return false;
    }

    /// <summary>Reads a member as text, whether the gateway sent a string or a number.</summary>
    /// <param name="root">The object holding the member.</param>
    /// <param name="name">The member name.</param>
    /// <returns>The text, or <see langword="null"/> when absent, empty or of another JSON kind.</returns>
    public static string? GetString(JsonElement root, string name)
    {
        if (!TryFind(root, name, out var element))
        {
            return null;
        }

        var text = element.ValueKind switch
        {
            JsonValueKind.String => element.GetString(),
            JsonValueKind.Number => element.GetRawText(),
            _ => null,
        };
        return string.IsNullOrWhiteSpace(text) ? null : text;
    }

    /// <summary>Reads a member as an integer, whether the gateway sent a number or numeric text.</summary>
    /// <param name="root">The object holding the member.</param>
    /// <param name="name">The member name.</param>
    /// <returns>The integer, or <see langword="null"/> when absent or not an integer.</returns>
    public static int? GetInt(JsonElement root, string name)
    {
        return int.TryParse(GetString(root, name), NumberStyles.Integer, CultureInfo.InvariantCulture, out var value)
            ? value
            : null;
    }

    /// <summary>Reads a member as a decimal, whether the gateway sent a number or numeric text.</summary>
    /// <param name="root">The object holding the member.</param>
    /// <param name="name">The member name.</param>
    /// <returns>The decimal, or <see langword="null"/> when absent or not a number.</returns>
    public static decimal? GetDecimal(JsonElement root, string name)
    {
        return decimal.TryParse(GetString(root, name), NumberStyles.Number, CultureInfo.InvariantCulture, out var value)
            ? value
            : null;
    }
}
