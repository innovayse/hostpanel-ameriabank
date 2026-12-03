using System.Globalization;
using Hostpanel.Sdk.Plugins.Enums;
using Hostpanel.Sdk.Plugins.Payment;
using Innovayse.Hostpanel.Plugins.Ameriabank.Domain;
using Innovayse.Hostpanel.Plugins.Ameriabank.Domain.Enums;
using Microsoft.Extensions.Logging;

namespace Innovayse.Hostpanel.Plugins.Ameriabank.Application;

/// <summary>
/// Maps the payment details the bank reports to the status the host understands. Both the hosted page flow and a charge
/// of a stored card read a payment through it, so one rule decides what counts as paid.
/// </summary>
internal sealed class AmeriabankStatusMapper
{
    /// <summary>The reason logged when the answer states no currency this plugin charges in.</summary>
    private const string CurrencyUnknown = "the deposited currency is missing or unknown";

    /// <summary>
    /// The reason logged when the answer states no positive deposited or approved amount that is exact to the minor
    /// unit.
    /// </summary>
    private const string AmountNotPositive =
        "the deposited amount is missing, not positive or not exact to the minor unit";

    /// <summary>Structured logger for the payments that are held back.</summary>
    private readonly ILogger _logger;

    /// <summary>Initializes the mapper.</summary>
    /// <param name="logger">Structured logger for the payments that are held back.</param>
    public AmeriabankStatusMapper(ILogger logger)
    {
        _logger = logger;
    }

    /// <summary>
    /// Maps payment details to a status. A payment is paid only when the bank reports it deposited with response code
    /// "00"; a status that names no order, or one that is still open, is pending; an order the bank reversed is reversed; a
    /// refunded or declined one is declined.
    /// </summary>
    /// <param name="details">The payment details the bank answered.</param>
    /// <param name="paymentId">The payment id the host asked about.</param>
    /// <returns>The mapped status.</returns>
    public GatewayPaymentStatus Map(AmeriabankPaymentDetails details, string paymentId)
    {
        var orderStatus = details.OrderStatus?.ToString(CultureInfo.InvariantCulture) ?? "none";
        var raw = $"orderStatus:{orderStatus};responseCode:{details.ResponseCode ?? "none"}";

        if (details.OrderStatus is null)
        {
            // "00" with no status is a payment still being set up.
            return new GatewayPaymentStatus(GatewayPaymentState.Pending, null, raw);
        }

        switch ((AmeriabankOrderStatusCode)details.OrderStatus.Value)
        {
            case AmeriabankOrderStatusCode.Deposited
                when details.ResponseCode == AmeriabankResponseCodes.OperationSuccess:
                return MapPaidStatus(details, raw, paymentId);

            // Deposited but not "00" contradicts itself; never release goods on it.
            case AmeriabankOrderStatusCode.Deposited:
                _logger.LogWarning(
                    "Ameriabank payment {PaymentId} is deposited but the response code is {Code}; treated as pending",
                    paymentId,
                    details.ResponseCode);
                return new GatewayPaymentStatus(GatewayPaymentState.Pending, null, raw);

            // The bank took back an authorised payment: the SDK has a state for exactly that, so the host can reopen
            // the invoice if it had settled it.
            case AmeriabankOrderStatusCode.Reversed:
                return new GatewayPaymentStatus(GatewayPaymentState.Reversed, null, raw);

            // The SDK has no refunded state yet, and the refund went through the host, which has recorded it.
            case AmeriabankOrderStatusCode.Refunded:
            case AmeriabankOrderStatusCode.Declined:
                return new GatewayPaymentStatus(GatewayPaymentState.Declined, null, raw);

            default:
                return new GatewayPaymentStatus(GatewayPaymentState.Pending, null, raw);
        }
    }

    /// <summary>
    /// Maps a deposited payment with code "00" to paid, but only when the bank states what the host checks the payment
    /// against: a currency this plugin charges in and a positive amount that is exact to the minor unit. The host skips
    /// its amount and currency check for a value that is missing, so a gap here would settle an invoice for any sum.
    /// Anything less is pending with a warning, which credits nothing and keeps the payment open for an operator.
    /// A card the bank bound to a card holder is reported as the saved method of the payment.
    /// </summary>
    /// <param name="details">The payment details of a deposited payment.</param>
    /// <param name="raw">The raw status text to report.</param>
    /// <param name="paymentId">The payment id the host asked about.</param>
    /// <returns>The paid status, or a pending one when something the host must check is missing.</returns>
    private GatewayPaymentStatus MapPaidStatus(AmeriabankPaymentDetails details, string raw, string paymentId)
    {
        var currency = AmeriabankCurrencies.ToNumeric(details.Currency);
        if (currency is null)
        {
            return Hold(raw, paymentId, CurrencyUnknown);
        }

        var amountMinor = CapturedAmountMinor(details, currency);
        if (amountMinor is not > 0)
        {
            return Hold(raw, paymentId, AmountNotPositive);
        }

        var savedMethod = details.CardHolderId is not null && details.BindingId is not null
            ? AmeriabankCards.ToSavedMethod(details.CardHolderId, details.CardNumber, details.ExpDate)
            : null;
        return new GatewayPaymentStatus(
            GatewayPaymentState.Paid,
            details.Rrn ?? details.ApprovalCode ?? paymentId,
            raw,
            amountMinor,
            currency,
            savedMethod);
    }

    /// <summary>Answers pending for a deposited payment that cannot be reported as paid, and logs why.</summary>
    /// <param name="raw">The raw status text to report.</param>
    /// <param name="paymentId">The payment id the host asked about.</param>
    /// <param name="reason">The fixed reason, never text taken from the bank's answer.</param>
    /// <returns>The pending status.</returns>
    private GatewayPaymentStatus Hold(string raw, string paymentId, string reason)
    {
        _logger.LogWarning(
            "Ameriabank payment {PaymentId} is deposited but is held as pending: {Reason}", paymentId, reason);
        return new GatewayPaymentStatus(GatewayPaymentState.Pending, null, raw);
    }

    /// <summary>
    /// Picks the amount the bank says it took, in minor units: the deposited amount, else the approved one. The host
    /// refuses a paid status whose amount differs from the invoice.
    /// </summary>
    /// <param name="details">The payment details.</param>
    /// <param name="currency">The ISO 4217 numeric code of the currency the bank charged in.</param>
    /// <returns>
    /// The amount in minor units, or <see langword="null"/> when the bank reported no deposited or approved amount.
    /// </returns>
    private static long? CapturedAmountMinor(AmeriabankPaymentDetails details, string currency)
    {
        // The registered amount is deliberately not a fallback: it is what we asked for, not what the bank took, and
        // reporting it would let a paid status with no captured amount pass the host's amount check.
        var major = details.DepositedAmount is > 0m
            ? details.DepositedAmount
            : details.ApprovedAmount is > 0m
                ? details.ApprovedAmount
                : null;
        return major is null ? null : AmeriabankAmounts.ToMinor(major.Value, currency);
    }
}
