using Innovayse.Hostpanel.Plugins.Ameriabank.Domain;

namespace Innovayse.Hostpanel.Plugins.Ameriabank.Tests.Domain;

/// <summary>Tests for the hosted payment page address, which needs no call to the bank.</summary>
public class AmeriabankPaymentPageTests
{
    /// <summary>The address is the base, the page path, the payment id and the language, escaped.</summary>
    [Fact]
    public void BuildUrl_ComposesTheAddressAndEscapesTheValues()
    {
        var url = AmeriabankPaymentPage.BuildUrl("https://bank.example/VPOS/", "id with space&x", "am");

        Assert.Equal("https://bank.example/VPOS/Payments/Pay?id=id%20with%20space%26x&lang=am", url);
    }
}
