using System.Net;
using Hostpanel.Sdk.Plugins.Enums;
using Hostpanel.Sdk.Plugins.Http;
using Innovayse.Hostpanel.Plugins.Ameriabank.Domain;
using Innovayse.Hostpanel.Plugins.Ameriabank.Domain.Enums;
using Innovayse.Hostpanel.Plugins.Ameriabank.Infrastructure;
using Innovayse.Hostpanel.Plugins.Ameriabank.Infrastructure.Configuration;
using Innovayse.Hostpanel.Plugins.Ameriabank.Infrastructure.Exceptions;
using Innovayse.Hostpanel.Plugins.Ameriabank.Tests.Fixtures;
using Microsoft.Extensions.Logging.Abstractions;

namespace Innovayse.Hostpanel.Plugins.Ameriabank.Tests.Infrastructure;

/// <summary>Tests for the low-level client: transport failures, rejected credentials and what never leaks.</summary>
public class AmeriabankApiClientTests
{
    /// <summary>A payment id as the bank issues them.</summary>
    private const string PaymentId = "b7a1c2d3-0000-4000-8000-000000000001";

    /// <summary>Builds a client over the fake bank.</summary>
    /// <param name="bank">The fake bank.</param>
    /// <returns>The client under test.</returns>
    private static AmeriabankApiClient CreateClient(FakeHttpMessageHandler bank)
    {
        var options = new AmeriabankClientOptions(
            AmeriabankEndpoints.TestBaseUrl + "/", "client-1", "api-user", TestGateway.Password);
        return new AmeriabankApiClient(
            new HttpClient(bank), new PluginHttp(TimeProvider.System), options, NullLogger.Instance);
    }

    /// <summary>HTTP 401 means the credentials were rejected: a configuration error, reported as such, with no password in it.</summary>
    [Fact]
    public async Task GetPaymentDetailsAsync_On401_ThrowsUnauthorizedWithoutThePassword()
    {
        var bank = new FakeHttpMessageHandler();
        bank.EnqueueText("denied", HttpStatusCode.Unauthorized);

        var ex = await Assert.ThrowsAsync<AmeriabankApiException>(
            () => CreateClient(bank).GetPaymentDetailsAsync(PaymentId, CancellationToken.None));

        Assert.Equal(AmeriabankFailureKind.Unauthorized, ex.Kind);
        Assert.DoesNotContain(TestGateway.Password, ex.Message);
    }

    /// <summary>An error page instead of JSON is a transport failure that names the HTTP status.</summary>
    [Fact]
    public async Task GetPaymentDetailsAsync_OnNonJsonBody_ThrowsTransport()
    {
        var bank = new FakeHttpMessageHandler();
        bank.EnqueueText("<html>Bad gateway</html>", HttpStatusCode.BadGateway);

        var ex = await Assert.ThrowsAsync<AmeriabankApiException>(
            () => CreateClient(bank).GetPaymentDetailsAsync(PaymentId, CancellationToken.None));

        Assert.Equal(AmeriabankFailureKind.Transport, ex.Kind);
        Assert.Contains("502", ex.Message);
    }

    /// <summary>A JSON answer that is not an object cannot be read and is a transport failure.</summary>
    [Fact]
    public async Task GetPaymentDetailsAsync_OnJsonArray_ThrowsTransport()
    {
        var bank = new FakeHttpMessageHandler();
        bank.EnqueueJson("[1,2]");

        var ex = await Assert.ThrowsAsync<AmeriabankApiException>(
            () => CreateClient(bank).GetPaymentDetailsAsync(PaymentId, CancellationToken.None));

        Assert.Equal(AmeriabankFailureKind.Transport, ex.Kind);
    }

    /// <summary>
    /// A dropped connection is a transport failure whose cause is the helper's fault, and the original message, which
    /// can carry the address, is not repeated.
    /// </summary>
    [Fact]
    public async Task GetPaymentDetailsAsync_OnConnectionFailure_ThrowsTransportWithoutTheOriginalMessage()
    {
        var bank = new FakeHttpMessageHandler();
        bank.EnqueueFailure(new HttpRequestException("connection reset by servicestest.ameriabank.am"));

        var ex = await Assert.ThrowsAsync<AmeriabankApiException>(
            () => CreateClient(bank).GetPaymentDetailsAsync(PaymentId, CancellationToken.None));

        Assert.Equal(AmeriabankFailureKind.Transport, ex.Kind);
        var fault = Assert.IsType<PluginHttpException>(ex.InnerException);
        Assert.Equal(PluginHttpFault.Transport, fault.Fault);
        Assert.DoesNotContain("servicestest", ex.Message);
    }

    /// <summary>An answer larger than the limit is refused as a transport failure, without reading it.</summary>
    [Fact]
    public async Task GetPaymentDetailsAsync_OnAnOversizedAnswer_ThrowsTransport()
    {
        var bank = new FakeHttpMessageHandler();
        bank.EnqueueText(new string('x', (1024 * 1024) + 1), HttpStatusCode.OK);

        var ex = await Assert.ThrowsAsync<AmeriabankApiException>(
            () => CreateClient(bank).GetPaymentDetailsAsync(PaymentId, CancellationToken.None));

        Assert.Equal(AmeriabankFailureKind.Transport, ex.Kind);
        var fault = Assert.IsType<PluginHttpException>(ex.InnerException);
        Assert.Equal(PluginHttpFault.TooLarge, fault.Fault);
    }

    /// <summary>
    /// The client the host gives a plugin returns a redirect answer as it is: the contract the redirect refusal of
    /// this plugin relies on.
    /// </summary>
    /// <returns>A task that completes when the contract check passed.</returns>
    [Fact]
    public Task HostClient_DoesNotFollowARedirect()
    {
        return PluginHttpContract.AssertRedirectIsNotFollowedAsync(
            () => new HttpClient(new HttpClientHandler { AllowAutoRedirect = false }));
    }

    /// <summary>The HTTP client's own timeout is a transport failure, not a cancellation by the caller.</summary>
    [Fact]
    public async Task GetPaymentDetailsAsync_OnClientTimeout_ThrowsTransport()
    {
        var bank = new FakeHttpMessageHandler();
        bank.EnqueueFailure(new TaskCanceledException("timed out"));

        var ex = await Assert.ThrowsAsync<AmeriabankApiException>(
            () => CreateClient(bank).GetPaymentDetailsAsync(PaymentId, CancellationToken.None));

        Assert.Equal(AmeriabankFailureKind.Transport, ex.Kind);
    }

    /// <summary>A cancellation the caller asked for is not hidden behind the client's exception.</summary>
    [Fact]
    public async Task GetPaymentDetailsAsync_WhenCallerCancels_PropagatesTheCancellation()
    {
        var bank = new FakeHttpMessageHandler();
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => CreateClient(bank).GetPaymentDetailsAsync(PaymentId, cts.Token));
    }

    /// <summary>A redirect answer is refused, with no attempt to read it as an answer from the bank.</summary>
    /// <param name="status">The redirect status the bank answered with.</param>
    /// <returns>A task that completes when the refusal has been checked.</returns>
    [Theory]
    [InlineData(HttpStatusCode.MovedPermanently)]
    [InlineData(HttpStatusCode.Found)]
    [InlineData(HttpStatusCode.TemporaryRedirect)]
    [InlineData(HttpStatusCode.PermanentRedirect)]
    public async Task GetPaymentDetailsAsync_OnARedirect_ThrowsTransportWithoutFollowingIt(HttpStatusCode status)
    {
        var bank = new FakeHttpMessageHandler();
        bank.EnqueueRedirect(status, "https://elsewhere.example/VPOS/api/VPOS/GetPaymentDetails");

        var ex = await Assert.ThrowsAsync<AmeriabankApiException>(
            () => CreateClient(bank).GetPaymentDetailsAsync(PaymentId, CancellationToken.None));

        Assert.Equal(AmeriabankFailureKind.Transport, ex.Kind);
        Assert.Contains("redirect", ex.Message);
        Assert.DoesNotContain("elsewhere.example", ex.Message);
        Assert.Single(bank.Requests);
    }

    /// <summary>
    /// An answer that came from another address than the one posted to (a handler that followed a redirect) is
    /// refused, because it is not the bank's answer to this request.
    /// </summary>
    [Fact]
    public async Task GetPaymentDetailsAsync_WhenTheHandlerFollowedARedirect_ThrowsTransport()
    {
        var bank = new FakeHttpMessageHandler();
        bank.EnqueueFollowedRedirect("""{"ResponseCode":"00","OrderStatus":2}""", new Uri("https://elsewhere.example/answer"));

        var ex = await Assert.ThrowsAsync<AmeriabankApiException>(
            () => CreateClient(bank).GetPaymentDetailsAsync(PaymentId, CancellationToken.None));

        Assert.Equal(AmeriabankFailureKind.Transport, ex.Kind);
        Assert.DoesNotContain("elsewhere.example", ex.Message);
    }

    /// <summary>A refusal is logged by its response code alone: the bank's message text appears in no log line.</summary>
    [Fact]
    public async Task InitPaymentAsync_WhenRefused_LogsTheCodeButNotTheBankMessage()
    {
        var bank = new FakeHttpMessageHandler();
        bank.EnqueueJson("""{"PaymentID":null,"ResponseCode":20,"ResponseMessage":"Duplicate order secret-detail"}""");
        var logger = new RecordingLogger();
        var options = new AmeriabankClientOptions(AmeriabankEndpoints.TestBaseUrl, "client-1", "api-user", TestGateway.Password);
        var client = new AmeriabankApiClient(
            new HttpClient(bank), new PluginHttp(TimeProvider.System), options, logger);

        await Assert.ThrowsAsync<AmeriabankApiException>(
            () => client.InitPaymentAsync(
                new AmeriabankInitRequest(5, 10m, "051", "https://portal.example/back", null, null), CancellationToken.None));

        var line = Assert.Single(logger.Messages);
        Assert.Contains("20", line);
        Assert.DoesNotContain("secret-detail", line);
        Assert.DoesNotContain(TestGateway.Password, line);
    }

    /// <summary>A trailing slash on the base address does not double up in the request address.</summary>
    [Fact]
    public async Task GetPaymentDetailsAsync_TrimsTheTrailingSlashOfTheBaseAddress()
    {
        var bank = new FakeHttpMessageHandler();
        bank.EnqueueJson("""{"ResponseCode":"00","OrderStatus":0}""");

        await CreateClient(bank).GetPaymentDetailsAsync(PaymentId, CancellationToken.None);

        Assert.Equal("https://servicestest.ameriabank.am/VPOS/api/VPOS/GetPaymentDetails", bank.Requests[0].Uri.ToString());
    }

    /// <summary>Numbers sent as text and member names in another case still read.</summary>
    [Fact]
    public async Task GetPaymentDetailsAsync_ReadsNumbersAsTextAndIgnoresMemberCase()
    {
        var bank = new FakeHttpMessageHandler();
        bank.EnqueueJson("""{"responsecode":"00","ORDERSTATUS":"2","DepositedAmount":"12.50","RRN":"77"}""");

        var details = await CreateClient(bank).GetPaymentDetailsAsync(PaymentId, CancellationToken.None);

        Assert.Equal("00", details.ResponseCode);
        Assert.Equal(2, details.OrderStatus);
        Assert.Equal(12.50m, details.DepositedAmount);
        Assert.Equal("77", details.Rrn);
    }

    /// <summary>The options print without the password, so a log line can carry them.</summary>
    [Fact]
    public void ClientOptions_ToString_OmitsThePassword()
    {
        var options = new AmeriabankClientOptions(AmeriabankEndpoints.TestBaseUrl, "client-1", "api-user", TestGateway.Password);

        var text = options.ToString();

        Assert.DoesNotContain(TestGateway.Password, text);
        Assert.Contains("api-user", text);
    }

    /// <summary>Control characters are stripped and a long text is cut to the conservative limit.</summary>
    [Fact]
    public void SanitizeDescription_StripsControlCharactersAndTruncates()
    {
        Assert.Null(AmeriabankApiClient.SanitizeDescription(null));
        Assert.Null(AmeriabankApiClient.SanitizeDescription("   "));
        Assert.Null(AmeriabankApiClient.SanitizeDescription("\r\n\t"));
        Assert.Equal("Invoice 7", AmeriabankApiClient.SanitizeDescription("Invoice\r\n 7\t"));
        Assert.Equal(99, AmeriabankApiClient.SanitizeDescription(new string('x', 300))!.Length);
    }

    /// <summary>A cut at the limit never splits a surrogate pair: the whole character is dropped instead.</summary>
    [Fact]
    public void SanitizeDescription_DoesNotSplitASurrogatePair()
    {
        var text = new string('x', 98) + "\uD83D\uDE00" + "tail";

        var cleaned = AmeriabankApiClient.SanitizeDescription(text);

        Assert.Equal(new string('x', 98), cleaned);
        Assert.False(char.IsHighSurrogate(cleaned![^1]));
    }

    /// <summary>A pair that ends exactly at the limit is kept whole.</summary>
    [Fact]
    public void SanitizeDescription_KeepsAPairThatEndsAtTheLimit()
    {
        var text = new string('x', 97) + "\uD83D\uDE00" + "tail";

        var cleaned = AmeriabankApiClient.SanitizeDescription(text);

        Assert.Equal(99, cleaned!.Length);
        Assert.True(char.IsLowSurrogate(cleaned[^1]));
    }

    /// <summary>A description with only control characters is left out of the request instead of sent empty.</summary>
    [Fact]
    public async Task InitPaymentAsync_OmitsAnEmptyDescriptionAndOpaque()
    {
        var bank = new FakeHttpMessageHandler();
        bank.EnqueueJson("""{"PaymentID":"p-1","ResponseCode":1}""");

        await CreateClient(bank).InitPaymentAsync(
            new AmeriabankInitRequest(5, 10m, "051", "https://portal.example/back", "\r\n", null), CancellationToken.None);

        var body = bank.Requests[0].Json;
        Assert.False(body.TryGetProperty("Description", out _));
        Assert.False(body.TryGetProperty("Opaque", out _));
    }
}
