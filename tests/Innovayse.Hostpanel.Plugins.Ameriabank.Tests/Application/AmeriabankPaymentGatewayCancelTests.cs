using Innovayse.Hostpanel.Plugins.Ameriabank.Domain.Enums;
using Innovayse.Hostpanel.Plugins.Ameriabank.Infrastructure.Exceptions;
using Innovayse.Hostpanel.Plugins.Ameriabank.Tests.Fixtures;
using Hostpanel.Sdk.Plugins.Enums;
using Hostpanel.Sdk.Plugins.Payment;

namespace Innovayse.Hostpanel.Plugins.Ameriabank.Tests.Application;

/// <summary>Tests for cancelling (<c>CancelPayment</c>) a payment that is not settled yet.</summary>
public class AmeriabankPaymentGatewayCancelTests
{
    /// <summary>A payment id as the bank issues them.</summary>
    private const string PaymentId = "b7a1c2d3-0000-4000-8000-000000000001";

    /// <summary>The success answer of an operation.</summary>
    private const string Approved = """{"ResponseCode":"00","ResponseMessage":"OK","Opaque":null}""";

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
}
