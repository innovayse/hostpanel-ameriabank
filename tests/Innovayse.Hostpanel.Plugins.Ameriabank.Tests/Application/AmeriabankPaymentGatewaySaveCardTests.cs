using Hostpanel.Sdk.Plugins.Enums;
using Hostpanel.Sdk.Plugins.Payment;
using Hostpanel.Sdk.Plugins.StoredCredentials;
using Innovayse.Hostpanel.Plugins.Ameriabank.Tests.Fixtures;

namespace Innovayse.Hostpanel.Plugins.Ameriabank.Tests.Application;

/// <summary>Tests for saving the card within a payment: the card holder id on the payment and the saved method on its status.</summary>
public class AmeriabankPaymentGatewaySaveCardTests
{
    /// <summary>A payment id as the bank issues them.</summary>
    private const string PaymentId = "b7a1c2d3-0000-4000-8000-000000000001";

    /// <summary>The success answer of <c>InitPayment</c>.</summary>
    private const string InitOk = """{"PaymentID":"b7a1c2d3-0000-4000-8000-000000000001","ResponseCode":1}""";

    /// <summary>A deposited payment whose card the bank bound to a card holder.</summary>
    private const string PaidWithBinding =
        """
        {"ResponseCode":"00","OrderStatus":2,"DepositedAmount":1200.0,"Currency":"051","rrn":"77",
         "CardNumber":"411111******1111","ExpDate":"1230","CardHolderID":"client-7","BindingID":"bind-1"}
        """;

    /// <summary>Builds the instruction of a payment that asks to keep the card.</summary>
    /// <param name="save">Whether the payer ticked "save my card".</param>
    /// <param name="customerRef">The customer reference the host passes.</param>
    /// <returns>The instruction.</returns>
    private static PaymentInstruction Instruction(bool save, string? customerRef)
    {
        return new PaymentInstruction(
            "INV7-1755850000", 120000, "https://portal.example/result", "Invoice #7", null, save, customerRef);
    }

    /// <summary>A payment that saves the card sends the customer reference as the card holder id.</summary>
    [Fact]
    public async Task CreatePaymentAsync_WhenSavingTheCard_SendsTheCardHolderId()
    {
        var bank = new FakeHttpMessageHandler();
        bank.EnqueueJson(InitOk);

        await TestGateway.Create(bank).CreatePaymentAsync(Instruction(true, "client-7"), CancellationToken.None);

        Assert.Equal("client-7", bank.Requests[0].Json.GetProperty("CardHolderID").GetString());
    }

    /// <summary>A payment that does not save the card carries no card holder id, so the bank binds nothing.</summary>
    [Fact]
    public async Task CreatePaymentAsync_WhenNotSavingTheCard_SendsNoCardHolderId()
    {
        var bank = new FakeHttpMessageHandler();
        bank.EnqueueJson(InitOk);

        await TestGateway.Create(bank).CreatePaymentAsync(Instruction(false, "client-7"), CancellationToken.None);

        Assert.False(bank.Requests[0].Json.TryGetProperty("CardHolderID", out _));
    }

    /// <summary>A payment that saves the card without a customer reference is refused before the bank is called.</summary>
    /// <param name="customerRef">The missing or unusable reference.</param>
    [Theory]
    [InlineData(null)]
    [InlineData(" ")]
    [InlineData("client 7")]
    public async Task CreatePaymentAsync_WhenSavingWithoutAUsableCustomer_ThrowsBeforeCallingTheBank(string? customerRef)
    {
        var bank = new FakeHttpMessageHandler();

        await Assert.ThrowsAnyAsync<ArgumentException>(
            () => TestGateway.Create(bank).CreatePaymentAsync(Instruction(true, customerRef), CancellationToken.None));

        Assert.Empty(bank.Requests);
    }

    /// <summary>A paid payment whose card the bank bound reports the saved method with the card label and expiry.</summary>
    [Fact]
    public async Task GetStatusAsync_WhenPaidWithABinding_ReportsTheSavedMethod()
    {
        var bank = new FakeHttpMessageHandler();
        bank.EnqueueJson(PaidWithBinding);

        var status = await TestGateway.Create(bank).GetStatusAsync(PaymentId, CancellationToken.None);

        Assert.Equal(GatewayPaymentState.Paid, status.State);
        var method = Assert.IsType<SavedMethod>(status.SavedMethod);
        Assert.Equal("client-7", method.MethodRef);
        Assert.Equal("1111", method.Last4);
        Assert.Equal(12, method.ExpiryMonth);
        Assert.Equal(2030, method.ExpiryYear);
    }

    /// <summary>A paid payment with no binding reports no saved method.</summary>
    [Fact]
    public async Task GetStatusAsync_WhenPaidWithoutABinding_ReportsNoSavedMethod()
    {
        var bank = new FakeHttpMessageHandler();
        bank.EnqueueJson("""{"ResponseCode":"00","OrderStatus":2,"DepositedAmount":1200.0,"Currency":"051"}""");

        var status = await TestGateway.Create(bank).GetStatusAsync(PaymentId, CancellationToken.None);

        Assert.Equal(GatewayPaymentState.Paid, status.State);
        Assert.Null(status.SavedMethod);
    }

    /// <summary>A binding on a payment that is not paid is never reported.</summary>
    [Fact]
    public async Task GetStatusAsync_WhenNotPaid_ReportsNoSavedMethod()
    {
        var bank = new FakeHttpMessageHandler();
        bank.EnqueueJson("""{"ResponseCode":"00","OrderStatus":1,"CardHolderID":"client-7","BindingID":"bind-1"}""");

        var status = await TestGateway.Create(bank).GetStatusAsync(PaymentId, CancellationToken.None);

        Assert.Equal(GatewayPaymentState.Pending, status.State);
        Assert.Null(status.SavedMethod);
    }
}
