using Hostpanel.Sdk.Plugins.Enums;
using Hostpanel.Sdk.Plugins.StoredCredentials;
using Innovayse.Hostpanel.Plugins.Ameriabank.Infrastructure.Exceptions;
using Innovayse.Hostpanel.Plugins.Ameriabank.Tests.Fixtures;

namespace Innovayse.Hostpanel.Plugins.Ameriabank.Tests.Application;

/// <summary>Tests for the stored card operations: listing, removing, charging and finding a charge.</summary>
public class AmeriabankPaymentGatewayStoredCredentialTests
{
    /// <summary>A payment id as the bank issues them.</summary>
    private const string PaymentId = "b7a1c2d3-0000-4000-8000-000000000009";

    /// <summary>The answer of <c>GetPaymentId</c> for an order the bank has never seen.</summary>
    private const string NoPayment = """{"PaymentId":null,"ResponseCode":"12","ResponseMessage":"Unknown order"}""";

    /// <summary>The answer of <c>GetPaymentId</c> for an order that was charged.</summary>
    private const string KnownPayment = """{"PaymentId":"b7a1c2d3-0000-4000-8000-000000000009","ResponseCode":"00"}""";

    /// <summary>The answer of <c>MakeBindingPayment</c> that registered a payment.</summary>
    private const string ChargeAccepted = """{"PaymentID":"b7a1c2d3-0000-4000-8000-000000000009","ResponseCode":"00"}""";

    /// <summary>The details of a deposited stored charge.</summary>
    private const string Deposited =
        """{"ResponseCode":"00","OrderStatus":2,"DepositedAmount":1200.0,"Currency":"051","rrn":"88"}""";

    /// <summary>The answer of <c>GetBindings</c> with the card of two card holders, one of them inactive.</summary>
    private const string Bindings =
        """
        {"ResponseCode":"00","ResponseMessage":"OK","CardBindingFileds":[
          {"CardHolderID":"client-7","CardPan":"411111******1111","ExpDate":"1230","IsAvtive":true},
          {"CardHolderID":"client-8","CardPan":"411111******2222","ExpDate":"1231","IsAvtive":true},
          {"CardHolderID":"client-9","CardPan":"411111******3333","ExpDate":"1232","IsAvtive":false}]}
        """;

    /// <summary>Builds the instruction of a stored charge of 1200.00.</summary>
    /// <param name="key">The idempotency key.</param>
    /// <returns>The instruction.</returns>
    private static StoredChargeInstruction Charge(string key = "key-1")
    {
        return new StoredChargeInstruction(
            "client-7", "client-7", 120000, "051", "INV-7", key, "https://portal.example/return");
    }

    /// <summary>The gateway is the optional stored credential capability the host looks for.</summary>
    [Fact]
    public void Gateway_ImplementsTheStoredCredentialCapability()
    {
        Assert.IsAssignableFrom<IStoredCredentialPlugin>(TestGateway.Create(new FakeHttpMessageHandler()));
    }

    /// <summary>The customer is the card holder id derived from the client reference, with no call to the bank.</summary>
    [Fact]
    public async Task EnsureCustomerAsync_AnswersTheClientReferenceWithoutCallingTheBank()
    {
        var bank = new FakeHttpMessageHandler();
        var context = new CredentialCustomerContext("client-7", "a@example.com", "A");

        var customer = await TestGateway.Create(bank).EnsureCustomerAsync(context, CancellationToken.None);

        Assert.Equal("client-7", customer.CustomerRef);
        Assert.Empty(bank.Requests);
    }

    /// <summary>A card cannot be saved on its own, so starting a save is refused.</summary>
    [Fact]
    public async Task BeginSaveMethodAsync_IsNotSupported()
    {
        var gateway = TestGateway.Create(new FakeHttpMessageHandler());

        await Assert.ThrowsAsync<NotSupportedException>(
            () => gateway.BeginSaveMethodAsync(new SaveMethodContext("client-7", "https://portal.example/r"), CancellationToken.None));
    }

    /// <summary>Completing any session answers "not saved" and never throws, the same on every call.</summary>
    [Fact]
    public async Task CompleteSaveMethodAsync_AnswersNotSavedIdempotently()
    {
        var gateway = TestGateway.Create(new FakeHttpMessageHandler());

        var result = await StoredCredentialContract.AssertCompleteSaveMethodIsIdempotentAsync(
            gateway, "any-session", 3, CancellationToken.None);

        Assert.False(result.Saved);
        Assert.Null(result.Method);
    }

    /// <summary>Only the active binding of the asked card holder is listed, as the default method.</summary>
    [Fact]
    public async Task ListMethodsAsync_ListsTheActiveBindingOfTheCardHolder()
    {
        var bank = new FakeHttpMessageHandler();
        bank.EnqueueJson(Bindings);

        var methods = await TestGateway.Create(bank).ListMethodsAsync("client-7", CancellationToken.None);

        var method = Assert.Single(methods);
        Assert.Equal("client-7", method.MethodRef);
        Assert.Equal("1111", method.Last4);
        Assert.True(method.IsDefault);
        Assert.EndsWith("api/VPOS/GetBindings", Assert.Single(bank.Requests).Uri.ToString());
    }

    /// <summary>An inactive binding is not offered.</summary>
    [Fact]
    public async Task ListMethodsAsync_SkipsAnInactiveBinding()
    {
        var bank = new FakeHttpMessageHandler();
        bank.EnqueueJson(Bindings);

        var methods = await TestGateway.Create(bank).ListMethodsAsync("client-9", CancellationToken.None);

        Assert.Empty(methods);
    }

    /// <summary>Removing the method deactivates the binding of the card holder.</summary>
    [Fact]
    public async Task RemoveMethodAsync_DeactivatesTheBinding()
    {
        var bank = new FakeHttpMessageHandler();
        bank.EnqueueJson("""{"ResponseCode":"00","CardHolderID":"client-7"}""");

        await TestGateway.Create(bank).RemoveMethodAsync("client-7", "client-7", CancellationToken.None);

        var request = Assert.Single(bank.Requests);
        Assert.EndsWith("api/VPOS/DeactivateBinding", request.Uri.ToString());
        Assert.Equal("client-7", request.Json.GetProperty("CardHolderID").GetString());
    }

    /// <summary>A method that is not the customer's own is refused before the bank is called.</summary>
    [Fact]
    public async Task RemoveMethodAsync_WithAnotherCardHoldersMethod_ThrowsBeforeCallingTheBank()
    {
        var bank = new FakeHttpMessageHandler();

        await Assert.ThrowsAsync<ArgumentException>(
            () => TestGateway.Create(bank).RemoveMethodAsync("client-7", "client-8", CancellationToken.None));

        Assert.Empty(bank.Requests);
    }

    /// <summary>Making the only binding the default sends nothing and succeeds while the binding is active.</summary>
    [Fact]
    public async Task SetDefaultMethodAsync_WithAnActiveBinding_Succeeds()
    {
        var bank = new FakeHttpMessageHandler();
        bank.EnqueueJson(Bindings);

        await TestGateway.Create(bank).SetDefaultMethodAsync("client-7", "client-7", CancellationToken.None);

        Assert.EndsWith("api/VPOS/GetBindings", Assert.Single(bank.Requests).Uri.ToString());
    }

    /// <summary>A card holder with no active binding cannot have a default.</summary>
    [Fact]
    public async Task SetDefaultMethodAsync_WithoutAnActiveBinding_Throws()
    {
        var bank = new FakeHttpMessageHandler();
        bank.EnqueueJson(Bindings);

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => TestGateway.Create(bank).SetDefaultMethodAsync("client-9", "client-9", CancellationToken.None));
    }

    /// <summary>
    /// A new charge first asks whether the key's order exists, then charges the binding, then reads the payment, and
    /// reports the money the bank took.
    /// </summary>
    [Fact]
    public async Task ChargeAsync_WhenTheBankDeposits_Succeeds()
    {
        var bank = new FakeHttpMessageHandler();
        bank.EnqueueJson(NoPayment);
        bank.EnqueueJson(ChargeAccepted);
        bank.EnqueueJson(Deposited);

        var result = await TestGateway.Create(bank).ChargeAsync(Charge(), CancellationToken.None);

        Assert.Equal(StoredChargeOutcome.Succeeded, result.Outcome);
        Assert.Equal("88", result.TransactionId);
        Assert.Equal(120000, result.AmountMinor);
        Assert.Equal("051", result.Currency);
        Assert.Equal(3, bank.Requests.Count);
        Assert.EndsWith("api/VPOS/GetPaymentId", bank.Requests[0].Uri.ToString());
        var sent = bank.Requests[1];
        Assert.EndsWith("api/VPOS/MakeBindingPayment", sent.Uri.ToString());
        Assert.Equal("client-7", sent.Json.GetProperty("CardHolderID").GetString());
        Assert.Equal(1200.00m, sent.Json.GetProperty("Amount").GetDecimal());
        Assert.Equal("051", sent.Json.GetProperty("Currency").GetString());
        Assert.Equal(bank.Requests[0].Json.GetProperty("OrderID").GetInt64(), sent.Json.GetProperty("OrderID").GetInt64());
    }

    /// <summary>A repeat of a key that already charged answers that charge and never sends a second one.</summary>
    [Fact]
    public async Task ChargeAsync_WhenTheKeyAlreadyCharged_AnswersTheEarlierChargeWithoutChargingAgain()
    {
        var bank = new FakeHttpMessageHandler();
        bank.EnqueueJson(KnownPayment);
        bank.EnqueueJson(Deposited);

        var result = await TestGateway.Create(bank).ChargeAsync(Charge(), CancellationToken.None);

        Assert.Equal(StoredChargeOutcome.Succeeded, result.Outcome);
        Assert.DoesNotContain(bank.Requests, r => r.Uri.ToString().EndsWith("MakeBindingPayment", StringComparison.Ordinal));
    }

    /// <summary>A charge the bank has not settled is pending, never paid.</summary>
    [Fact]
    public async Task ChargeAsync_WhenTheBankHasNotSettled_IsPending()
    {
        var bank = new FakeHttpMessageHandler();
        bank.EnqueueJson(NoPayment);
        bank.EnqueueJson(ChargeAccepted);
        bank.EnqueueJson("""{"ResponseCode":"00","OrderStatus":1}""");

        var result = await TestGateway.Create(bank).ChargeAsync(Charge(), CancellationToken.None);

        Assert.Equal(StoredChargeOutcome.Pending, result.Outcome);
        Assert.Null(result.TransactionId);
    }

    /// <summary>A card the issuer declines is a declined result, not an exception.</summary>
    [Fact]
    public async Task ChargeAsync_WhenTheIssuerDeclines_IsDeclined()
    {
        var bank = new FakeHttpMessageHandler();
        bank.EnqueueJson(NoPayment);
        bank.EnqueueJson(ChargeAccepted);
        bank.EnqueueJson("""{"ResponseCode":"05","OrderStatus":6}""");

        var result = await TestGateway.Create(bank).ChargeAsync(Charge(), CancellationToken.None);

        Assert.Equal(StoredChargeOutcome.Declined, result.Outcome);
    }

    /// <summary>
    /// A charge that needs the payer to authenticate answers the action required outcome with the bank's payment page for
    /// the registered payment, and reads no payment yet.
    /// </summary>
    [Fact]
    public async Task ChargeAsync_WhenTheBankAsksForAuthentication_AnswersActionRequiredWithThePaymentPage()
    {
        var bank = new FakeHttpMessageHandler();
        bank.EnqueueJson(NoPayment);
        bank.EnqueueJson("""{"PaymentID":"p-1","ResponseCode":"00","AcsUrl":"https://acs.example/3ds"}""");

        var result = await TestGateway.Create(bank).ChargeAsync(Charge(), CancellationToken.None);

        Assert.Equal(StoredChargeOutcome.ActionRequired, result.Outcome);
        Assert.Contains("Payments/Pay?id=p-1", result.ActionUrl, StringComparison.Ordinal);
        Assert.Equal(2, bank.Requests.Count);
    }

    /// <summary>A 3-D Secure step with no registered payment leaves nothing to send the payer to, so the outcome is unknown and thrown.</summary>
    [Fact]
    public async Task ChargeAsync_WhenAuthenticationIsAskedWithoutAPayment_Throws()
    {
        var bank = new FakeHttpMessageHandler();
        bank.EnqueueJson(NoPayment);
        bank.EnqueueJson("""{"PaymentID":null,"ResponseCode":"00","AcsUrl":"https://acs.example/3ds"}""");

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => TestGateway.Create(bank).ChargeAsync(Charge(), CancellationToken.None));
    }

    /// <summary>A refusal that registered no payment is a declined result.</summary>
    [Fact]
    public async Task ChargeAsync_WhenTheBankRefusesWithoutAPayment_IsDeclined()
    {
        var bank = new FakeHttpMessageHandler();
        bank.EnqueueJson(NoPayment);
        bank.EnqueueJson("""{"PaymentID":null,"ResponseCode":"51","ResponseMessage":"Insufficient secret-detail"}""");
        var log = new RecordingLogger();

        var result = await TestGateway.Create(bank, log: log).ChargeAsync(Charge(), CancellationToken.None);

        Assert.Equal(StoredChargeOutcome.Declined, result.Outcome);
        Assert.DoesNotContain(log.Messages, m => m.Contains("secret-detail", StringComparison.Ordinal));
        Assert.DoesNotContain(log.Messages, m => m.Contains("client-7", StringComparison.Ordinal));
    }

    /// <summary>An approval that names no payment leaves the outcome unknown, so it is thrown.</summary>
    [Fact]
    public async Task ChargeAsync_WhenApprovedWithoutAPayment_Throws()
    {
        var bank = new FakeHttpMessageHandler();
        bank.EnqueueJson(NoPayment);
        bank.EnqueueJson("""{"PaymentID":null,"ResponseCode":"00"}""");

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => TestGateway.Create(bank).ChargeAsync(Charge(), CancellationToken.None));
    }

    /// <summary>A transport failure leaves the outcome unknown and is thrown.</summary>
    [Fact]
    public async Task ChargeAsync_WhenTheBankIsUnreachable_Throws()
    {
        var bank = new FakeHttpMessageHandler();
        bank.EnqueueFailure(new HttpRequestException("down"));

        await Assert.ThrowsAnyAsync<Exception>(
            () => TestGateway.Create(bank).ChargeAsync(Charge(), CancellationToken.None));
    }

    /// <summary>A method that is not the customer's own is refused before the bank is called.</summary>
    [Fact]
    public async Task ChargeAsync_WithAnotherCardHoldersMethod_ThrowsBeforeCallingTheBank()
    {
        var bank = new FakeHttpMessageHandler();
        var instruction = Charge() with { MethodRef = "client-8" };

        await Assert.ThrowsAsync<ArgumentException>(
            () => TestGateway.Create(bank).ChargeAsync(instruction, CancellationToken.None));

        Assert.Empty(bank.Requests);
    }

    /// <summary>A key the bank has no order for is reported as not found.</summary>
    [Fact]
    public async Task FindChargeAsync_WhenTheBankKnowsNoOrder_IsNotFound()
    {
        var bank = new FakeHttpMessageHandler();
        bank.EnqueueJson(NoPayment);

        var lookup = await TestGateway.Create(bank).FindChargeAsync("client-7", "key-1", CancellationToken.None);

        Assert.False(lookup.Found);
        Assert.Null(lookup.Outcome);
    }

    /// <summary>A refused lookup is not a statement that the key never charged, so it throws and the host never charges again on it.</summary>
    [Fact]
    public async Task FindChargeAsync_WhenTheBankRefusesTheLookup_Throws()
    {
        var bank = new FakeHttpMessageHandler();
        bank.EnqueueJson("""{"PaymentId":null,"ResponseCode":"01"}""");

        await Assert.ThrowsAsync<AmeriabankApiException>(
            () => TestGateway.Create(bank).FindChargeAsync("client-7", "key-1", CancellationToken.None));
    }

    /// <summary>A key whose order the bank knows is reported with the state of its payment.</summary>
    [Fact]
    public async Task FindChargeAsync_WhenTheOrderExists_ReportsItsOutcome()
    {
        var bank = new FakeHttpMessageHandler();
        bank.EnqueueJson(KnownPayment);
        bank.EnqueueJson(Deposited);

        var lookup = await TestGateway.Create(bank).FindChargeAsync("client-7", "key-1", CancellationToken.None);

        Assert.True(lookup.Found);
        Assert.Equal(StoredChargeOutcome.Succeeded, lookup.Outcome);
        Assert.Equal(120000, lookup.AmountMinor);
    }
}
