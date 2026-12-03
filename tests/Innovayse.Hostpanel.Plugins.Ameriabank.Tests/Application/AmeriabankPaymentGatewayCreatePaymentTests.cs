using Innovayse.Hostpanel.Plugins.Ameriabank.Domain.Enums;
using Innovayse.Hostpanel.Plugins.Ameriabank.Infrastructure.Exceptions;
using Innovayse.Hostpanel.Plugins.Ameriabank.Tests.Fixtures;
using Hostpanel.Sdk.Plugins.Payment;

namespace Innovayse.Hostpanel.Plugins.Ameriabank.Tests.Application;

/// <summary>Tests for registering a payment (<c>InitPayment</c>) and building the redirect.</summary>
public class AmeriabankPaymentGatewayCreatePaymentTests
{
    /// <summary>A payment id as the bank issues them.</summary>
    private const string PaymentId = "b7a1c2d3-0000-4000-8000-000000000001";

    /// <summary>The success answer of <c>InitPayment</c>.</summary>
    private const string InitOk = """{"PaymentID":"b7a1c2d3-0000-4000-8000-000000000001","ResponseCode":1,"ResponseMessage":"OK"}""";

    /// <summary>An instruction shaped like the one the host builds for invoice 7.</summary>
    private static readonly PaymentInstruction Instruction =
        new("INV7-1755850000", 120000, "https://portal.example/result?invoice=7", "Invoice #7", null);

    /// <summary>The request carries the credentials, the major-unit amount, the numeric order id and the redirect target.</summary>
    [Fact]
    public async Task CreatePaymentAsync_SendsInitPaymentWithMappedFields()
    {
        var bank = new FakeHttpMessageHandler();
        bank.EnqueueJson(InitOk);
        var gateway = TestGateway.Create(bank);

        await gateway.CreatePaymentAsync(Instruction, CancellationToken.None);

        var request = Assert.Single(bank.Requests);
        Assert.Equal(HttpMethod.Post, request.Method);
        Assert.Equal("https://servicestest.ameriabank.am/VPOS/api/VPOS/InitPayment", request.Uri.ToString());
        var body = request.Json;
        Assert.Equal("client-1", body.GetProperty("ClientID").GetString());
        Assert.Equal("api-user", body.GetProperty("Username").GetString());
        Assert.Equal(TestGateway.Password, body.GetProperty("Password").GetString());
        Assert.Equal(71755850000L, body.GetProperty("OrderID").GetInt64());
        Assert.Equal(1200.00m, body.GetProperty("Amount").GetDecimal());
        Assert.Equal("051", body.GetProperty("Currency").GetString());
        Assert.Equal("https://portal.example/result?invoice=7", body.GetProperty("BackURL").GetString());
        Assert.Equal((int)AmeriabankPaymentServiceType.OneStage, body.GetProperty("PaymentServiceType").GetInt32());
        Assert.Equal("Invoice #7", body.GetProperty("Description").GetString());
        Assert.Equal("INV7-1755850000", body.GetProperty("Opaque").GetString());
    }

    /// <summary>An invoice with a far deadline sends the longest timeout; one without a deadline sends none.</summary>
    [Fact]
    public async Task CreatePaymentAsync_SendsTheTimeoutOnlyForAnInvoiceWithADeadline()
    {
        var bank = new FakeHttpMessageHandler();
        bank.EnqueueJson(InitOk);
        bank.EnqueueJson(InitOk);
        var gateway = TestGateway.Create(bank);

        await gateway.CreatePaymentAsync(Instruction with { DueAt = DateTimeOffset.UtcNow.AddDays(7) }, CancellationToken.None);
        await gateway.CreatePaymentAsync(Instruction, CancellationToken.None);

        Assert.Equal(1200, bank.Requests[0].Json.GetProperty("Timeout").GetInt32());
        Assert.False(bank.Requests[1].Json.TryGetProperty("Timeout", out _));
    }

    /// <summary>The session holds the bank's payment id and the hosted page address of the test environment.</summary>
    [Fact]
    public async Task CreatePaymentAsync_ReturnsPaymentIdAndTestPageUrl()
    {
        var bank = new FakeHttpMessageHandler();
        bank.EnqueueJson(InitOk);
        var gateway = TestGateway.Create(bank);

        var session = await gateway.CreatePaymentAsync(Instruction, CancellationToken.None);

        Assert.Equal(PaymentId, session.GatewayOrderId);
        Assert.Equal($"https://servicestest.ameriabank.am/VPOS/Payments/Pay?id={PaymentId}&lang=am", session.RedirectUrl);
    }

    /// <summary>Switching test mode off sends the request to the live environment.</summary>
    [Fact]
    public async Task CreatePaymentAsync_InLiveMode_UsesTheLiveEnvironment()
    {
        var bank = new FakeHttpMessageHandler();
        bank.EnqueueJson(InitOk);
        var gateway = TestGateway.Create(bank, new Dictionary<string, string?> { ["testMode"] = "false" });

        var session = await gateway.CreatePaymentAsync(Instruction, CancellationToken.None);

        Assert.StartsWith("https://services.ameriabank.am/VPOS/", bank.Requests[0].Uri.ToString());
        Assert.StartsWith("https://services.ameriabank.am/VPOS/Payments/Pay?", session.RedirectUrl);
    }

    /// <summary>A switch nobody saved yet means the test environment, never the live one.</summary>
    [Fact]
    public async Task CreatePaymentAsync_WithoutTestModeSetting_UsesTheTestEnvironment()
    {
        var bank = new FakeHttpMessageHandler();
        bank.EnqueueJson(InitOk);
        var gateway = TestGateway.Create(bank, new Dictionary<string, string?> { ["testMode"] = null });

        await gateway.CreatePaymentAsync(Instruction, CancellationToken.None);

        Assert.StartsWith("https://servicestest.ameriabank.am/VPOS/", bank.Requests[0].Uri.ToString());
    }

    /// <summary>The configured currency is sent as the request currency.</summary>
    [Fact]
    public async Task CreatePaymentAsync_SendsTheConfiguredCurrency()
    {
        var bank = new FakeHttpMessageHandler();
        bank.EnqueueJson(InitOk);
        var gateway = TestGateway.Create(bank, new Dictionary<string, string?> { ["currency"] = "840" });

        await gateway.CreatePaymentAsync(Instruction, CancellationToken.None);

        Assert.Equal("840", bank.Requests[0].Json.GetProperty("Currency").GetString());
    }

    /// <summary>The host's ISO 639-1 language becomes the page's <c>lang</c> value; Armenian is <c>am</c>.</summary>
    /// <param name="hostLanguage">The language the host sent.</param>
    /// <param name="pageLanguage">The <c>lang</c> value expected on the page address.</param>
    [Theory]
    [InlineData("hy", "am")]
    [InlineData("ru", "ru")]
    [InlineData("en", "en")]
    [InlineData("fr", "en")]
    [InlineData(null, "am")]
    public async Task CreatePaymentAsync_MapsTheLanguage(string? hostLanguage, string pageLanguage)
    {
        var bank = new FakeHttpMessageHandler();
        bank.EnqueueJson(InitOk);
        var gateway = TestGateway.Create(bank);

        var session = await gateway.CreatePaymentAsync(Instruction with { Language = hostLanguage }, CancellationToken.None);

        Assert.EndsWith($"&lang={pageLanguage}", session.RedirectUrl);
    }

    /// <summary>A response code other than 1 is a refusal; the exception carries the code and not the bank's text.</summary>
    [Fact]
    public async Task CreatePaymentAsync_WhenTheBankRefuses_ThrowsWithTheCodeOnly()
    {
        var bank = new FakeHttpMessageHandler();
        bank.EnqueueJson("""{"PaymentID":null,"ResponseCode":20,"ResponseMessage":"Duplicate order secret-detail"}""");
        var gateway = TestGateway.Create(bank);

        var ex = await Assert.ThrowsAsync<AmeriabankApiException>(
            () => gateway.CreatePaymentAsync(Instruction, CancellationToken.None));

        Assert.Equal(AmeriabankFailureKind.Gateway, ex.Kind);
        Assert.Equal("20", ex.GatewayCode);
        Assert.DoesNotContain("secret-detail", ex.Message);
    }

    /// <summary>A success code with no payment id is unusable and is reported as a transport failure.</summary>
    [Fact]
    public async Task CreatePaymentAsync_WithoutPaymentId_Throws()
    {
        var bank = new FakeHttpMessageHandler();
        bank.EnqueueJson("""{"ResponseCode":1,"ResponseMessage":"OK"}""");
        var gateway = TestGateway.Create(bank);

        var ex = await Assert.ThrowsAsync<AmeriabankApiException>(
            () => gateway.CreatePaymentAsync(Instruction, CancellationToken.None));

        Assert.Equal(AmeriabankFailureKind.Transport, ex.Kind);
    }

    /// <summary>A return address that is not absolute https is refused before the bank is called.</summary>
    /// <param name="returnUrl">The return address the host passed.</param>
    /// <returns>A task that completes when the refusal has been checked.</returns>
    [Theory]
    [InlineData("http://portal.example/result")]
    [InlineData("//portal.example/result")]
    [InlineData("/result")]
    [InlineData("portal.example/result")]
    [InlineData("javascript:alert(1)")]
    [InlineData("https://user:pass@portal.example/result")]
    [InlineData("")]
    public async Task CreatePaymentAsync_WithAnUnusableReturnUrl_ThrowsBeforeCallingTheBank(string returnUrl)
    {
        var bank = new FakeHttpMessageHandler();
        var gateway = TestGateway.Create(bank);

        await Assert.ThrowsAsync<ArgumentException>(
            () => gateway.CreatePaymentAsync(Instruction with { ReturnUrl = returnUrl }, CancellationToken.None));

        Assert.Empty(bank.Requests);
    }

    /// <summary>An order number outside the host's format cannot become an <c>OrderID</c>, and nothing is sent.</summary>
    [Fact]
    public async Task CreatePaymentAsync_WithNonNumericOrderNumber_ThrowsBeforeCallingTheBank()
    {
        var bank = new FakeHttpMessageHandler();
        var gateway = TestGateway.Create(bank);

        await Assert.ThrowsAsync<ArgumentException>(
            () => gateway.CreatePaymentAsync(Instruction with { OrderNumber = "ABC" }, CancellationToken.None));

        Assert.Empty(bank.Requests);
    }

    /// <summary>A missing required setting stops the call before any request leaves.</summary>
    /// <param name="missingKey">The setting left out.</param>
    [Theory]
    [InlineData("clientId")]
    [InlineData("username")]
    [InlineData("password")]
    public async Task CreatePaymentAsync_WithoutRequiredSetting_ThrowsBeforeCallingTheBank(string missingKey)
    {
        var bank = new FakeHttpMessageHandler();
        var gateway = TestGateway.Create(bank, new Dictionary<string, string?> { [missingKey] = null });

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => gateway.CreatePaymentAsync(Instruction, CancellationToken.None));

        Assert.Contains(missingKey, ex.Message);
        Assert.Empty(bank.Requests);
    }

    /// <summary>The settlement currency defaults to AMD, follows the setting and refuses an unsupported value.</summary>
    [Fact]
    public void CurrencyCode_DefaultsToAmdFollowsTheSettingAndRejectsUnknownValues()
    {
        var bank = new FakeHttpMessageHandler();

        Assert.Equal("051", TestGateway.Create(bank).CurrencyCode);
        Assert.Equal("978", TestGateway.Create(bank, new Dictionary<string, string?> { ["currency"] = "978" }).CurrencyCode);
        Assert.Equal("840", TestGateway.Create(bank, new Dictionary<string, string?> { ["currency"] = "USD" }).CurrencyCode);
        Assert.Throws<InvalidOperationException>(
            () => TestGateway.Create(bank, new Dictionary<string, string?> { ["currency"] = "392" }).CurrencyCode);
    }

    /// <summary>A switch that is neither true nor false is a configuration error, not a silent live or test choice.</summary>
    [Fact]
    public async Task CreatePaymentAsync_WithMalformedTestMode_Throws()
    {
        var bank = new FakeHttpMessageHandler();
        var gateway = TestGateway.Create(bank, new Dictionary<string, string?> { ["testMode"] = "maybe" });

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => gateway.CreatePaymentAsync(Instruction, CancellationToken.None));

        Assert.Empty(bank.Requests);
    }
}
