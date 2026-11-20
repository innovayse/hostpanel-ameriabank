using Innovayse.Hostpanel.Plugins.Ameriabank.Domain;

namespace Innovayse.Hostpanel.Plugins.Ameriabank.Tests.Domain;

/// <summary>Tests for the card holder id derived from the host's client reference.</summary>
public class AmeriabankCardHoldersTests
{
    /// <summary>A plain reference is the id, the same every time.</summary>
    [Fact]
    public void FromClientReference_ReturnsTheTrimmedReference()
    {
        Assert.Equal("client_7-a", AmeriabankCardHolders.FromClientReference(" client_7-a "));
        Assert.Equal(
            AmeriabankCardHolders.FromClientReference("client-7"), AmeriabankCardHolders.FromClientReference("client-7"));
    }

    /// <summary>A blank reference, one with other characters and one that is too long are refused.</summary>
    /// <param name="reference">The refused reference.</param>
    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("client 7")]
    [InlineData("client/7")]
    [InlineData("клиент")]
    public void FromClientReference_WithAnUnusableReference_Throws(string reference)
    {
        Assert.ThrowsAny<ArgumentException>(() => AmeriabankCardHolders.FromClientReference(reference));
    }

    /// <summary>The longest allowed reference passes and one character more is refused.</summary>
    [Fact]
    public void FromClientReference_EnforcesTheLengthLimit()
    {
        Assert.Equal(
            AmeriabankCardHolders.MaxLength,
            AmeriabankCardHolders.FromClientReference(new string('a', AmeriabankCardHolders.MaxLength)).Length);
        Assert.Throws<ArgumentException>(
            () => AmeriabankCardHolders.FromClientReference(new string('a', AmeriabankCardHolders.MaxLength + 1)));
    }
}
