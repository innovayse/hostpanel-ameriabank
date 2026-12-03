using Hostpanel.Sdk.Base;
using Hostpanel.Sdk.Plugins.Enums;
using Hostpanel.Sdk.Plugins.Http;
using Hostpanel.Sdk.Plugins.Payment;
using Hostpanel.Sdk.Plugins.StoredCredentials;
using Innovayse.Hostpanel.Plugins.Ameriabank.Application.Interfaces;
using Innovayse.Hostpanel.Plugins.Ameriabank.Domain;
using Innovayse.Hostpanel.Plugins.Ameriabank.Domain.Enums;
using Innovayse.Hostpanel.Plugins.Ameriabank.Infrastructure;
using Innovayse.Hostpanel.Plugins.Ameriabank.Infrastructure.Configuration;
using Innovayse.Hostpanel.Plugins.Ameriabank.Infrastructure.Exceptions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace Innovayse.Hostpanel.Plugins.Ameriabank.Application;

/// <summary>
/// Ameriabank vPOS 3.x hosted-payment-page gateway plugin. Configured from the admin Integrations page through the
/// <c>integration:ameriabank:*</c> settings declared in <c>plugin.json</c>.
/// </summary>
/// <remarks>
/// The flow: <see cref="CreatePaymentAsync"/> registers the payment (<c>InitPayment</c>) and returns the payment page
/// address; the payer pays there and comes back to the host; the host then asks <see cref="GetStatusAsync"/>
/// (<c>GetPaymentDetails</c>), and only that answer decides whether the invoice is paid, never the parameters of
/// the return address. A payment counts as paid only when the bank reports it deposited with response code "00".
/// A payer who ticks "save my card" has the card bound under a <c>CardHolderID</c> on that same payment, and later
/// invoices are charged to the binding without the payer (<see cref="IStoredCredentialPlugin"/>).
/// </remarks>
public sealed class AmeriabankPaymentGateway : PaymentGatewayBase, IPaymentCancelPlugin, IStoredCredentialPlugin
{
    /// <summary>The plugin id as declared in plugin.json.</summary>
    public const string PluginId = "ameriabank";

    /// <summary>Structured logger, also passed through to the API client.</summary>
    private readonly ILogger<AmeriabankPaymentGateway> _logger;

    /// <summary>HTTP client used for every gateway call.</summary>
    private readonly HttpClient _http;

    /// <summary>Shared HTTP helper that bounds the calls in time and size and checks the answering host.</summary>
    private readonly PluginHttp _pluginHttp;

    /// <summary>Clock that tells how long the invoice has left to be paid.</summary>
    private readonly TimeProvider _timeProvider;

    /// <summary>Reads a payment the same way for the hosted page flow and for a stored card charge.</summary>
    private readonly AmeriabankStatusMapper _statusMapper;

    /// <summary>Initializes the gateway; the host builds it through its service provider.</summary>
    /// <param name="configuration">Configuration holding only this plugin's settings.</param>
    /// <param name="logger">Structured logger.</param>
    /// <param name="httpClientFactory">Factory for the outbound HTTP client.</param>
    public AmeriabankPaymentGateway(
        IConfiguration configuration,
        ILogger<AmeriabankPaymentGateway> logger,
        IHttpClientFactory httpClientFactory)
        : this(configuration, logger, httpClientFactory.CreateClient(PluginId), TimeProvider.System)
    {
    }

    /// <summary>
    /// Test seam: initializes the gateway with an explicit HTTP client. Internal on purpose, so the host's
    /// service provider only ever sees the factory constructor.
    /// </summary>
    /// <param name="configuration">Configuration holding only this plugin's settings.</param>
    /// <param name="logger">Structured logger.</param>
    /// <param name="httpClient">HTTP client used for gateway calls.</param>
    /// <param name="timeProvider">Clock that runs the deadline of every gateway call and tells the invoice's time left.</param>
    internal AmeriabankPaymentGateway(
        IConfiguration configuration,
        ILogger<AmeriabankPaymentGateway> logger,
        HttpClient httpClient,
        TimeProvider timeProvider)
        : base(PluginId, configuration, logger)
    {
        _logger = logger;
        _http = httpClient;
        _pluginHttp = new PluginHttp(timeProvider);
        _timeProvider = timeProvider;
        _statusMapper = new AmeriabankStatusMapper(logger);
    }

    /// <inheritdoc/>
    public string CurrencyCode => Currency();

    /// <inheritdoc/>
    /// <remarks>
    /// A payment that saves the card carries the <c>CardHolderID</c> the host passed as the customer reference, which
    /// makes the bank bind the card once the payer has paid.
    /// </remarks>
    /// <exception cref="ArgumentException">
    /// The return address is not an absolute https address, or a payment that saves the card has no customer reference.
    /// </exception>
    public async Task<PaymentSession> CreatePaymentAsync(PaymentInstruction instruction, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(instruction);

        // Checked before the first call to the bank: a registered payment whose return address is unusable cannot be
        // taken back, and the payer would come back over plain text or not at all.
        if (!AmeriabankReturnUrl.IsAllowed(instruction.ReturnUrl))
        {
            throw new ArgumentException("The return address must be an absolute https address.", nameof(instruction));
        }

        var cardHolderId = instruction.SavePaymentMethod
            ? AmeriabankCardHolders.FromClientReference(instruction.CustomerRef ?? string.Empty)
            : null;

        var client = CreateClient();
        var currency = Currency();
        var paymentId = await client.InitPaymentAsync(
            new AmeriabankInitRequest(
                OrderId: AmeriabankOrderIds.FromOrderNumber(instruction.OrderNumber),
                Amount: AmeriabankAmounts.ToMajor(instruction.AmountMinor, currency),
                Currency: currency,
                BackUrl: instruction.ReturnUrl,
                Description: instruction.Description,
                Opaque: instruction.OrderNumber,
                CardHolderId: cardHolderId,
                TimeoutSeconds: AmeriabankTimeouts.FromDueAt(instruction.DueAt, _timeProvider.GetUtcNow())),
            ct);

        var language = AmeriabankLanguages.ToPageLanguage(instruction.Language);
        return new PaymentSession(paymentId, AmeriabankPaymentPage.BuildUrl(BaseUrl(), paymentId, language));
    }

    /// <inheritdoc/>
    public async Task<GatewayPaymentStatus> GetStatusAsync(string gatewayOrderId, CancellationToken ct)
    {
        var details = await CreateClient().GetPaymentDetailsAsync(gatewayOrderId, ct);
        return _statusMapper.Map(details, gatewayOrderId);
    }

    /// <inheritdoc/>
    public async Task<string> RefundAsync(string gatewayOrderId, long amountMinor, CancellationToken ct)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(amountMinor);

        return await SendRefundAsync(CreateClient(), gatewayOrderId, amountMinor, Currency(), ct);
    }

    /// <summary>
    /// Refunds a captured payment under the host's stable refund id. The vPOS <c>RefundPayment</c> call takes only the
    /// payment id and an amount: the bank offers no idempotency key, so <see cref="RefundInstruction.RefundId"/> cannot
    /// be passed on. Instead <c>GetPaymentDetails</c> is read first, and the refund counts as already done when the
    /// refunded total it reports is at least <see cref="RefundInstruction.AlreadyRefundedMinor"/> plus
    /// <see cref="RefundInstruction.AmountMinor"/>: the payment id is answered and nothing is sent. Otherwise the
    /// refund is sent, so a second, smaller partial refund is told apart from a retry. An answer without a
    /// <c>RefundedAmount</c> counts as nothing refunded; the bank refusing a refund beyond what is still refundable is
    /// then the only protection. A <c>RefundedAmount</c> that is present but not an exact amount (with more decimals
    /// than the currency has, or too large) cannot be compared, so it throws and nothing is sent. A status that cannot
    /// be read throws and nothing is refunded.
    /// </summary>
    /// <param name="instruction">
    /// The payment id, the amount in minor units, the host's refund id and what was refunded before.
    /// </param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The payment id, the one reference the bank's answer allows; the same on a repeat.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="instruction"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// The amount is zero or negative, or the already refunded amount is negative.
    /// </exception>
    /// <exception cref="OverflowException">
    /// The already refunded amount plus the amount does not fit a <see cref="long"/>; nothing is sent.
    /// </exception>
    /// <exception cref="AmeriabankApiException">
    /// The status could not be read, its <c>RefundedAmount</c> is present but not an exact amount, or the bank refused
    /// the refund or the call failed.
    /// </exception>
    public async Task<string> RefundAsync(RefundInstruction instruction, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(instruction);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(instruction.AmountMinor);
        ArgumentOutOfRangeException.ThrowIfNegative(instruction.AlreadyRefundedMinor);

        var client = CreateClient();
        var details = await client.GetPaymentDetailsAsync(instruction.GatewayOrderId, ct);
        if (details.ResponseCode is not null and not AmeriabankResponseCodes.OperationSuccess)
        {
            // The bank refused the question: whether the refund happened is unknown, so it must not be sent blind.
            _logger.LogWarning(
                "Ameriabank {Operation} answered code {Code} before a refund",
                AmeriabankOperations.GetPaymentDetails,
                details.ResponseCode);
            throw new AmeriabankApiException(
                AmeriabankFailureKind.Gateway,
                $"{AmeriabankOperations.GetPaymentDetails}: gateway answered {details.ResponseCode}.",
                details.ResponseCode);
        }

        // An absent total means nothing was refunded. A total that is present but not an exact amount cannot be
        // compared with the refund, so the refund is not sent: it might have landed already.
        long refundedMinor = 0;
        if (details.RefundedAmount is { } refunded)
        {
            refundedMinor = AmeriabankAmounts.ToMinor(refunded, Currency())
                ?? throw new AmeriabankApiException(
                    AmeriabankFailureKind.Transport,
                    $"{AmeriabankOperations.GetPaymentDetails}: the refunded total is not an exact amount.");
        }

        // The bank reports a total, not a per-refund record: reaching the earlier total plus this amount means it
        // landed.
        if (refundedMinor >= checked(instruction.AlreadyRefundedMinor + instruction.AmountMinor))
        {
            _logger.LogInformation(
                "Ameriabank refund {RefundId} for gateway payment {PaymentId} skipped: {RefundedMinor} refunded covers "
                + "{AlreadyRefundedMinor} before plus {AmountMinor}",
                instruction.RefundId,
                instruction.GatewayOrderId,
                refundedMinor,
                instruction.AlreadyRefundedMinor,
                instruction.AmountMinor);
            return instruction.GatewayOrderId;
        }

        return await SendRefundAsync(client, instruction.GatewayOrderId, instruction.AmountMinor, Currency(), ct);
    }

    /// <inheritdoc/>
    /// <remarks>
    /// The bank answers a refused reversal with a response code only. After a refusal the payment is read once to tell
    /// a payment that is already reversed (<see cref="PaymentCancelOutcome.AlreadyCancelled"/>) from one that can no
    /// longer be reversed (<see cref="PaymentCancelOutcome.NotCancellable"/>), so a repeated cancel never fails.
    /// </remarks>
    /// <exception cref="ArgumentException"><paramref name="gatewayOrderId"/> is blank.</exception>
    /// <exception cref="AmeriabankApiException">
    /// The outcome is unknown: the bank could not be reached, refused the credentials, or refused the reversal of a
    /// payment whose state does not explain it.
    /// </exception>
    public async Task<PaymentCancelResult> CancelPaymentAsync(string gatewayOrderId, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(gatewayOrderId);

        var client = CreateClient();
        try
        {
            await client.CancelPaymentAsync(gatewayOrderId, ct);
            return new PaymentCancelResult(PaymentCancelOutcome.Cancelled, gatewayOrderId);
        }
        catch (AmeriabankApiException refusal) when (refusal.Kind == AmeriabankFailureKind.Gateway)
        {
            var details = await client.GetPaymentDetailsAsync(gatewayOrderId, ct);
            switch (details.OrderStatus is { } status
                ? (AmeriabankOrderStatusCode)status
                : (AmeriabankOrderStatusCode?)null)
            {
                case AmeriabankOrderStatusCode.Reversed:
                    return new PaymentCancelResult(PaymentCancelOutcome.AlreadyCancelled, gatewayOrderId);
                case AmeriabankOrderStatusCode.Deposited:
                case AmeriabankOrderStatusCode.Refunded:
                case AmeriabankOrderStatusCode.Declined:
                    return new PaymentCancelResult(PaymentCancelOutcome.NotCancellable, null);
                default:
                    // The payment is still open yet the bank refused: the cause is not known, so say so.
                    throw;
            }
        }
    }

    /// <inheritdoc/>
    /// <remarks>The bank keeps no customer record: the client reference is the <c>CardHolderID</c>, so no call is made.</remarks>
    /// <exception cref="ArgumentException">The client reference is blank, too long or holds characters the bank may not accept.</exception>
    public Task<CredentialCustomerResult> EnsureCustomerAsync(CredentialCustomerContext context, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(context);

        var cardHolderId = AmeriabankCardHolders.FromClientReference(context.ClientReference);
        return Task.FromResult(new CredentialCustomerResult(cardHolderId));
    }

    /// <inheritdoc/>
    /// <remarks>
    /// The bank binds a card only while the payer pays for something, never on its own, so a standalone save is not
    /// possible. The host saves a card through <see cref="PaymentInstruction.SavePaymentMethod"/> on a payment.
    /// </remarks>
    /// <exception cref="NotSupportedException">Always: the bank cannot bind a card without a payment.</exception>
    public Task<SaveMethodSession> BeginSaveMethodAsync(SaveMethodContext context, CancellationToken ct)
    {
        throw new NotSupportedException("Ameriabank binds a card only within a payment, not on its own.");
    }

    /// <inheritdoc/>
    /// <remarks>No session is ever opened (see <see cref="BeginSaveMethodAsync"/>), so every session id is an abandoned one.</remarks>
    public Task<SavedMethodResult> CompleteSaveMethodAsync(string sessionId, CancellationToken ct)
    {
        return Task.FromResult(new SavedMethodResult(false, null));
    }

    /// <inheritdoc/>
    public async Task<StoredChargeResult> ChargeAsync(StoredChargeInstruction instruction, CancellationToken ct)
    {
        return await CreateStoredCredentialService().ChargeAsync(instruction, ct);
    }

    /// <inheritdoc/>
    public async Task<StoredChargeLookup> FindChargeAsync(string customerRef, string idempotencyKey, CancellationToken ct)
    {
        return await CreateStoredCredentialService().FindChargeAsync(customerRef, idempotencyKey, ct);
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<SavedMethod>> ListMethodsAsync(string customerRef, CancellationToken ct)
    {
        return await CreateStoredCredentialService().ListMethodsAsync(customerRef, ct);
    }

    /// <inheritdoc/>
    public async Task SetDefaultMethodAsync(string customerRef, string methodRef, CancellationToken ct)
    {
        await CreateStoredCredentialService().SetDefaultMethodAsync(customerRef, methodRef, ct);
    }

    /// <inheritdoc/>
    public async Task RemoveMethodAsync(string customerRef, string methodRef, CancellationToken ct)
    {
        await CreateStoredCredentialService().RemoveMethodAsync(customerRef, methodRef, ct);
    }

    /// <summary>
    /// Sends a refund to the bank. <c>RefundPayment</c> answers only a response code, so the payment id is the one
    /// usable reference.
    /// </summary>
    /// <param name="client">The bank's calls.</param>
    /// <param name="gatewayOrderId">The gateway's <c>PaymentID</c>.</param>
    /// <param name="amountMinor">The amount to give back, in minor units.</param>
    /// <param name="currency">The ISO 4217 numeric code of the currency of the payment.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The payment id.</returns>
    /// <exception cref="AmeriabankApiException">The bank refused the refund or the call failed.</exception>
    private static async Task<string> SendRefundAsync(
        IAmeriabankApi client, string gatewayOrderId, long amountMinor, string currency, CancellationToken ct)
    {
        await client.RefundPaymentAsync(gatewayOrderId, AmeriabankAmounts.ToMajor(amountMinor, currency), ct);
        return gatewayOrderId;
    }

    /// <summary>Builds the stored card operations on a client made from the plugin's current settings.</summary>
    /// <returns>The service.</returns>
    /// <exception cref="InvalidOperationException">A required setting is missing or a setting is malformed.</exception>
    private AmeriabankStoredCredentialService CreateStoredCredentialService()
    {
        return new AmeriabankStoredCredentialService(CreateClient(), _statusMapper, BaseUrl(), _logger);
    }

    /// <summary>Gets the address of the environment the plugin is switched to.</summary>
    /// <returns>The test or the live base address.</returns>
    /// <exception cref="InvalidOperationException">The test mode setting is malformed.</exception>
    private string BaseUrl()
    {
        return IsTestMode() ? AmeriabankEndpoints.TestBaseUrl : AmeriabankEndpoints.LiveBaseUrl;
    }

    /// <summary>Builds a low-level API client from the plugin's current settings.</summary>
    /// <returns>A configured <see cref="IAmeriabankApi"/>.</returns>
    /// <exception cref="InvalidOperationException">A required setting is missing or a setting is malformed.</exception>
    private IAmeriabankApi CreateClient()
    {
        var options = new AmeriabankClientOptions(
            BaseUrl(),
            Require(AmeriabankConfigKeys.ClientId),
            Require(AmeriabankConfigKeys.Username),
            Require(AmeriabankConfigKeys.Password));
        return new AmeriabankApiClient(_http, _pluginHttp, options, _logger);
    }

    /// <summary>Reads the test mode switch; an unset switch means test mode, the manifest default.</summary>
    /// <returns><see langword="true"/> to use the bank's test environment.</returns>
    /// <exception cref="InvalidOperationException">The stored value is neither true nor false.</exception>
    private bool IsTestMode()
    {
        var value = GetConfig(AmeriabankConfigKeys.TestMode);
        if (string.IsNullOrWhiteSpace(value))
        {
            return true;
        }

        return bool.TryParse(value, out var testMode)
            ? testMode
            : throw new InvalidOperationException(
                $"Ameriabank: '{AmeriabankConfigKeys.TestMode}' must be true or false.");
    }

    /// <summary>Gets the configured ISO 4217 numeric currency code, defaulting to AMD (051).</summary>
    /// <returns>The numeric currency code.</returns>
    /// <exception cref="InvalidOperationException">
    /// The configured currency is not one the terminal supports.
    /// </exception>
    private string Currency()
    {
        var configured = GetConfig(AmeriabankConfigKeys.Currency);
        if (string.IsNullOrWhiteSpace(configured))
        {
            return AmeriabankCurrencies.DefaultNumeric;
        }

        return AmeriabankCurrencies.ToNumeric(configured)
            ?? throw new InvalidOperationException(
                $"Ameriabank: '{AmeriabankConfigKeys.Currency}' must be 051, 840, 978 or 643.");
    }

    /// <summary>Reads a required setting, throwing when it is not configured.</summary>
    /// <param name="key">The setting key.</param>
    /// <returns>The setting's value.</returns>
    /// <exception cref="InvalidOperationException">The setting is missing or blank.</exception>
    private string Require(string key)
    {
        var value = GetConfig(key);
        return string.IsNullOrWhiteSpace(value)
            ? throw new InvalidOperationException($"Ameriabank: '{key}' setting is required.")
            : value;
    }
}
