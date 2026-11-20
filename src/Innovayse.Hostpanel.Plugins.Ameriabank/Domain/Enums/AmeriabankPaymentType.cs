namespace Innovayse.Hostpanel.Plugins.Ameriabank.Domain.Enums;

/// <summary>The <c>PaymentType</c> of the binding operations (the bank's <c>PaymentsEnum</c>). See the assumptions in the README.</summary>
internal enum AmeriabankPaymentType
{
    /// <summary>No payment type named.</summary>
    None = 0,

    /// <summary>A payment made with a card binding.</summary>
    BindingMainRest = 6,
}
