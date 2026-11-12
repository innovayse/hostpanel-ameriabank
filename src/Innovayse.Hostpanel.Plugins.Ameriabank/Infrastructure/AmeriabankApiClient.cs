using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;
using Hostpanel.Sdk.Plugins.Enums;
using Hostpanel.Sdk.Plugins.Http;
using Innovayse.Hostpanel.Plugins.Ameriabank.Application.Interfaces;
using Innovayse.Hostpanel.Plugins.Ameriabank.Domain;
using Innovayse.Hostpanel.Plugins.Ameriabank.Domain.Enums;
using Innovayse.Hostpanel.Plugins.Ameriabank.Infrastructure.Configuration;
using Innovayse.Hostpanel.Plugins.Ameriabank.Infrastructure.Exceptions;
using Innovayse.Hostpanel.Plugins.Ameriabank.Infrastructure.Json;
using Microsoft.Extensions.Logging;

namespace Innovayse.Hostpanel.Plugins.Ameriabank.Infrastructure;

/// <summary>
/// Low-level HTTP client for the Ameriabank vPOS 3.x JSON API. Every operation is a POST with a JSON body that
/// carries the merchant credentials; answers are read leniently (see <see cref="AmeriabankJson"/>) because the
/// same field is a number in one operation and text in another.
/// </summary>
internal sealed class AmeriabankApiClient : IAmeriabankApi
{
    /// <summary>
    /// The longest description sent, in UTF-16 code units. The bank's help page does not state a limit, so this is
    /// deliberately conservative; a longer text is cut rather than refused.
    /// </summary>
    private const int MaxDescriptionLength = 99;

    /// <summary>The media type of every request body.</summary>
    private const string JsonMediaType = "application/json";

    /// <summary>The largest answer read, in bytes; the bank's answers are small JSON objects.</summary>
    private const int MaxResponseBytes = 1024 * 1024;

    /// <summary>The lowest HTTP status that is a redirect.</summary>
    private const int RedirectStatusMin = 300;

    /// <summary>The highest HTTP status that is a redirect.</summary>
    private const int RedirectStatusMax = 399;

    /// <summary>The deadline for one call, from sending the request to the last byte of the answer.</summary>
    private static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(30);

    /// <summary>HTTP client used for every request.</summary>
    private readonly HttpClient _http;

    /// <summary>Sends the calls under a deadline, reads the answers bounded and checks where they came from.</summary>
    private readonly PluginHttp _pluginHttp;

    /// <summary>Environment address and merchant credentials.</summary>
    private readonly AmeriabankClientOptions _options;

    /// <summary>Structured logger; credentials are never logged.</summary>
    private readonly ILogger _logger;

    /// <summary>Initializes the client.</summary>
    /// <param name="http">HTTP client used for every request.</param>
    /// <param name="pluginHttp">Sends the calls under a deadline and reads the answers bounded.</param>
    /// <param name="options">Environment address and merchant credentials.</param>
    /// <param name="logger">Structured logger; credentials are never logged.</param>
    public AmeriabankApiClient(HttpClient http, PluginHttp pluginHttp, AmeriabankClientOptions options, ILogger logger)
    {
        _http = http;
        _pluginHttp = pluginHttp;
        _options = options;
        _logger = logger;
    }

    /// <summary>Registers a one-stage payment and returns the id the payer is sent to the payment page with.</summary>
    /// <param name="request">The payment to register.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The gateway's <c>PaymentID</c>.</returns>
    /// <exception cref="AmeriabankApiException">The gateway refused the payment or answered something unreadable.</exception>
    public async Task<string> InitPaymentAsync(AmeriabankInitRequest request, CancellationToken ct)
    {
        var body = new Dictionary<string, object?>
        {
            [AmeriabankFields.ClientId] = _options.ClientId,
            [AmeriabankFields.Username] = _options.UserName,
            [AmeriabankFields.Password] = _options.Password,
            [AmeriabankFields.OrderId] = request.OrderId,
            [AmeriabankFields.Amount] = request.Amount,
            [AmeriabankFields.Currency] = request.Currency,
            [AmeriabankFields.BackUrl] = request.BackUrl,
            [AmeriabankFields.PaymentServiceType] = (int)AmeriabankPaymentServiceType.OneStage,
        };

        var description = SanitizeDescription(request.Description);
        if (description is not null)
        {
            body[AmeriabankFields.Description] = description;
        }

        if (!string.IsNullOrEmpty(request.Opaque))
        {
            body[AmeriabankFields.Opaque] = request.Opaque;
        }

        using var doc = await PostAsync(AmeriabankEndpoints.InitPayment, body, ct);
        var root = doc.RootElement;
        var code = AmeriabankJson.GetInt(root, AmeriabankFields.ResponseCode);
        if (code != AmeriabankResponseCodes.InitPaymentSuccess)
        {
            LogRefusal(AmeriabankEndpoints.InitPayment, code?.ToString(CultureInfo.InvariantCulture));
            throw new AmeriabankApiException(
                AmeriabankFailureKind.Gateway,
                $"{AmeriabankEndpoints.InitPayment}: gateway answered {code?.ToString(CultureInfo.InvariantCulture) ?? "no code"}.",
                code?.ToString(CultureInfo.InvariantCulture));
        }

        var paymentId = AmeriabankJson.GetString(root, AmeriabankFields.PaymentId);
        if (paymentId is null)
        {
            throw new AmeriabankApiException(
                AmeriabankFailureKind.Transport, $"{AmeriabankEndpoints.InitPayment}: the answer carried no PaymentID.");
        }

        _logger.LogInformation(
            "Ameriabank payment registered: merchant OrderID {OrderId} -> gateway payment {PaymentId}",
            request.OrderId, paymentId);
        return paymentId;
    }

    /// <summary>Builds the address of the hosted payment page for a registered payment.</summary>
    /// <param name="paymentId">The gateway's <c>PaymentID</c>.</param>
    /// <param name="language">The page language, one of <see cref="AmeriabankLanguages"/>.</param>
    /// <returns>The absolute address to redirect the payer to.</returns>
    public string BuildPaymentPageUrl(string paymentId, string language)
    {
        return $"{BaseUrl()}/{AmeriabankEndpoints.PaymentPage}?id={Uri.EscapeDataString(paymentId)}&lang={Uri.EscapeDataString(language)}";
    }

    /// <summary>Reads the current state of a payment.</summary>
    /// <param name="paymentId">The gateway's <c>PaymentID</c>.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The parsed state. Business outcomes are not thrown here: the caller maps them.</returns>
    /// <exception cref="AmeriabankApiException">The call failed on the transport or the answer was unreadable.</exception>
    public async Task<AmeriabankPaymentDetails> GetPaymentDetailsAsync(string paymentId, CancellationToken ct)
    {
        var body = CredentialedBody(paymentId);
        using var doc = await PostAsync(AmeriabankEndpoints.GetPaymentDetails, body, ct);
        var root = doc.RootElement;
        return new AmeriabankPaymentDetails(
            ResponseCode: AmeriabankJson.GetString(root, AmeriabankFields.ResponseCode),
            OrderStatus: AmeriabankJson.GetInt(root, AmeriabankFields.OrderStatus),
            PaymentState: AmeriabankJson.GetString(root, AmeriabankFields.PaymentState),
            Amount: AmeriabankJson.GetDecimal(root, AmeriabankFields.Amount),
            ApprovedAmount: AmeriabankJson.GetDecimal(root, AmeriabankFields.ApprovedAmount),
            DepositedAmount: AmeriabankJson.GetDecimal(root, AmeriabankFields.DepositedAmount),
            Currency: AmeriabankJson.GetString(root, AmeriabankFields.Currency),
            Rrn: AmeriabankJson.GetString(root, AmeriabankFields.Rrn),
            ApprovalCode: AmeriabankJson.GetString(root, AmeriabankFields.ApprovalCode),
            RefundedAmount: AmeriabankJson.GetDecimal(root, AmeriabankFields.RefundedAmount));
    }

    /// <summary>Refunds a captured payment, fully or partially.</summary>
    /// <param name="paymentId">The gateway's <c>PaymentID</c>.</param>
    /// <param name="amount">The amount to give back, in major units.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <exception cref="AmeriabankApiException">The gateway refused the refund or the call failed.</exception>
    public async Task RefundPaymentAsync(string paymentId, decimal amount, CancellationToken ct)
    {
        var body = CredentialedBody(paymentId);
        body[AmeriabankFields.Amount] = amount;
        using var doc = await PostAsync(AmeriabankEndpoints.RefundPayment, body, ct);
        ThrowUnlessApproved(doc.RootElement, AmeriabankEndpoints.RefundPayment);
        _logger.LogInformation(
            "Ameriabank refund accepted for gateway payment {PaymentId}, amount {Amount}", paymentId, amount);
    }

    /// <summary>Reverses a payment that is not settled yet, releasing the whole amount.</summary>
    /// <param name="paymentId">The gateway's <c>PaymentID</c>.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <exception cref="AmeriabankApiException">The gateway refused the reversal or the call failed.</exception>
    public async Task CancelPaymentAsync(string paymentId, CancellationToken ct)
    {
        using var doc = await PostAsync(AmeriabankEndpoints.CancelPayment, CredentialedBody(paymentId), ct);
        ThrowUnlessApproved(doc.RootElement, AmeriabankEndpoints.CancelPayment);
        _logger.LogInformation("Ameriabank payment {PaymentId} cancelled", paymentId);
    }

    /// <summary>
    /// Removes control characters and cuts the text to at most <see cref="MaxDescriptionLength"/> UTF-16 code units,
    /// never splitting a surrogate pair.
    /// </summary>
    /// <param name="description">The raw description, possibly <see langword="null"/>.</param>
    /// <returns>The cleaned text, or <see langword="null"/> when nothing is left.</returns>
    internal static string? SanitizeDescription(string? description)
    {
        if (string.IsNullOrWhiteSpace(description))
        {
            return null;
        }

        var cleaned = new string(description.Where(c => !char.IsControl(c)).ToArray()).Trim();
        if (cleaned.Length == 0)
        {
            return null;
        }

        if (cleaned.Length <= MaxDescriptionLength)
        {
            return cleaned;
        }

        // A cut between the two halves of a surrogate pair would leave a lone half, which is not valid text; step
        // back so the whole character is dropped instead.
        var end = char.IsHighSurrogate(cleaned[MaxDescriptionLength - 1]) ? MaxDescriptionLength - 1 : MaxDescriptionLength;
        return cleaned[..end];
    }

    /// <summary>Gets the environment address without a trailing slash.</summary>
    /// <returns>The base address.</returns>
    private string BaseUrl() => _options.BaseUrl.TrimEnd('/');

    /// <summary>Starts a request body with the payment id and the merchant credentials.</summary>
    /// <param name="paymentId">The gateway's <c>PaymentID</c>.</param>
    /// <returns>A body the caller may add members to.</returns>
    private Dictionary<string, object?> CredentialedBody(string paymentId)
    {
        return new Dictionary<string, object?>
        {
            [AmeriabankFields.PaymentId] = paymentId,
            [AmeriabankFields.Username] = _options.UserName,
            [AmeriabankFields.Password] = _options.Password,
        };
    }

    /// <summary>Throws unless an operation answer carries the success <c>ResponseCode</c>.</summary>
    /// <param name="root">The parsed answer.</param>
    /// <param name="endpoint">The operation, for the message and the log.</param>
    /// <exception cref="AmeriabankApiException">The code is missing or is not the success code.</exception>
    private void ThrowUnlessApproved(JsonElement root, string endpoint)
    {
        var code = AmeriabankJson.GetString(root, AmeriabankFields.ResponseCode);
        if (code == AmeriabankResponseCodes.OperationSuccess)
        {
            return;
        }

        LogRefusal(endpoint, code);
        throw new AmeriabankApiException(
            AmeriabankFailureKind.Gateway, $"{endpoint}: gateway answered {code ?? "no code"}.", code);
    }

    /// <summary>
    /// Logs a refusal by its response code only. The bank's own message text is a vendor response body and is neither
    /// logged nor put in the exception; the code is what an operator looks up in the bank's documentation.
    /// </summary>
    /// <param name="endpoint">The operation.</param>
    /// <param name="code">The response code, when there was one.</param>
    private void LogRefusal(string endpoint, string? code)
    {
        _logger.LogWarning("Ameriabank {Endpoint} answered code {Code}", endpoint, code);
    }

    /// <summary>
    /// Refuses a redirect. Every call carries the merchant credentials in its body, and a redirect (HTTP 307 and 308
    /// replay the body) would hand them to whatever address the answer names. The host does not follow redirects, so
    /// the answer reaches this code as it is and is refused here.
    /// </summary>
    /// <param name="endpoint">The operation, for the message.</param>
    /// <param name="response">The answer.</param>
    /// <exception cref="AmeriabankApiException">The answer is a redirect.</exception>
    private static void RefuseRedirect(string endpoint, HttpResponseMessage response)
    {
        var status = (int)response.StatusCode;
        if (status is >= RedirectStatusMin and <= RedirectStatusMax)
        {
            throw new AmeriabankApiException(
                AmeriabankFailureKind.Transport,
                $"{endpoint}: the gateway answered with a redirect (HTTP {status}), which is refused for a call that "
                + "carries credentials.");
        }
    }

    /// <summary>Maps a failure of the shared HTTP helper to the plugin's own exception, in one place.</summary>
    /// <param name="endpoint">The operation, for the message and the log.</param>
    /// <param name="fault">The helper's exception.</param>
    /// <returns>The exception to throw.</returns>
    private AmeriabankApiException ToApiException(string endpoint, PluginHttpException fault)
    {
        if (fault.Fault == PluginHttpFault.UnexpectedHost)
        {
            _logger.LogWarning(
                "Ameriabank {Endpoint} was redirected to another address; the answer is refused", endpoint);
        }

        var message = fault.Fault switch
        {
            PluginHttpFault.UnexpectedHost =>
                $"{endpoint}: the request was redirected to another address, which is refused for a call that "
                + "carries credentials.",
            PluginHttpFault.TooLarge => $"{endpoint}: the gateway answer was larger than the limit.",
            PluginHttpFault.TimedOut => $"{endpoint}: the request to the gateway timed out.",
            PluginHttpFault.Transport => $"{endpoint}: request to the gateway failed.",
            _ => throw new ArgumentOutOfRangeException(nameof(fault), fault.Fault, "Unknown HTTP fault."),
        };
        return new AmeriabankApiException(AmeriabankFailureKind.Transport, message, innerException: fault);
    }

    /// <summary>Posts a JSON body to an operation and parses the JSON answer.</summary>
    /// <param name="endpoint">The operation path below the base address.</param>
    /// <param name="body">The members to send.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The parsed answer; the caller owns its disposal.</returns>
    /// <exception cref="AmeriabankApiException">
    /// The request failed, timed out, was rejected for its credentials (HTTP 401), or the answer was not a JSON
    /// object. A cancellation the caller asked for through <paramref name="ct"/> propagates unchanged.
    /// </exception>
    private async Task<JsonDocument> PostAsync(string endpoint, Dictionary<string, object?> body, CancellationToken ct)
    {
        var url = new Uri($"{BaseUrl()}/{endpoint}");
        using var request = new HttpRequestMessage(HttpMethod.Post, url)
        {
            Content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, JsonMediaType),
        };

        try
        {
            using var response = await _pluginHttp.SendAsync(_http, request, RequestTimeout, ct);
            RefuseRedirect(endpoint, response);
            PluginHttp.EnsureFinalHost(response, url);
            var bytes = await _pluginHttp.ReadBoundedAsync(response, MaxResponseBytes, RequestTimeout, ct);

            if (response.StatusCode == HttpStatusCode.Unauthorized)
            {
                throw new AmeriabankApiException(
                    AmeriabankFailureKind.Unauthorized, $"{endpoint}: the gateway rejected the merchant credentials.");
            }

            JsonDocument doc;
            try
            {
                doc = JsonDocument.Parse(bytes);
            }
            catch (JsonException ex)
            {
                throw new AmeriabankApiException(
                    AmeriabankFailureKind.Transport,
                    $"{endpoint}: gateway answer was not valid JSON (HTTP {(int)response.StatusCode}).",
                    innerException: ex);
            }

            if (doc.RootElement.ValueKind != JsonValueKind.Object)
            {
                doc.Dispose();
                throw new AmeriabankApiException(
                    AmeriabankFailureKind.Transport,
                    $"{endpoint}: gateway answer was not a JSON object (HTTP {(int)response.StatusCode}).");
            }

            return doc;
        }
        catch (PluginHttpException ex)
        {
            throw ToApiException(endpoint, ex);
        }
    }
}
