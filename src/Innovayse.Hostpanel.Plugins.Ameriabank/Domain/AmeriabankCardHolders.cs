namespace Innovayse.Hostpanel.Plugins.Ameriabank.Domain;

/// <summary>
/// The <c>CardHolderID</c>: the merchant's own name for the person a card is bound to. The bank stores no customer
/// record, so the host's stable client reference is the id and creating a customer needs no call.
/// </summary>
internal static class AmeriabankCardHolders
{
    /// <summary>The longest <c>CardHolderID</c> accepted; the bank states no limit, so this is deliberately conservative.</summary>
    public const int MaxLength = 64;

    /// <summary>Derives the <c>CardHolderID</c> of a client.</summary>
    /// <param name="clientReference">The host's stable, opaque reference for the client.</param>
    /// <returns>The id the card is bound under; the same for the same reference.</returns>
    /// <exception cref="ArgumentException">The reference is blank, too long or holds anything but ASCII letters, digits, hyphen or underscore.</exception>
    public static string FromClientReference(string clientReference)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(clientReference);
        var id = clientReference.Trim();
        if (id.Length > MaxLength || !id.All(IsAllowed))
        {
            throw new ArgumentException(
                $"The client reference must be at most {MaxLength} ASCII letters, digits, hyphens or underscores.",
                nameof(clientReference));
        }

        return id;
    }

    /// <summary>Tells whether a character may appear in a <c>CardHolderID</c>.</summary>
    /// <param name="c">The character.</param>
    /// <returns><see langword="true"/> for an ASCII letter or digit, a hyphen or an underscore.</returns>
    private static bool IsAllowed(char c)
    {
        return char.IsAsciiLetterOrDigit(c) || c is '-' or '_';
    }
}
