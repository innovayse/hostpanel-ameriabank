using System.Globalization;
using Innovayse.Hostpanel.Plugins.Ameriabank.Application.Interfaces;
using Innovayse.Hostpanel.Plugins.Ameriabank.Domain;
using Innovayse.Hostpanel.Plugins.Ameriabank.Domain.Enums;
using Innovayse.Hostpanel.Plugins.Ameriabank.Infrastructure;
using Innovayse.Hostpanel.Plugins.Ameriabank.Infrastructure.Configuration;
using Innovayse.Hostpanel.Plugins.Ameriabank.Infrastructure.Exceptions;
using Hostpanel.Sdk.Base;
using Hostpanel.Sdk.Plugins.Enums;
using Hostpanel.Sdk.Plugins.Payment;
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
/// </remarks>
public sealed class AmeriabankPaymentGateway : PaymentGatewayBase, IPaymentCancelPlugin
{
    /// <summary>The plugin id as declared in plugin.json.</summary>
    public const string PluginId = "ameriabank";

    /// <summary>The reason logged when the answer states no currency this plugin charges in.</summary>
    private const string CurrencyUnknown = "the deposited currency is missing or unknown";

    /// <summary>
    /// The reason logged when the answer states no positive deposited or approved amount that is exact to the minor
    /// unit.
    /// </summary>
    private const string AmountNotPositive =
        "the deposited amount is missing, not positive or not exact to the minor unit";

    /// <summary>The timeout applied to the factory's client when the host registered none of its own.</summary>
    private static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(30);

    /// <summary>Structured logger, also passed through to the API client.</summary>
    private readonly ILogger<AmeriabankPaymentGateway> _logger;

    /// <summary>HTTP client used for every gateway call.</summary>
    private readonly HttpClient _http;

    /// <summary>Initializes the gateway; the host builds it through its service provider.</summary>
    /// <param name="configuration">Configuration holding only this plugin's settings.</param>
    /// <param name="logger">Structured logger.</param>
    /// <param name="httpClientFactory">Factory for the outbound HTTP client.</param>
    public AmeriabankPaymentGateway(
        IConfiguration configuration,
        ILogger<AmeriabankPaymentGateway> logger,
        IHttpClientFactory httpClientFactory)
        : this(configuration, logger, CreateHttpClient(httpClientFactory))
    {
    }

    /// <summary>
    /// Test seam: initializes the gateway with an explicit HTTP client. Internal on purpose, so the host's
    /// service provider only ever sees the factory constructor.
    /// </summary>
    /// <param name="configuration">Configuration holding only this plugin's settings.</param>
    /// <param name="logger">Structured logger.</param>
    /// <param name="httpClient">HTTP client used for gateway calls.</param>
    internal AmeriabankPaymentGateway(
        IConfiguration configuration,
        ILogger<AmeriabankPaymentGateway> logger,
        HttpClient httpClient)
        : base(PluginId, configuration, logger)
    {
        _logger = logger;
        _http = httpClient;
    }

    /// <inheritdoc/>
    public string CurrencyCode => Currency();

    /// <inheritdoc/>
    public async Task<PaymentSession> CreatePaymentAsync(PaymentInstruction instruction, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(instruction);

        // Checked before the first call to the bank: a registered payment whose return address is unusable cannot be
        // taken back, and the payer would come back over plain text or not at all.
        if (!AmeriabankReturnUrl.IsAllowed(instruction.ReturnUrl))
        {
            throw new ArgumentException("The return address must be an absolute https address.", nameof(instruction));
        }

        var client = CreateClient();
        var paymentId = await client.InitPaymentAsync(
            new AmeriabankInitRequest(
                OrderId: AmeriabankOrderIds.FromOrderNumber(instruction.OrderNumber),
                Amount: AmeriabankAmounts.ToMajor(instruction.AmountMinor),
                Currency: Currency(),
                BackUrl: instruction.ReturnUrl,
                Description: instruction.Description,
                Opaque: instruction.OrderNumber),
            ct);

        var language = AmeriabankLanguages.ToPageLanguage(instruction.Language);
        return new PaymentSession(paymentId, client.BuildPaymentPageUrl(paymentId, language));
    }

    /// <inheritdoc/>
    public async Task<GatewayPaymentStatus> GetStatusAsync(string gatewayOrderId, CancellationToken ct)
    {
        var details = await CreateClient().GetPaymentDetailsAsync(gatewayOrderId, ct);
        var orderStatus = details.OrderStatus?.ToString(CultureInfo.InvariantCulture) ?? "none";
        var raw = $"orderStatus:{orderStatus};responseCode:{details.ResponseCode ?? "none"}";

        if (details.OrderStatus is null)
        {
            // Nothing says what became of the payment. "00" with no status is a payment still being set up;
            // any other code is the gateway refusing the question, which must not read as "unpaid".
            if (details.ResponseCode is null or AmeriabankResponseCodes.OperationSuccess)
            {
                return new GatewayPaymentStatus(GatewayPaymentState.Pending, null, raw);
            }

            _logger.LogWarning(
                "Ameriabank {Endpoint} answered code {Code} with no order status",
                AmeriabankEndpoints.GetPaymentDetails,
                details.ResponseCode);
            throw new AmeriabankApiException(
                AmeriabankFailureKind.Gateway,
                $"{AmeriabankEndpoints.GetPaymentDetails}: gateway answered {details.ResponseCode}.",
                details.ResponseCode);
        }

        switch ((AmeriabankOrderStatusCode)details.OrderStatus.Value)
        {
            case AmeriabankOrderStatusCode.Deposited
                when details.ResponseCode == AmeriabankResponseCodes.OperationSuccess:
                return MapPaidStatus(details, raw, gatewayOrderId);

            // Deposited but not "00" contradicts itself; never release goods on it.
            case AmeriabankOrderStatusCode.Deposited:
                _logger.LogWarning(
                    "Ameriabank payment {PaymentId} is deposited but the response code is {Code}; treated as pending",
                    gatewayOrderId,
                    details.ResponseCode);
                return new GatewayPaymentStatus(GatewayPaymentState.Pending, null, raw);

            case AmeriabankOrderStatusCode.Reversed:
            case AmeriabankOrderStatusCode.Refunded:
            case AmeriabankOrderStatusCode.Declined:
                return new GatewayPaymentStatus(GatewayPaymentState.Declined, null, raw);

            default:
                return new GatewayPaymentStatus(GatewayPaymentState.Pending, null, raw);
        }
    }

    /// <inheritdoc/>
    public async Task<string> RefundAsync(string gatewayOrderId, long amountMinor, CancellationToken ct)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(amountMinor);

        // RefundPayment answers only a response code, so the payment id is the one usable reference.
        await CreateClient().RefundPaymentAsync(gatewayOrderId, AmeriabankAmounts.ToMajor(amountMinor), ct);
        return gatewayOrderId;
    }

    /// <summary>
    /// Refunds a captured payment under the host's stable refund id. The vPOS <c>RefundPayment</c> call takes only the
    /// payment id and an amount: the bank offers no idempotency key, so <see cref="RefundInstruction.RefundId"/> cannot
    /// be passed on. Instead <c>GetPaymentDetails</c> is read first, and the refund counts as already done when the
    /// refunded total it reports is at least <see cref="RefundInstruction.AlreadyRefundedMinor"/> plus
    /// <see cref="RefundInstruction.AmountMinor"/>: the payment id is answered and nothing is sent. Otherwise the
    /// refund is sent, so a second, smaller partial refund is told apart from a retry. An answer without a
    /// <c>RefundedAmount</c> counts as nothing refunded; the bank refusing a refund beyond what is still refundable is
    /// then the only protection. A <c>RefundedAmount</c> that is present but not an exact amount (more than two
    /// decimals, or too large) cannot be compared, so it throws and nothing is sent. A status that cannot be read
    /// throws and nothing is refunded.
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
                "Ameriabank {Endpoint} answered code {Code} before a refund",
                AmeriabankEndpoints.GetPaymentDetails,
                details.ResponseCode);
            throw new AmeriabankApiException(
                AmeriabankFailureKind.Gateway,
                $"{AmeriabankEndpoints.GetPaymentDetails}: gateway answered {details.ResponseCode}.",
                details.ResponseCode);
        }

        // An absent total means nothing was refunded. A total that is present but not an exact amount cannot be
        // compared with the refund, so the refund is not sent: it might have landed already.
        long refundedMinor = 0;
        if (details.RefundedAmount is { } refunded)
        {
            refundedMinor = AmeriabankAmounts.ToMinor(refunded)
                ?? throw new AmeriabankApiException(
                    AmeriabankFailureKind.Transport,
                    $"{AmeriabankEndpoints.GetPaymentDetails}: the refunded total is not an exact amount.");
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

        // RefundPayment answers only a response code, so the payment id is the one usable reference.
        await client.RefundPaymentAsync(
            instruction.GatewayOrderId, AmeriabankAmounts.ToMajor(instruction.AmountMinor), ct);
        return instruction.GatewayOrderId;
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

    /// <summary>Gets the factory's client and gives it a timeout when the host registered none.</summary>
    /// <param name="factory">The host's HTTP client factory.</param>
    /// <returns>The client for this plugin.</returns>
    private static HttpClient CreateHttpClient(IHttpClientFactory factory)
    {
        var client = factory.CreateClient(PluginId);

        // An unregistered name yields a client with the 100 second default, far too long for a checkout thread.
        if (client.Timeout > RequestTimeout)
        {
            client.Timeout = RequestTimeout;
        }

        return client;
    }

    /// <summary>
    /// Maps a deposited payment with code "00" to paid, but only when the bank states what the host checks the payment
    /// against: a currency this plugin charges in and a positive amount that is exact to the minor unit. The host skips
    /// its amount and currency check for a value that is missing, so a gap here would settle an invoice for any sum.
    /// Anything less is pending with a warning, which credits nothing and keeps the payment open for an operator.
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

        var amountMinor = CapturedAmountMinor(details);
        if (amountMinor is not > 0)
        {
            return Hold(raw, paymentId, AmountNotPositive);
        }

        return new GatewayPaymentStatus(
            GatewayPaymentState.Paid, details.Rrn ?? details.ApprovalCode ?? paymentId, raw, amountMinor, currency);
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
    /// <returns>
    /// The amount in minor units, or <see langword="null"/> when the bank reported no deposited or approved amount.
    /// </returns>
    private static long? CapturedAmountMinor(AmeriabankPaymentDetails details)
    {
        // The registered amount is deliberately not a fallback: it is what we asked for, not what the bank took, and
        // reporting it would let a paid status with no captured amount pass the host's amount check.
        var major = details.DepositedAmount is > 0m
            ? details.DepositedAmount
            : details.ApprovedAmount is > 0m
                ? details.ApprovedAmount
                : null;
        return major is null ? null : AmeriabankAmounts.ToMinor(major.Value);
    }

    /// <summary>Builds a low-level API client from the plugin's current settings.</summary>
    /// <returns>A configured <see cref="IAmeriabankApi"/>.</returns>
    /// <exception cref="InvalidOperationException">A required setting is missing or a setting is malformed.</exception>
    private IAmeriabankApi CreateClient()
    {
        var baseUrl = IsTestMode() ? AmeriabankEndpoints.TestBaseUrl : AmeriabankEndpoints.LiveBaseUrl;
        var options = new AmeriabankClientOptions(
            baseUrl,
            Require(AmeriabankConfigKeys.ClientId),
            Require(AmeriabankConfigKeys.Username),
            Require(AmeriabankConfigKeys.Password));
        return new AmeriabankApiClient(_http, options, _logger);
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
