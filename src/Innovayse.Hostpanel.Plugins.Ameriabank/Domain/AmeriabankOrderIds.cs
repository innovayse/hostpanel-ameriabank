using System.Buffers.Binary;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace Innovayse.Hostpanel.Plugins.Ameriabank.Domain;

/// <summary>
/// Turns the host's order number into the numeric <c>OrderID</c> the vPOS API requires.
/// </summary>
/// <remarks>
/// The host builds every order number in one fixed format, <c>INV&lt;invoiceId&gt;-&lt;seconds&gt;</c>: the literal
/// <c>INV</c>, the invoice id as a plain positive integer, a hyphen, and the Unix second the attempt started as
/// exactly ten digits (for example <c>INV7-1755850000</c>). <c>InitPayment</c> takes an integer, so the invoice id and
/// the ten digits are joined into one number: <c>INV7-1755850000</c> becomes <c>71755850000</c>.
/// <para>
/// Two distinct order numbers of this format always give two distinct ids. The invoice id never starts with zero, so
/// it can be read back as everything before the last ten digits, and the last ten digits are the attempt. That
/// guarantee only holds for this format, so any other text is refused rather than guessed at: a digit-filter over
/// free text would map <c>INV7-1755850000</c> and <c>7/1755850000</c> to one id and could bind a second payment
/// attempt to the first. The result needs a 64-bit <c>OrderID</c> on the bank's side; if the sandbox shows it is
/// 32-bit, this is the one place to change.
/// </para>
/// </remarks>
internal static class AmeriabankOrderIds
{
    /// <summary>The literal every host order number starts with.</summary>
    public const string Prefix = "INV";

    /// <summary>The character between the invoice id and the attempt second.</summary>
    public const char Separator = '-';

    /// <summary>The number of digits in the attempt second; fixed until the year 2286.</summary>
    public const int SecondsDigits = 10;

    /// <summary>The most digits an invoice id may have, so the joined number stays within 18 digits and fits a signed 64-bit integer.</summary>
    public const int MaxInvoiceDigits = 8;

    /// <summary>The modulus that keeps an id derived from an idempotency key within 18 digits, like the ids of <see cref="FromOrderNumber"/>.</summary>
    private const ulong IdempotencyModulus = 1_000_000_000_000_000_000;

    /// <summary>Derives the numeric order id.</summary>
    /// <param name="orderNumber">The host's order number, <c>INV&lt;invoiceId&gt;-&lt;ten digit second&gt;</c>.</param>
    /// <returns>A positive number: the invoice id followed by the ten digits.</returns>
    /// <exception cref="ArgumentException">The order number is not in the host's format.</exception>
    public static long FromOrderNumber(string orderNumber)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(orderNumber);

        // The message never repeats the order number: it is caller text and the format is the only thing to say.
        var refusal = new ArgumentException(
            $"The order number is not in the format {Prefix}<invoiceId>{Separator}<{SecondsDigits} digit second>, so it cannot be mapped to an Ameriabank OrderID.",
            nameof(orderNumber));

        if (!orderNumber.StartsWith(Prefix, StringComparison.Ordinal))
        {
            throw refusal;
        }

        var separatorAt = orderNumber.IndexOf(Separator, StringComparison.Ordinal);
        if (separatorAt < 0)
        {
            throw refusal;
        }

        var invoice = orderNumber[Prefix.Length..separatorAt];
        var seconds = orderNumber[(separatorAt + 1)..];
        var invoiceValid = invoice.Length is >= 1 and <= MaxInvoiceDigits
            && invoice.All(char.IsAsciiDigit)
            && invoice[0] != '0';
        var secondsValid = seconds.Length == SecondsDigits && seconds.All(char.IsAsciiDigit);
        if (!invoiceValid || !secondsValid)
        {
            throw refusal;
        }

        return long.Parse(invoice + seconds, NumberStyles.None, CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// Derives the numeric order id of a charge made with a stored card. The same key always gives the same id, so the
    /// bank's order id is the idempotency record: <c>GetPaymentId</c> answers whether the key ever charged.
    /// </summary>
    /// <remarks>
    /// The id is the first eight bytes of the SHA-256 of the key, reduced to 18 digits and moved above zero. Two keys
    /// sharing an id is possible in principle (about one in 10^18 per pair); the bank then refuses the second order as
    /// a duplicate, so it can never charge twice.
    /// </remarks>
    /// <param name="idempotencyKey">The host's idempotency key, opaque ASCII of at most 64 characters.</param>
    /// <returns>A positive number of at most 18 digits plus one.</returns>
    /// <exception cref="ArgumentException">The key is blank.</exception>
    public static long FromIdempotencyKey(string idempotencyKey)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(idempotencyKey);
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(idempotencyKey));
        return (long)(BinaryPrimitives.ReadUInt64BigEndian(hash) % IdempotencyModulus) + 1;
    }
}
