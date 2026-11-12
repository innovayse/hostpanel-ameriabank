using Innovayse.Hostpanel.Plugins.Ameriabank.Domain.Enums;
using Innovayse.Hostpanel.Plugins.Ameriabank.Infrastructure.Exceptions;
using Innovayse.Hostpanel.Plugins.Ameriabank.Tests.Fixtures;
using Hostpanel.Sdk.Plugins.Enums;
using Hostpanel.Sdk.Plugins.Payment;

namespace Innovayse.Hostpanel.Plugins.Ameriabank.Tests.Application;

/// <summary>Tests for refunding (<c>RefundPayment</c>) and cancelling (<c>CancelPayment</c>) a payment.</summary>
public class AmeriabankPaymentGatewayRefundTests
{
    /// <summary>A payment id as the bank issues them.</summary>
    private const string PaymentId = "b7a1c2d3-0000-4000-8000-000000000001";

    /// <summary>The success answer of an operation.</summary>
    private const string Approved = """{"ResponseCode":"00","ResponseMessage":"OK","Opaque":null}""";

    /// <summary>A refund sends the amount in major units and returns the payment id as its reference.</summary>
    [Fact]
    public async Task RefundAsync_SendsMajorUnitAmountAndReturnsThePaymentId()
    {
        var bank = new FakeHttpMessageHandler();
        bank.EnqueueJson(Approved);
        var gateway = TestGateway.Create(bank);

        var reference = await gateway.RefundAsync(PaymentId, 50000, CancellationToken.None);

        Assert.Equal(PaymentId, reference);
        var request = Assert.Single(bank.Requests);
        Assert.Equal("https://servicestest.ameriabank.am/VPOS/api/VPOS/RefundPayment", request.Uri.ToString());
        var body = request.Json;
        Assert.Equal(PaymentId, body.GetProperty("PaymentID").GetString());
        Assert.Equal(500.00m, body.GetProperty("Amount").GetDecimal());
        Assert.Equal("api-user", body.GetProperty("Username").GetString());
        Assert.Equal(TestGateway.Password, body.GetProperty("Password").GetString());
    }

    /// <summary>A refusal throws with the code and without the bank's text.</summary>
    [Fact]
    public async Task RefundAsync_WhenTheBankRefuses_ThrowsWithTheCodeOnly()
    {
        var bank = new FakeHttpMessageHandler();
        bank.EnqueueJson("""{"ResponseCode":"55","ResponseMessage":"Refund not allowed secret-detail"}""");
        var gateway = TestGateway.Create(bank);

        var ex = await Assert.ThrowsAsync<AmeriabankApiException>(
            () => gateway.RefundAsync(PaymentId, 50000, CancellationToken.None));

        Assert.Equal(AmeriabankFailureKind.Gateway, ex.Kind);
        Assert.Equal("55", ex.GatewayCode);
        Assert.DoesNotContain("secret-detail", ex.Message);
    }

    /// <summary>A zero or negative refund is refused before the bank is asked.</summary>
    /// <param name="amountMinor">The refused amount.</param>
    [Theory]
    [InlineData(0)]
    [InlineData(-100)]
    public async Task RefundAsync_WithNonPositiveAmount_ThrowsBeforeCallingTheBank(long amountMinor)
    {
        var bank = new FakeHttpMessageHandler();
        var gateway = TestGateway.Create(bank);

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(
            () => gateway.RefundAsync(PaymentId, amountMinor, CancellationToken.None));

        Assert.Empty(bank.Requests);
    }

    /// <summary>The payment details answer of a payment with the given refunded total.</summary>
    /// <param name="refunded">The refunded total in major units.</param>
    /// <returns>The JSON text.</returns>
    private static string Details(string refunded) =>
        $$"""{"ResponseCode":"00","OrderStatus":2,"DepositedAmount":1000.00,"RefundedAmount":{{refunded}}}""";

    /// <summary>
    /// A refunded total that is present but not an exact amount (a fraction of a luma, or too large) cannot be compared
    /// with the refund: the call throws a transport failure with a fixed text and no refund request is sent.
    /// </summary>
    /// <param name="refunded">The refunded total in major units, as the bank wrote it.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData("10.505")]
    [InlineData("99999999999999999999")]
    public async Task RefundAsync_WithAnUnreadableRefundedTotal_ThrowsAndSendsNothing(string refunded)
    {
        var bank = new FakeHttpMessageHandler();
        bank.EnqueueJson(Details(refunded));
        IPaymentPlugin gateway = TestGateway.Create(bank);

        var ex = await Assert.ThrowsAsync<AmeriabankApiException>(
            () => gateway.RefundAsync(new RefundInstruction(PaymentId, 50000, "refund-1", 0), CancellationToken.None));

        Assert.Equal(AmeriabankFailureKind.Transport, ex.Kind);
        Assert.DoesNotContain(refunded, ex.Message, StringComparison.Ordinal);
        var request = Assert.Single(bank.Requests);
        Assert.EndsWith("api/VPOS/GetPaymentDetails", request.Uri.ToString());
    }

    /// <summary>
    /// A first partial refund reads the status, then sends the amount in major units and answers the payment id.
    /// </summary>
    [Fact]
    public async Task RefundAsync_WithInstruction_FirstPartial_IsSent()
    {
        var bank = new FakeHttpMessageHandler();
        bank.EnqueueJson(Details("0"));
        bank.EnqueueJson(Approved);
        IPaymentPlugin gateway = TestGateway.Create(bank);

        var reference = await gateway.RefundAsync(
            new RefundInstruction(PaymentId, 50000, "refund-1", 0), CancellationToken.None);

        Assert.Equal(PaymentId, reference);
        Assert.Equal(2, bank.Requests.Count);
        Assert.EndsWith("api/VPOS/GetPaymentDetails", bank.Requests[0].Uri.ToString());
        Assert.EndsWith("api/VPOS/RefundPayment", bank.Requests[1].Uri.ToString());
        Assert.Equal(500.00m, bank.Requests[1].Json.GetProperty("Amount").GetDecimal());
    }

    /// <summary>
    /// A second partial refund smaller than the first is sent: the bank's total is below the earlier total plus this
    /// amount.
    /// </summary>
    [Fact]
    public async Task RefundAsync_WithInstruction_SecondSmallerPartial_IsSent()
    {
        var bank = new FakeHttpMessageHandler();
        bank.EnqueueJson(Details("500.00"));
        bank.EnqueueJson(Approved);
        var gateway = TestGateway.Create(bank);

        await gateway.RefundAsync(new RefundInstruction(PaymentId, 10000, "refund-2", 50000), CancellationToken.None);

        Assert.Equal(2, bank.Requests.Count);
        Assert.Equal(100.00m, bank.Requests[1].Json.GetProperty("Amount").GetDecimal());
    }

    /// <summary>
    /// A retry whose refund the bank already applied is skipped and answers the payment id; nothing is refunded twice.
    /// </summary>
    [Fact]
    public async Task RefundAsync_WithInstruction_Retry_IsSkipped()
    {
        var bank = new FakeHttpMessageHandler();
        bank.EnqueueJson(Details("600.00"));
        var gateway = TestGateway.Create(bank);

        var reference = await gateway.RefundAsync(
            new RefundInstruction(PaymentId, 10000, "refund-2", 50000), CancellationToken.None);

        Assert.Equal(PaymentId, reference);
        var request = Assert.Single(bank.Requests);
        Assert.EndsWith("api/VPOS/GetPaymentDetails", request.Uri.ToString());
    }

    /// <summary>An answer with no refunded total counts as nothing refunded, so the refund is sent.</summary>
    [Fact]
    public async Task RefundAsync_WithInstruction_WithoutRefundedAmount_IsSent()
    {
        var bank = new FakeHttpMessageHandler();
        bank.EnqueueJson("""{"ResponseCode":"00","OrderStatus":2}""");
        bank.EnqueueJson(Approved);
        var gateway = TestGateway.Create(bank);

        await gateway.RefundAsync(new RefundInstruction(PaymentId, 100, "refund-1", 0), CancellationToken.None);

        Assert.Equal(2, bank.Requests.Count);
    }

    /// <summary>
    /// When the status cannot be read the refund is not sent blind, for a refused question and for a lost connection.
    /// </summary>
    [Fact]
    public async Task RefundAsync_WithInstruction_WhenStatusCannotBeRead_ThrowsWithoutRefunding()
    {
        var refused = new FakeHttpMessageHandler();
        refused.EnqueueJson("""{"ResponseCode":"31","ResponseMessage":"secret-detail"}""");
        var down = new FakeHttpMessageHandler();
        down.EnqueueFailure(new HttpRequestException("down"));

        var first = await Assert.ThrowsAsync<AmeriabankApiException>(
            () => TestGateway.Create(refused).RefundAsync(
                new RefundInstruction(PaymentId, 100, "refund-1", 0), CancellationToken.None));
        await Assert.ThrowsAsync<AmeriabankApiException>(
            () => TestGateway.Create(down).RefundAsync(
                new RefundInstruction(PaymentId, 100, "refund-1", 0), CancellationToken.None));

        Assert.Equal("31", first.GatewayCode);
        Assert.DoesNotContain("secret-detail", first.Message);
        Assert.Single(refused.Requests);
        Assert.Single(down.Requests);
    }

    /// <summary>The bank has no idempotency key, so the refund id is never put on the wire.</summary>
    [Fact]
    public async Task RefundAsync_WithInstruction_DoesNotSendTheRefundId()
    {
        var bank = new FakeHttpMessageHandler();
        bank.EnqueueJson(Details("0"));
        bank.EnqueueJson(Approved);
        var gateway = TestGateway.Create(bank);

        await gateway.RefundAsync(new RefundInstruction(PaymentId, 100, "refund-unique-77", 0), CancellationToken.None);

        Assert.All(bank.Requests, request => Assert.DoesNotContain("refund-unique-77", request.Body));
    }

    /// <summary>
    /// A refund instruction with no amount or a negative earlier total is refused before the bank is asked, and a null
    /// one is refused too.
    /// </summary>
    [Fact]
    public async Task RefundAsync_WithInstruction_RefusesBadInput()
    {
        var bank = new FakeHttpMessageHandler();
        var gateway = TestGateway.Create(bank);

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(
            () => gateway.RefundAsync(new RefundInstruction(PaymentId, 0, "refund-1", 0), CancellationToken.None));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(
            () => gateway.RefundAsync(new RefundInstruction(PaymentId, 100, "refund-1", -1), CancellationToken.None));
        await Assert.ThrowsAsync<ArgumentNullException>(() => gateway.RefundAsync(null!, CancellationToken.None));

        Assert.Empty(bank.Requests);
    }

    /// <summary>The gateway is the optional cancel capability the host looks for.</summary>
    [Fact]
    public void Gateway_ImplementsTheCancelCapability()
    {
        Assert.IsAssignableFrom<IPaymentCancelPlugin>(TestGateway.Create(new FakeHttpMessageHandler()));
    }

    /// <summary>
    /// A cancel sends the payment id and the credentials to <c>CancelPayment</c> and answers Cancelled.
    /// </summary>
    [Fact]
    public async Task CancelPaymentAsync_SendsCancelPaymentAndAnswersCancelled()
    {
        var bank = new FakeHttpMessageHandler();
        bank.EnqueueJson(Approved);
        var gateway = TestGateway.Create(bank);

        var result = await gateway.CancelPaymentAsync(PaymentId, CancellationToken.None);

        var request = Assert.Single(bank.Requests);
        Assert.Equal("https://servicestest.ameriabank.am/VPOS/api/VPOS/CancelPayment", request.Uri.ToString());
        Assert.Equal(PaymentId, request.Json.GetProperty("PaymentID").GetString());
        Assert.Equal(PaymentCancelOutcome.Cancelled, result.Outcome);
        Assert.Equal(PaymentId, result.GatewayReference);
    }

    /// <summary>
    /// A refused cancel for a payment the bank shows as reversed is the idempotent AlreadyCancelled, not a failure.
    /// </summary>
    [Fact]
    public async Task CancelPaymentAsync_WhenTheBankRefusesAReversedPayment_AnswersAlreadyCancelled()
    {
        var bank = new FakeHttpMessageHandler();
        bank.EnqueueJson("""{"ResponseCode":"31","ResponseMessage":"Already reversed"}""");
        bank.EnqueueJson("""{"ResponseCode":"00","OrderStatus":3}""");
        var gateway = TestGateway.Create(bank);

        var result = await gateway.CancelPaymentAsync(PaymentId, CancellationToken.None);

        Assert.Equal(PaymentCancelOutcome.AlreadyCancelled, result.Outcome);
        Assert.Equal(2, bank.Requests.Count);
        Assert.EndsWith("api/VPOS/GetPaymentDetails", bank.Requests[1].Uri.ToString());
    }

    /// <summary>
    /// A refused cancel for a payment that is already settled is a NotCancellable result, not an exception.
    /// </summary>
    /// <param name="orderStatus">The status the bank reports for the payment.</param>
    [Theory]
    [InlineData(2)]
    [InlineData(4)]
    [InlineData(6)]
    public async Task CancelPaymentAsync_WhenThePaymentCanNoLongerBeReversed_AnswersNotCancellable(int orderStatus)
    {
        var bank = new FakeHttpMessageHandler();
        bank.EnqueueJson("""{"ResponseCode":"31","ResponseMessage":"Already settled"}""");
        bank.EnqueueJson($$"""{"ResponseCode":"00","OrderStatus":{{orderStatus}}}""");
        var gateway = TestGateway.Create(bank);

        var result = await gateway.CancelPaymentAsync(PaymentId, CancellationToken.None);

        Assert.Equal(PaymentCancelOutcome.NotCancellable, result.Outcome);
        Assert.Null(result.GatewayReference);
    }

    /// <summary>
    /// A refusal for a payment that is still open is unexplained, so the original refusal is rethrown with its code.
    /// </summary>
    [Fact]
    public async Task CancelPaymentAsync_WhenTheRefusalIsUnexplained_Throws()
    {
        var bank = new FakeHttpMessageHandler();
        bank.EnqueueJson("""{"ResponseCode":"31","ResponseMessage":"Nope secret-detail"}""");
        bank.EnqueueJson("""{"ResponseCode":"00","OrderStatus":1}""");
        var gateway = TestGateway.Create(bank);

        var ex = await Assert.ThrowsAsync<AmeriabankApiException>(
            () => gateway.CancelPaymentAsync(PaymentId, CancellationToken.None));

        Assert.Equal("31", ex.GatewayCode);
        Assert.DoesNotContain("secret-detail", ex.Message);
    }

    /// <summary>A transport failure leaves the outcome unknown: it is thrown and the payment is not read.</summary>
    [Fact]
    public async Task CancelPaymentAsync_WhenTheBankIsUnreachable_Throws()
    {
        var bank = new FakeHttpMessageHandler();
        bank.EnqueueFailure(new HttpRequestException("down"));
        var gateway = TestGateway.Create(bank);

        var ex = await Assert.ThrowsAsync<AmeriabankApiException>(
            () => gateway.CancelPaymentAsync(PaymentId, CancellationToken.None));

        Assert.Equal(AmeriabankFailureKind.Transport, ex.Kind);
        Assert.Single(bank.Requests);
    }

    /// <summary>A blank payment id is refused before the bank is asked.</summary>
    [Fact]
    public async Task CancelPaymentAsync_WithBlankId_ThrowsBeforeCallingTheBank()
    {
        var bank = new FakeHttpMessageHandler();
        var gateway = TestGateway.Create(bank);

        await Assert.ThrowsAsync<ArgumentException>(() => gateway.CancelPaymentAsync(" ", CancellationToken.None));

        Assert.Empty(bank.Requests);
    }

    /// <summary>An answer with no response code is never read as approval.</summary>
    [Fact]
    public async Task RefundAsync_WithoutResponseCode_Throws()
    {
        var bank = new FakeHttpMessageHandler();
        bank.EnqueueJson("{}");
        var gateway = TestGateway.Create(bank);

        var ex = await Assert.ThrowsAsync<AmeriabankApiException>(
            () => gateway.RefundAsync(PaymentId, 100, CancellationToken.None));

        Assert.Null(ex.GatewayCode);
    }
}
