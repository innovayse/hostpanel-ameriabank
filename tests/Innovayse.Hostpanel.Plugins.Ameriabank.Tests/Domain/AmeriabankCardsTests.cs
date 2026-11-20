using Innovayse.Hostpanel.Plugins.Ameriabank.Domain;

namespace Innovayse.Hostpanel.Plugins.Ameriabank.Tests.Domain;

/// <summary>Tests for reading a card the bank reports into the values of a stored method.</summary>
public class AmeriabankCardsTests
{
    /// <summary>The last four digits of a masked number are kept; anything else is no label.</summary>
    /// <param name="cardPan">The number as the bank wrote it.</param>
    /// <param name="expected">The expected last four digits, or null.</param>
    [Theory]
    [InlineData("411111******1111", "1111")]
    [InlineData("4111111111119876", "9876")]
    [InlineData("12", null)]
    [InlineData("4111********ABCD", null)]
    [InlineData(null, null)]
    public void Last4_ReadsTheTrailingDigits(string? cardPan, string? expected)
    {
        Assert.Equal(expected, AmeriabankCards.Last4(cardPan));
    }

    /// <summary>A four digit expiry is month then year, a six digit one is year then month.</summary>
    /// <param name="expDate">The expiry as the bank wrote it.</param>
    /// <param name="month">The expected month.</param>
    /// <param name="year">The expected year.</param>
    [Theory]
    [InlineData("1230", 12, 2030)]
    [InlineData("203012", 12, 2030)]
    [InlineData("0127", 1, 2027)]
    public void Expiry_ReadsBothSpellings(string expDate, int month, int year)
    {
        Assert.Equal((month, year), AmeriabankCards.Expiry(expDate));
    }

    /// <summary>An expiry that is missing, not digits, the wrong length or an impossible month is reported as none.</summary>
    /// <param name="expDate">The expiry as the bank wrote it.</param>
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("12/30")]
    [InlineData("123")]
    [InlineData("1330")]
    [InlineData("0030")]
    public void Expiry_WhenNotUnderstood_IsNone(string? expDate)
    {
        Assert.Equal((0, 0), AmeriabankCards.Expiry(expDate));
    }

    /// <summary>A binding becomes the default stored method referenced by its card holder id.</summary>
    [Fact]
    public void ToSavedMethod_ReferencesTheCardHolderAndIsTheDefault()
    {
        var method = AmeriabankCards.ToSavedMethod("client-7", "411111******1111", "1230");

        Assert.Equal("client-7", method.MethodRef);
        Assert.Equal("1111", method.Last4);
        Assert.Equal(12, method.ExpiryMonth);
        Assert.Equal(2030, method.ExpiryYear);
        Assert.True(method.IsDefault);
        Assert.Null(method.Brand);
    }
}
