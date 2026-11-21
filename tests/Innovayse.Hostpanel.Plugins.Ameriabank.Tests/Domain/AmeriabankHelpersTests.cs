using System.Globalization;
using Hostpanel.Sdk.Plugins.Payment;
using Innovayse.Hostpanel.Plugins.Ameriabank.Domain;

namespace Innovayse.Hostpanel.Plugins.Ameriabank.Tests.Domain;

/// <summary>Tests for the small pure helpers: order ids, amounts, currencies and languages.</summary>
public class AmeriabankHelpersTests
{
    /// <summary>
    /// The host's order number joins the invoice id and the ten digit second into one number, in order.
    /// </summary>
    /// <param name="orderNumber">The host's order number.</param>
    /// <param name="expected">The numeric order id.</param>
    [Theory]
    [InlineData("INV7-1755850000", 71755850000L)]
    [InlineData("INV12345-1755850001", 123451755850001L)]
    [InlineData("INV99999999-1755850001", 999999991755850001L)]
    [InlineData("INV1-0000000001", 10000000001L)]
    public void OrderIds_JoinTheInvoiceIdAndTheSecond(string orderNumber, long expected)
    {
        Assert.Equal(expected, AmeriabankOrderIds.FromOrderNumber(orderNumber));
    }

    /// <summary>The same invoice on two attempts, and two invoices in one second, get different ids.</summary>
    [Fact]
    public void OrderIds_DifferPerAttemptAndPerInvoice()
    {
        var first = AmeriabankOrderIds.FromOrderNumber("INV7-1755850000");
        var secondAttempt = AmeriabankOrderIds.FromOrderNumber("INV7-1755850060");
        var otherInvoice = AmeriabankOrderIds.FromOrderNumber("INV8-1755850000");

        Assert.Equal(3, new HashSet<long> { first, secondAttempt, otherInvoice }.Count);
    }

    /// <summary>
    /// Every distinct (invoice, second) pair of the host's format maps to its own id. The grid mixes invoice ids that
    /// are prefixes of each other (1, 10, 100) with seconds that start with zeros or nines, which is where a join of
    /// numbers without a fixed width would collide.
    /// </summary>
    [Fact]
    public void OrderIds_AreDistinctForDistinctInputsOfTheHostFormat()
    {
        var invoices = new[] { 1, 2, 7, 10, 11, 12, 100, 101, 1000, 12345, 99999999 };
        var seconds = new[] { 0L, 1L, 10L, 1755850000L, 1755850001L, 2000000000L, 9999999999L };
        var seen = new Dictionary<long, string>();

        foreach (var invoice in invoices)
        {
            foreach (var second in seconds)
            {
                var orderNumber = $"INV{invoice}-{second:D10}";
                var id = AmeriabankOrderIds.FromOrderNumber(orderNumber);

                Assert.True(
                    seen.TryAdd(id, orderNumber),
                    $"{orderNumber} and {seen.GetValueOrDefault(id)} share the id {id}.");
            }
        }

        Assert.Equal(invoices.Length * seconds.Length, seen.Count);
    }

    /// <summary>
    /// Anything outside the host's format is refused: a different prefix or separator, an invoice id with a leading
    /// zero or beyond eight digits, a second that is not ten digits, stray characters, and numbers a digit filter
    /// would have squeezed into the same id as a valid one.
    /// </summary>
    /// <param name="orderNumber">The unusable order number.</param>
    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("ABC")]
    [InlineData("42")]
    [InlineData("000")]
    [InlineData("1234567890123456789")]
    [InlineData("inv7-1755850000")]
    [InlineData("ORD7-1755850000")]
    [InlineData("INV-1755850000")]
    [InlineData("INV7_1755850000")]
    [InlineData("INV7-175585000")]
    [InlineData("INV7-17558500000")]
    [InlineData("INV007-1755850000")]
    [InlineData("INV0-1755850000")]
    [InlineData("INV123456789-1755850000")]
    [InlineData("INV7-1755850000 ")]
    [InlineData(" INV7-1755850000")]
    [InlineData("INV7-175585000a")]
    [InlineData("INV7a-1755850000")]
    [InlineData("INV7-17558-50000")]
    [InlineData("INV7/1755850000")]
    [InlineData("INV+7-1755850000")]
    public void OrderIds_RefuseOtherFormats(string orderNumber)
    {
        Assert.ThrowsAny<ArgumentException>(() => AmeriabankOrderIds.FromOrderNumber(orderNumber));
    }

    /// <summary>The refusal does not repeat the order number it was given.</summary>
    [Fact]
    public void OrderIds_RefusalDoesNotEchoTheInput()
    {
        var error = Assert.Throws<ArgumentException>(() => AmeriabankOrderIds.FromOrderNumber("not-an-order-4711"));

        Assert.DoesNotContain("4711", error.Message);
    }

    /// <summary>Only an absolute https address without embedded credentials is a usable return address.</summary>
    /// <param name="url">The return address.</param>
    /// <param name="expected">Whether it is allowed.</param>
    [Theory]
    [InlineData("https://portal.example/result?invoice=7", true)]
    [InlineData("http://portal.example/result", false)]
    [InlineData("//portal.example/result", false)]
    [InlineData("/result", false)]
    [InlineData("portal.example/result", false)]
    [InlineData("javascript:alert(1)", false)]
    [InlineData("ftp://portal.example/result", false)]
    [InlineData("https://user:pass@portal.example/result", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void ReturnUrl_AllowsOnlyAbsoluteHttps(string? url, bool expected)
    {
        Assert.Equal(expected, AmeriabankReturnUrl.IsAllowed(url));
    }

    /// <summary>Minor units convert to major units and back without loss.</summary>
    [Fact]
    public void Amounts_RoundTripBetweenMinorAndMajor()
    {
        Assert.Equal(1200.00m, AmeriabankAmounts.ToMajor(120000, "051"));
        Assert.Equal(0.05m, AmeriabankAmounts.ToMajor(5, "051"));
        Assert.Equal(120000L, AmeriabankAmounts.ToMinor(1200.00m, "051"));
    }

    /// <summary>
    /// A gateway amount with more decimals than the currency has, or too large for a long, is unknown and never rounded.
    /// </summary>
    /// <param name="major">The amount in major units.</param>
    [Theory]
    [InlineData("10.505")]
    [InlineData("0.001")]
    [InlineData("99999999999999999999")]
    [InlineData("-79228162514264337593543950335")]
    public void ToMinor_ReturnsNullWhenTheAmountIsNotExactToTheMinorUnit(string major)
    {
        var amount = decimal.Parse(major, CultureInfo.InvariantCulture);

        Assert.Null(AmeriabankAmounts.ToMinor(amount, "051"));
    }

    /// <summary>Numeric and alphabetic codes both normalise to the numeric one; anything else is unsupported.</summary>
    /// <param name="input">The code as configured or as the bank wrote it.</param>
    /// <param name="expected">The numeric code, or null when unsupported.</param>
    [Theory]
    [InlineData("051", "051")]
    [InlineData("51", "051")]
    [InlineData("amd", "051")]
    [InlineData("USD", "840")]
    [InlineData("978", "978")]
    [InlineData("RUB", "643")]
    [InlineData("392", null)]
    [InlineData("JPY", null)]
    [InlineData("", null)]
    [InlineData(null, null)]
    public void Currencies_NormaliseToTheNumericCode(string? input, string? expected)
    {
        Assert.Equal(expected, AmeriabankCurrencies.ToNumeric(input));
    }

    /// <summary>
    /// Every currency the plugin charges in is known to the SDK by its numeric code, with the two minor unit digits the
    /// amounts of this plugin rely on.
    /// </summary>
    [Fact]
    public void Currencies_EverySupportedCodeIsKnownToTheSdk()
    {
        var numerics = Enumerable.Range(0, 1000)
            .Select(n => AmeriabankCurrencies.ToNumeric(n.ToString("000", CultureInfo.InvariantCulture)))
            .OfType<string>()
            .ToList();

        Assert.Equal(["051", "643", "840", "978"], numerics.Order(StringComparer.Ordinal));
        Assert.All(numerics, n => Assert.Equal(2, PluginMoney.GetMinorUnitDigits(n)));
    }

    /// <summary>Armenian is <c>am</c> on the page, and a language the page lacks falls back to English.</summary>
    /// <param name="input">The host's language.</param>
    /// <param name="expected">The page language.</param>
    [Theory]
    [InlineData("hy", "am")]
    [InlineData("HY", "am")]
    [InlineData("am", "am")]
    [InlineData("ru", "ru")]
    [InlineData("en", "en")]
    [InlineData("de", "en")]
    [InlineData(null, "am")]
    [InlineData(" ", "am")]
    public void Languages_MapToThePageLanguage(string? input, string expected)
    {
        Assert.Equal(expected, AmeriabankLanguages.ToPageLanguage(input));
    }
}
