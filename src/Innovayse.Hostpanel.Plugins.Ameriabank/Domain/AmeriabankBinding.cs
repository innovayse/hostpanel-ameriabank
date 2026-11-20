namespace Innovayse.Hostpanel.Plugins.Ameriabank.Domain;

/// <summary>One card binding the bank keeps for the merchant (<c>GetBindings</c>).</summary>
/// <param name="CardHolderId">The merchant's own <c>CardHolderID</c> the card was bound under.</param>
/// <param name="CardPan">The masked card number as the bank writes it; only its last four characters are used.</param>
/// <param name="ExpDate">The card's expiry as the bank writes it; see <see cref="AmeriabankCards"/>.</param>
/// <param name="IsActive">Whether the binding can still be charged.</param>
internal sealed record AmeriabankBinding(string CardHolderId, string? CardPan, string? ExpDate, bool IsActive);
