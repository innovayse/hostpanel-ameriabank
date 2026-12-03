namespace Innovayse.Hostpanel.Plugins.Ameriabank.Domain;

/// <summary>Works out the <c>Timeout</c> of <c>InitPayment</c>: how long the payer has to pay on the bank's page.</summary>
internal static class AmeriabankTimeouts
{
    /// <summary>The longest timeout sent, in seconds (20 minutes); a longer wait is left to the bank's own default.</summary>
    public const int MaxSeconds = 1200;

    /// <summary>The shortest timeout sent, in seconds; an invoice closer to its due moment than this keeps the bank's default.</summary>
    public const int MinSeconds = 60;

    /// <summary>Matches the payment page to the time the invoice has left, so the page does not outlive the invoice.</summary>
    /// <param name="dueAt">When the invoice falls due; null when it has no deadline.</param>
    /// <param name="now">The current moment.</param>
    /// <returns>The time left in whole seconds, at most <see cref="MaxSeconds"/>; null when there is no deadline or less than <see cref="MinSeconds"/> is left.</returns>
    public static int? FromDueAt(DateTimeOffset? dueAt, DateTimeOffset now)
    {
        if (dueAt is null)
        {
            return null;
        }

        var left = (dueAt.Value - now).TotalSeconds;
        return left < MinSeconds ? null : (int)Math.Min(left, MaxSeconds);
    }
}
