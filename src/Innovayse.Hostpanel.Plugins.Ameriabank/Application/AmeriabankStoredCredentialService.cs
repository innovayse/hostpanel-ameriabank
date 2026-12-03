using Hostpanel.Sdk.Plugins.Enums;
using Hostpanel.Sdk.Plugins.StoredCredentials;
using Innovayse.Hostpanel.Plugins.Ameriabank.Application.Interfaces;
using Innovayse.Hostpanel.Plugins.Ameriabank.Domain;
using Microsoft.Extensions.Logging;

namespace Innovayse.Hostpanel.Plugins.Ameriabank.Application;

/// <summary>
/// The stored card operations of the gateway: listing, removing and charging the card the bank bound to a card holder.
/// The bank keeps one binding per <c>CardHolderID</c> and charges it by that id, so the customer reference and the
/// method reference are the same value. A card is bound only while it is paid for on the hosted page (a payment with a
/// card holder id), never on its own.
/// </summary>
internal sealed class AmeriabankStoredCredentialService
{
    /// <summary>The bank's calls.</summary>
    private readonly IAmeriabankApi _api;

    /// <summary>Reads a payment the way the hosted page flow reads it.</summary>
    private readonly AmeriabankStatusMapper _statusMapper;

    /// <summary>The environment base address, which the payment page of a charge that needs the payer is built on.</summary>
    private readonly string _baseUrl;

    /// <summary>Structured logger; no card holder id or card detail is ever logged.</summary>
    private readonly ILogger _logger;

    /// <summary>Initializes the service.</summary>
    /// <param name="api">The bank's calls.</param>
    /// <param name="statusMapper">Reads a payment the way the hosted page flow reads it.</param>
    /// <param name="baseUrl">The environment base address including the <c>/VPOS</c> path.</param>
    /// <param name="logger">Structured logger; no card holder id or card detail is ever logged.</param>
    public AmeriabankStoredCredentialService(
        IAmeriabankApi api, AmeriabankStatusMapper statusMapper, string baseUrl, ILogger logger)
    {
        _api = api;
        _statusMapper = statusMapper;
        _baseUrl = baseUrl;
        _logger = logger;
    }

    /// <summary>Lists the active binding of a card holder, live from the bank.</summary>
    /// <param name="customerRef">The customer reference, which is the <c>CardHolderID</c>.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The card holder's one active binding as a stored method; empty when there is none.</returns>
    /// <exception cref="ArgumentException">The reference is blank.</exception>
    public async Task<IReadOnlyList<SavedMethod>> ListMethodsAsync(string customerRef, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(customerRef);

        var bindings = await _api.GetBindingsAsync(ct);
        return bindings
            .Where(b => b.IsActive && string.Equals(b.CardHolderId, customerRef, StringComparison.Ordinal))
            .Select(b => AmeriabankCards.ToSavedMethod(b.CardHolderId, b.CardPan, b.ExpDate))
            .ToList();
    }

    /// <summary>
    /// Confirms a stored method is the card holder's active binding. The bank keeps one binding per card holder, so it is
    /// already the default and nothing is sent.
    /// </summary>
    /// <param name="customerRef">The customer reference.</param>
    /// <param name="methodRef">The method reference, which must equal the customer reference.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>A task that completes when the method is confirmed.</returns>
    /// <exception cref="ArgumentException">The method does not belong to the customer.</exception>
    /// <exception cref="InvalidOperationException">The card holder has no active binding.</exception>
    public async Task SetDefaultMethodAsync(string customerRef, string methodRef, CancellationToken ct)
    {
        RequireOwnMethod(customerRef, methodRef);

        var methods = await ListMethodsAsync(customerRef, ct);
        if (methods.Count == 0)
        {
            throw new InvalidOperationException("The card holder has no active card binding.");
        }
    }

    /// <summary>Deactivates the binding of a card holder at the bank.</summary>
    /// <param name="customerRef">The customer reference.</param>
    /// <param name="methodRef">The method reference, which must equal the customer reference.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>A task that completes when the bank deactivated the binding.</returns>
    /// <exception cref="ArgumentException">The method does not belong to the customer.</exception>
    public async Task RemoveMethodAsync(string customerRef, string methodRef, CancellationToken ct)
    {
        RequireOwnMethod(customerRef, methodRef);

        await _api.DeactivateBindingAsync(methodRef, ct);
    }

    /// <summary>
    /// Charges the stored card. The order id is derived from the idempotency key, so a repeat of the same key first asks
    /// the bank whether that order exists and answers its state instead of charging again. A charge that needs the payer
    /// (a 3-D Secure step) answers the action required outcome with the bank's own payment page for the registered
    /// payment; the host resolves the settled outcome later with <see cref="FindChargeAsync"/>.
    /// </summary>
    /// <param name="instruction">The customer, method, amount, currency, invoice reference and idempotency key.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>How the charge ended; a refusal is a declined result.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="instruction"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The method does not belong to the customer, or the idempotency key is blank.</exception>
    /// <exception cref="InvalidOperationException">The bank accepted the charge but named no payment, so the outcome is unknown.</exception>
    public async Task<StoredChargeResult> ChargeAsync(StoredChargeInstruction instruction, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(instruction);
        RequireOwnMethod(instruction.CustomerRef, instruction.MethodRef);

        var orderId = AmeriabankOrderIds.FromIdempotencyKey(instruction.IdempotencyKey);
        var earlier = await FindByOrderIdAsync(orderId, ct);
        if (earlier.Found)
        {
            return ToResult(earlier);
        }

        var answer = await _api.MakeBindingPaymentAsync(
            new AmeriabankBindingRequest(
                CardHolderId: instruction.MethodRef,
                OrderId: orderId,
                Amount: AmeriabankAmounts.ToMajor(instruction.AmountMinor, instruction.Currency),
                Currency: instruction.Currency,
                BackUrl: instruction.ReturnUrl,
                Description: instruction.InvoiceReference,
                Opaque: instruction.InvoiceReference),
            ct);

        if (answer.RequiresAuthentication && answer.PaymentId is not null)
        {
            _logger.LogInformation(
                "Ameriabank stored charge for invoice {Invoice} needs the payer to authenticate",
                instruction.InvoiceReference);
            var pageUrl = AmeriabankPaymentPage.BuildUrl(
                _baseUrl, answer.PaymentId, AmeriabankLanguages.ToPageLanguage(null));
            return new StoredChargeResult(StoredChargeOutcome.ActionRequired, null, null, null, pageUrl);
        }

        if (answer.PaymentId is null)
        {
            if (answer.ResponseCode == AmeriabankResponseCodes.OperationSuccess)
            {
                throw new InvalidOperationException(
                    $"{AmeriabankOperations.MakeBindingPayment}: the bank approved the charge but named no payment.");
            }

            _logger.LogWarning(
                "Ameriabank stored charge for invoice {Invoice} refused with code {Code}",
                instruction.InvoiceReference,
                answer.ResponseCode);
            return new StoredChargeResult(StoredChargeOutcome.Declined, null, null, null, null);
        }

        return ToResult(await ReadChargeAsync(answer.PaymentId, ct));
    }

    /// <summary>Answers whether an idempotency key ever charged, and how that charge stands now.</summary>
    /// <param name="customerRef">The customer reference the charge was made for.</param>
    /// <param name="idempotencyKey">The key the charge was made with.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The lookup; not found only when the bank names no payment for the key's order.</returns>
    /// <exception cref="ArgumentException">The customer reference or the key is blank.</exception>
    public async Task<StoredChargeLookup> FindChargeAsync(string customerRef, string idempotencyKey, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(customerRef);

        return await FindByOrderIdAsync(AmeriabankOrderIds.FromIdempotencyKey(idempotencyKey), ct);
    }

    /// <summary>Refuses a method reference that is not the customer's own binding.</summary>
    /// <param name="customerRef">The customer reference.</param>
    /// <param name="methodRef">The method reference.</param>
    /// <exception cref="ArgumentException">A reference is blank or the two differ.</exception>
    private static void RequireOwnMethod(string customerRef, string methodRef)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(customerRef);
        ArgumentException.ThrowIfNullOrWhiteSpace(methodRef);
        if (!string.Equals(customerRef, methodRef, StringComparison.Ordinal))
        {
            throw new ArgumentException("The method is not the customer's card binding.", nameof(methodRef));
        }
    }

    /// <summary>Looks a charge up by the order id its key maps to.</summary>
    /// <param name="orderId">The numeric merchant order id.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The lookup.</returns>
    private async Task<StoredChargeLookup> FindByOrderIdAsync(long orderId, CancellationToken ct)
    {
        var paymentId = await _api.FindPaymentIdAsync(orderId, ct);
        return paymentId is null
            ? new StoredChargeLookup(false, null, null, null, null, null)
            : await ReadChargeAsync(paymentId, ct);
    }

    /// <summary>Reads a registered payment and maps it to a lookup.</summary>
    /// <param name="paymentId">The gateway's <c>PaymentID</c>.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The lookup, found, with the outcome the payment stands at.</returns>
    private async Task<StoredChargeLookup> ReadChargeAsync(string paymentId, CancellationToken ct)
    {
        var status = _statusMapper.Map(await _api.GetPaymentDetailsAsync(paymentId, ct), paymentId);
        return status.State switch
        {
            GatewayPaymentState.Paid => new StoredChargeLookup(
                true, StoredChargeOutcome.Succeeded, status.TransactionId, status.AmountMinor, status.Currency, null),
            GatewayPaymentState.Declined or GatewayPaymentState.Reversed => new StoredChargeLookup(true, StoredChargeOutcome.Declined, null, null, null, null),
            _ => new StoredChargeLookup(true, StoredChargeOutcome.Pending, null, null, null, null),
        };
    }

    /// <summary>Turns a found lookup into the result of the charge that made it.</summary>
    /// <param name="lookup">A lookup with <see cref="StoredChargeLookup.Found"/> set.</param>
    /// <returns>The charge result carrying the same outcome and money.</returns>
    /// <exception cref="ArgumentException">The lookup found no charge, so there is no outcome to report.</exception>
    private static StoredChargeResult ToResult(StoredChargeLookup lookup)
    {
        var outcome = lookup.Outcome
            ?? throw new ArgumentException("The lookup found no charge.", nameof(lookup));
        return new StoredChargeResult(outcome, lookup.TransactionId, lookup.AmountMinor, lookup.Currency, lookup.ActionUrl);
    }
}
