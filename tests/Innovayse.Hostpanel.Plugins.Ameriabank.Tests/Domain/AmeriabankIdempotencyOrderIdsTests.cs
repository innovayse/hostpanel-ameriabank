using Innovayse.Hostpanel.Plugins.Ameriabank.Domain;

namespace Innovayse.Hostpanel.Plugins.Ameriabank.Tests.Domain;

/// <summary>Tests for the order id derived from a stored charge's idempotency key.</summary>
public class AmeriabankIdempotencyOrderIdsTests
{
    /// <summary>The same key always gives the same id, which is what lets the bank's order id act as the record of a charge.</summary>
    [Fact]
    public void FromIdempotencyKey_IsStablePerKey()
    {
        Assert.Equal(
            AmeriabankOrderIds.FromIdempotencyKey("charge-key-1"), AmeriabankOrderIds.FromIdempotencyKey("charge-key-1"));
    }

    /// <summary>Different keys give different ids, and every id is positive and within 18 digits plus one.</summary>
    [Fact]
    public void FromIdempotencyKey_DiffersPerKeyAndStaysInRange()
    {
        var ids = Enumerable.Range(0, 200).Select(i => AmeriabankOrderIds.FromIdempotencyKey($"charge-key-{i}")).ToList();

        Assert.Equal(ids.Count, ids.Distinct().Count());
        Assert.All(ids, id => Assert.InRange(id, 1L, 1_000_000_000_000_000_000L));
    }

    /// <summary>A blank key is refused.</summary>
    [Fact]
    public void FromIdempotencyKey_WithBlankKey_Throws()
    {
        Assert.Throws<ArgumentException>(() => AmeriabankOrderIds.FromIdempotencyKey(" "));
    }
}
