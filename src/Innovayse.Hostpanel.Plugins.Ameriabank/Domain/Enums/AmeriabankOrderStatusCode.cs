namespace Innovayse.Hostpanel.Plugins.Ameriabank.Domain.Enums;

/// <summary>
/// The <c>OrderStatus</c> values the vPOS <c>GetPaymentDetails</c> call answers with, as the bank's
/// integration guide describes them (the same numbering the Armenian card processing family uses).
/// Only <see cref="Deposited"/> means the money is taken. See the assumptions in the README.
/// </summary>
internal enum AmeriabankOrderStatusCode
{
    /// <summary>The order is registered and the payer has not paid yet.</summary>
    Registered = 0,

    /// <summary>The amount is held (pre-authorised) but not captured.</summary>
    PreAuthorized = 1,

    /// <summary>The amount is captured: the payment is complete.</summary>
    Deposited = 2,

    /// <summary>The hold was reversed before it was captured.</summary>
    Reversed = 3,

    /// <summary>A captured payment was refunded.</summary>
    Refunded = 4,

    /// <summary>The payer is in 3-D Secure authentication.</summary>
    AuthenticationInitiated = 5,

    /// <summary>The issuer declined the authorisation.</summary>
    Declined = 6,
}
