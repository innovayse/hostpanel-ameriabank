using Innovayse.Hostpanel.Plugins.Ameriabank.Domain;

namespace Innovayse.Hostpanel.Plugins.Ameriabank.Tests.Domain;

/// <summary>Tests for the payment timeout worked out from the invoice's due moment.</summary>
public class AmeriabankTimeoutsTests
{
    /// <summary>A fixed current moment.</summary>
    private static readonly DateTimeOffset Now = new(2026, 12, 3, 10, 0, 0, TimeSpan.Zero);

    /// <summary>An invoice with no deadline keeps the bank's default.</summary>
    [Fact]
    public void FromDueAt_WithoutADeadline_IsNull()
    {
        Assert.Null(AmeriabankTimeouts.FromDueAt(null, Now));
    }

    /// <summary>A deadline inside the limits is the time left in whole seconds.</summary>
    [Fact]
    public void FromDueAt_WithinTheLimits_IsTheTimeLeft()
    {
        Assert.Equal(300, AmeriabankTimeouts.FromDueAt(Now.AddMinutes(5), Now));
    }

    /// <summary>A far deadline is cut to the longest timeout.</summary>
    [Fact]
    public void FromDueAt_FarAway_IsCutToTheMaximum()
    {
        Assert.Equal(AmeriabankTimeouts.MaxSeconds, AmeriabankTimeouts.FromDueAt(Now.AddDays(14), Now));
    }

    /// <summary>A deadline that is past, or too close to give the payer time, keeps the bank's default.</summary>
    /// <param name="seconds">Seconds from now to the deadline.</param>
    [Theory]
    [InlineData(-3600)]
    [InlineData(0)]
    [InlineData(59)]
    public void FromDueAt_PastOrTooClose_IsNull(int seconds)
    {
        Assert.Null(AmeriabankTimeouts.FromDueAt(Now.AddSeconds(seconds), Now));
    }
}
