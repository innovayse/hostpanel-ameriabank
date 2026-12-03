using Innovayse.Hostpanel.Plugins.Ameriabank.Domain.Enums;
using Innovayse.Hostpanel.Plugins.Ameriabank.Infrastructure.Exceptions;
using Innovayse.Hostpanel.Plugins.Ameriabank.Tests.Fixtures;
using Hostpanel.Sdk.Plugins.Enums;

namespace Innovayse.Hostpanel.Plugins.Ameriabank.Tests.Application;

/// <summary>Tests for confirming a payment through <c>GetPaymentDetails</c>.</summary>
public class AmeriabankPaymentGatewayStatusTests
{
    /// <summary>A payment id as the bank issues them.</summary>
    private const string PaymentId = "b7a1c2d3-0000-4000-8000-000000000001";

    /// <summary>Builds a details answer with the given status and response code.</summary>
    /// <param name="orderStatus">The <c>OrderStatus</c> text.</param>
    /// <param name="responseCode">The <c>ResponseCode</c> text.</param>
    /// <returns>The JSON body.</returns>
    private static string Details(string orderStatus, string responseCode = "00")
    {
        return $$"""
            {"ResponseCode":"{{responseCode}}","OrderStatus":"{{orderStatus}}","PaymentState":"x","Amount":1200.0,
            "ApprovedAmount":1200.0,"DepositedAmount":1200.0,"Currency":"051","rrn":"123456789012",
            "ApprovalCode":"A1B2C3"}
            """;
    }

    /// <summary>
    /// A deposited payment with code 00 is paid, with the transaction reference, amount and numeric currency.
    /// </summary>
    [Fact]
    public async Task GetStatusAsync_WhenDeposited_IsPaidWithAmountAndCurrency()
    {
        var bank = new FakeHttpMessageHandler();
        bank.EnqueueJson(Details("2"));
        var gateway = TestGateway.Create(bank);

        var status = await gateway.GetStatusAsync(PaymentId, CancellationToken.None);

        Assert.Equal(GatewayPaymentState.Paid, status.State);
        Assert.Equal("123456789012", status.TransactionId);
        Assert.Equal(120000L, status.AmountMinor);
        Assert.Equal("051", status.Currency);
        var request = Assert.Single(bank.Requests);
        Assert.Equal("https://servicestest.ameriabank.am/VPOS/api/VPOS/GetPaymentDetails", request.Uri.ToString());
        Assert.Equal(PaymentId, request.Json.GetProperty("PaymentID").GetString());
    }

    /// <summary>A currency the bank writes as letters is reported as the numeric code the host compares with.</summary>
    [Fact]
    public async Task GetStatusAsync_NormalisesAnAlphabeticCurrency()
    {
        var bank = new FakeHttpMessageHandler();
        bank.EnqueueJson("""{"ResponseCode":"00","OrderStatus":2,"DepositedAmount":10.5,"Currency":"USD"}""");
        var gateway = TestGateway.Create(bank);

        var status = await gateway.GetStatusAsync(PaymentId, CancellationToken.None);

        Assert.Equal("840", status.Currency);
        Assert.Equal(1050L, status.AmountMinor);
        Assert.Equal(PaymentId, status.TransactionId);
    }

    /// <summary>A payment that is registered, held or in 3-D Secure is still pending.</summary>
    /// <param name="orderStatus">The status the bank reports.</param>
    [Theory]
    [InlineData("0")]
    [InlineData("1")]
    [InlineData("5")]
    [InlineData("9")]
    public async Task GetStatusAsync_WhenNotFinished_IsPending(string orderStatus)
    {
        var bank = new FakeHttpMessageHandler();
        bank.EnqueueJson(Details(orderStatus));
        var gateway = TestGateway.Create(bank);

        var status = await gateway.GetStatusAsync(PaymentId, CancellationToken.None);

        Assert.Equal(GatewayPaymentState.Pending, status.State);
        Assert.Null(status.TransactionId);
    }

    /// <summary>A reversed payment is reported as reversed, whatever code accompanies it.</summary>
    [Fact]
    public async Task GetStatusAsync_WhenReversed_IsReversed()
    {
        var bank = new FakeHttpMessageHandler();
        bank.EnqueueJson(Details("3", "00"));
        var gateway = TestGateway.Create(bank);

        var status = await gateway.GetStatusAsync(PaymentId, CancellationToken.None);

        Assert.Equal(GatewayPaymentState.Reversed, status.State);
        Assert.Null(status.TransactionId);
    }

    /// <summary>A refunded or declined payment is declined, whatever code accompanies it.</summary>
    /// <param name="orderStatus">The status the bank reports.</param>
    /// <param name="responseCode">The response code that accompanies it.</param>
    [Theory]
    [InlineData("4", "00")]
    [InlineData("6", "51")]
    public async Task GetStatusAsync_WhenFailedOrReturned_IsDeclined(string orderStatus, string responseCode)
    {
        var bank = new FakeHttpMessageHandler();
        bank.EnqueueJson(Details(orderStatus, responseCode));
        var gateway = TestGateway.Create(bank);

        var status = await gateway.GetStatusAsync(PaymentId, CancellationToken.None);

        Assert.Equal(GatewayPaymentState.Declined, status.State);
        Assert.Null(status.TransactionId);
    }

    /// <summary>
    /// "Deposited" with a response code other than 00 contradicts itself and must never release the order.
    /// </summary>
    [Fact]
    public async Task GetStatusAsync_WhenDepositedWithAFailureCode_IsNotPaid()
    {
        var bank = new FakeHttpMessageHandler();
        bank.EnqueueJson(Details("2", "05"));
        var gateway = TestGateway.Create(bank);

        var status = await gateway.GetStatusAsync(PaymentId, CancellationToken.None);

        Assert.Equal(GatewayPaymentState.Pending, status.State);
    }

    /// <summary>
    /// A deposited payment whose answer states no positive deposited or approved amount (a registered amount alone does
    /// not count, or one finer than a luma) or no currency the plugin charges in is held as pending with a warning,
    /// never paid: the registered figure is what was asked for, not what the bank took, and the host skips its checks
    /// for a missing value.
    /// </summary>
    /// <param name="body">The details answer.</param>
    /// <param name="reason">A part of the reason the warning gives.</param>
    [Theory]
    [InlineData(
        """
        {"ResponseCode":"00","OrderStatus":2,"Amount":1200.0,"DepositedAmount":0,"ApprovedAmount":0,
        "Currency":"051","rrn":"123456789012"}
        """,
        "deposited amount")]
    [InlineData("""{"ResponseCode":"00","OrderStatus":2,"Currency":"051","rrn":"123456789012"}""", "deposited amount")]
    [InlineData("""{"ResponseCode":"00","OrderStatus":2,"DepositedAmount":-5,"Currency":"051"}""", "deposited amount")]
    [InlineData(
        """{"ResponseCode":"00","OrderStatus":2,"DepositedAmount":1200.0,"rrn":"123456789012"}""",
        "deposited currency")]
    [InlineData(
        """{"ResponseCode":"00","OrderStatus":2,"DepositedAmount":1200.0,"Currency":"XXX"}""",
        "deposited currency")]
    [InlineData(
        """{"ResponseCode":"00","OrderStatus":2,"DepositedAmount":10.505,"Currency":"051"}""",
        "deposited amount")]
    [InlineData("""{"ResponseCode":"00","OrderStatus":2,"Amount":1200.0,"Currency":"051"}""", "deposited amount")]
    public async Task GetStatusAsync_WhenDepositedWithoutWhatTheHostChecks_IsPending(string body, string reason)
    {
        var bank = new FakeHttpMessageHandler();
        bank.EnqueueJson(body);
        var log = new RecordingLogger();
        var gateway = TestGateway.Create(bank, log: log);

        var status = await gateway.GetStatusAsync(PaymentId, CancellationToken.None);

        Assert.Equal(GatewayPaymentState.Pending, status.State);
        Assert.Null(status.TransactionId);
        Assert.Null(status.AmountMinor);
        Assert.Null(status.Currency);
        Assert.Single(
            log.Messages,
            message => message.Contains("held as pending", StringComparison.Ordinal)
                && message.Contains(reason, StringComparison.Ordinal));
    }

    /// <summary>A valid deposited payment is paid and logs no warning.</summary>
    [Fact]
    public async Task GetStatusAsync_WhenDepositedWithAmountAndCurrency_LogsNoWarning()
    {
        var bank = new FakeHttpMessageHandler();
        bank.EnqueueJson(Details("2"));
        var log = new RecordingLogger();
        var gateway = TestGateway.Create(bank, log: log);

        var status = await gateway.GetStatusAsync(PaymentId, CancellationToken.None);

        Assert.Equal(GatewayPaymentState.Paid, status.State);
        Assert.DoesNotContain(log.Messages, message => message.Contains("held as pending", StringComparison.Ordinal));
    }

    /// <summary>With no deposited amount the approved one is reported.</summary>
    [Fact]
    public async Task GetStatusAsync_WhenPaidWithOnlyAnApprovedAmount_ReportsTheApprovedAmount()
    {
        var bank = new FakeHttpMessageHandler();
        bank.EnqueueJson(
            """{"ResponseCode":"00","OrderStatus":2,"Amount":1200.0,"ApprovedAmount":1100.5,"Currency":"051"}""");
        var gateway = TestGateway.Create(bank);

        var status = await gateway.GetStatusAsync(PaymentId, CancellationToken.None);

        Assert.Equal(110050L, status.AmountMinor);
    }

    /// <summary>An answer with no status and code 00 is a payment still being set up.</summary>
    [Fact]
    public async Task GetStatusAsync_WithNoStatusAndApprovedCode_IsPending()
    {
        var bank = new FakeHttpMessageHandler();
        bank.EnqueueJson("""{"ResponseCode":"00"}""");
        var gateway = TestGateway.Create(bank);

        var status = await gateway.GetStatusAsync(PaymentId, CancellationToken.None);

        Assert.Equal(GatewayPaymentState.Pending, status.State);
    }

    /// <summary>
    /// An answer with no status and an error code is the bank refusing the question, which is thrown, not read as
    /// unpaid.
    /// </summary>
    [Fact]
    public async Task GetStatusAsync_WithNoStatusAndErrorCode_Throws()
    {
        var bank = new FakeHttpMessageHandler();
        bank.EnqueueJson("""{"ResponseCode":"12","ResponseMessage":"Unknown payment"}""");
        var gateway = TestGateway.Create(bank);

        var ex = await Assert.ThrowsAsync<AmeriabankApiException>(
            () => gateway.GetStatusAsync(PaymentId, CancellationToken.None));

        Assert.Equal(AmeriabankFailureKind.Gateway, ex.Kind);
        Assert.Equal("12", ex.GatewayCode);
    }

    /// <summary>The raw status carries both the status and the code, for diagnostics.</summary>
    [Fact]
    public async Task GetStatusAsync_ReportsTheRawStatus()
    {
        var bank = new FakeHttpMessageHandler();
        bank.EnqueueJson(Details("6", "51"));
        var gateway = TestGateway.Create(bank);

        var status = await gateway.GetStatusAsync(PaymentId, CancellationToken.None);

        Assert.Equal("orderStatus:6;responseCode:51", status.RawStatus);
    }
}
