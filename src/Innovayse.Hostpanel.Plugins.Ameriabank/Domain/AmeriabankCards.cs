using System.Globalization;
using Hostpanel.Sdk.Plugins.StoredCredentials;

namespace Innovayse.Hostpanel.Plugins.Ameriabank.Domain;

/// <summary>Turns the card details the bank reports into the display values of a <see cref="SavedMethod"/>.</summary>
/// <remarks>
/// The bank documents <c>CardPan</c> and <c>ExpDate</c> as plain text with no stated format. A masked number is read for
/// its last four digits, and an expiry of four digits is read as <c>MMYY</c> and one of six as <c>YYYYMM</c>; anything
/// else is reported as no expiry rather than guessed. See the assumptions in the README.
/// </remarks>
internal static class AmeriabankCards
{
    /// <summary>The number of trailing digits shown for a card.</summary>
    private const int LastDigits = 4;

    /// <summary>The length of an expiry written as <c>MMYY</c>.</summary>
    private const int ShortExpiryLength = 4;

    /// <summary>The length of an expiry written as <c>YYYYMM</c>.</summary>
    private const int LongExpiryLength = 6;

    /// <summary>The length of the month and of a two digit year.</summary>
    private const int PartLength = 2;

    /// <summary>The length of a four digit year.</summary>
    private const int YearLength = 4;

    /// <summary>The century added to a two digit year.</summary>
    private const int CenturyBase = 2000;

    /// <summary>Reads the last four digits of a masked card number.</summary>
    /// <param name="cardPan">The masked number as the bank wrote it, or <see langword="null"/>.</param>
    /// <returns>The last four digits, or <see langword="null"/> when the number does not end in four digits.</returns>
    public static string? Last4(string? cardPan)
    {
        if (cardPan is null || cardPan.Length < LastDigits)
        {
            return null;
        }

        var tail = cardPan[^LastDigits..];
        return tail.All(char.IsAsciiDigit) ? tail : null;
    }

    /// <summary>Reads the expiry month and year.</summary>
    /// <param name="expDate">The expiry as the bank wrote it, or <see langword="null"/>.</param>
    /// <returns>The month (1 to 12) and the four digit year, or zeros when the expiry is missing or not understood.</returns>
    public static (int Month, int Year) Expiry(string? expDate)
    {
        if (expDate is null || !expDate.All(char.IsAsciiDigit))
        {
            return (0, 0);
        }

        int month;
        int year;
        switch (expDate.Length)
        {
            case ShortExpiryLength:
                month = int.Parse(expDate[..PartLength], CultureInfo.InvariantCulture);
                year = CenturyBase + int.Parse(expDate[PartLength..], CultureInfo.InvariantCulture);
                break;
            case LongExpiryLength:
                year = int.Parse(expDate[..YearLength], CultureInfo.InvariantCulture);
                month = int.Parse(expDate[YearLength..], CultureInfo.InvariantCulture);
                break;
            default:
                return (0, 0);
        }

        return month is >= 1 and <= 12 ? (month, year) : (0, 0);
    }

    /// <summary>Builds the stored method a card binding stands for.</summary>
    /// <param name="cardHolderId">The <c>CardHolderID</c>; it is also the method reference, because the bank charges a binding by it.</param>
    /// <param name="cardPan">The masked card number, or <see langword="null"/>.</param>
    /// <param name="expDate">The card expiry, or <see langword="null"/>.</param>
    /// <returns>The method, flagged as the default: the bank keeps one binding per card holder.</returns>
    public static SavedMethod ToSavedMethod(string cardHolderId, string? cardPan, string? expDate)
    {
        var (month, year) = Expiry(expDate);
        return new SavedMethod(cardHolderId, null, Last4(cardPan), month, year, true);
    }
}
