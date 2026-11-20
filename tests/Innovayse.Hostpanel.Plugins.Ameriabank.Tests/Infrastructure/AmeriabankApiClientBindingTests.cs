using Hostpanel.Sdk.Plugins.Http;
using Innovayse.Hostpanel.Plugins.Ameriabank.Domain;
using Innovayse.Hostpanel.Plugins.Ameriabank.Domain.Enums;
using Innovayse.Hostpanel.Plugins.Ameriabank.Infrastructure;
using Innovayse.Hostpanel.Plugins.Ameriabank.Infrastructure.Configuration;
using Innovayse.Hostpanel.Plugins.Ameriabank.Infrastructure.Exceptions;
using Innovayse.Hostpanel.Plugins.Ameriabank.Tests.Fixtures;
using Microsoft.Extensions.Logging.Abstractions;

namespace Innovayse.Hostpanel.Plugins.Ameriabank.Tests.Infrastructure;

/// <summary>Tests for the client's card binding operations and for the card holder id on a payment.</summary>
public class AmeriabankApiClientBindingTests
{
    /// <summary>Builds a client over the fake bank.</summary>
    /// <param name="bank">The fake bank.</param>
    /// <returns>The client under test.</returns>
    private static AmeriabankApiClient CreateClient(FakeHttpMessageHandler bank)
    {
        var options = new AmeriabankClientOptions(
            AmeriabankEndpoints.TestBaseUrl, "client-1", "api-user", TestGateway.Password);
        return new AmeriabankApiClient(
            new HttpClient(bank), new PluginHttp(TimeProvider.System), options, NullLogger.Instance);
    }

    /// <summary>A payment that names a card holder sends the id so the bank binds the card.</summary>
    [Fact]
    public async Task InitPaymentAsync_WithACardHolder_SendsTheCardHolderId()
    {
        var bank = new FakeHttpMessageHandler();
        bank.EnqueueJson("""{"PaymentID":"p-1","ResponseCode":1}""");

        await CreateClient(bank).InitPaymentAsync(
            new AmeriabankInitRequest(5, 10m, "051", "https://portal.example/back", null, null, "client-7"),
            CancellationToken.None);

        Assert.Equal("client-7", bank.Requests[0].Json.GetProperty("CardHolderID").GetString());
    }

    /// <summary>An order id the bank knows answers its payment id.</summary>
    [Fact]
    public async Task FindPaymentIdAsync_WhenTheOrderExists_ReturnsThePaymentId()
    {
        var bank = new FakeHttpMessageHandler();
        bank.EnqueueJson("""{"PaymentId":"p-9","ResponseCode":"00"}""");

        var paymentId = await CreateClient(bank).FindPaymentIdAsync(71755850000L, CancellationToken.None);

        Assert.Equal("p-9", paymentId);
        var request = Assert.Single(bank.Requests);
        Assert.EndsWith("api/VPOS/GetPaymentId", request.Uri.ToString());
        Assert.Equal(71755850000L, request.Json.GetProperty("OrderID").GetInt64());
        Assert.Equal("client-1", request.Json.GetProperty("ClientID").GetString());
    }

    /// <summary>An order id the bank does not know answers no payment id.</summary>
    [Fact]
    public async Task FindPaymentIdAsync_WhenTheOrderIsUnknown_ReturnsNull()
    {
        var bank = new FakeHttpMessageHandler();
        bank.EnqueueJson("""{"PaymentId":null,"ResponseCode":"12"}""");

        Assert.Null(await CreateClient(bank).FindPaymentIdAsync(1, CancellationToken.None));
    }

    /// <summary>Any other answer without a payment id is the bank refusing the question, and says nothing about the order.</summary>
    /// <param name="answer">The bank's answer.</param>
    [Theory]
    [InlineData("""{"PaymentId":null,"ResponseCode":"05"}""")]
    [InlineData("""{"PaymentId":null,"ResponseCode":"01","ResponseMessage":"Invalid credentials"}""")]
    [InlineData("""{"ResponseMessage":"no code at all"}""")]
    public async Task FindPaymentIdAsync_WhenTheBankRefusesTheQuestion_Throws(string answer)
    {
        var bank = new FakeHttpMessageHandler();
        bank.EnqueueJson(answer);

        await Assert.ThrowsAsync<AmeriabankApiException>(
            () => CreateClient(bank).FindPaymentIdAsync(1, CancellationToken.None));
    }

    /// <summary>The list is read with the bank's own spelling of the member names, and an entry with no holder id is skipped.</summary>
    [Fact]
    public async Task GetBindingsAsync_ReadsTheBindings()
    {
        var bank = new FakeHttpMessageHandler();
        bank.EnqueueJson(
            """
            {"ResponseCode":"00","CardBindingFileds":[
              {"CardHolderID":"client-7","CardPan":"411111******1111","ExpDate":"1230","IsAvtive":true},
              {"CardPan":"x","IsAvtive":true},
              {"CardHolderID":"client-9","IsAvtive":false}]}
            """);

        var bindings = await CreateClient(bank).GetBindingsAsync(CancellationToken.None);

        Assert.Equal(2, bindings.Count);
        Assert.Equal(new AmeriabankBinding("client-7", "411111******1111", "1230", true), bindings[0]);
        Assert.False(bindings[1].IsActive);
        Assert.Equal((int)AmeriabankPaymentType.BindingMainRest, bank.Requests[0].Json.GetProperty("PaymentType").GetInt32());
    }

    /// <summary>A refused list throws with the code and never reads as "no bindings".</summary>
    [Fact]
    public async Task GetBindingsAsync_WhenRefused_Throws()
    {
        var bank = new FakeHttpMessageHandler();
        bank.EnqueueJson("""{"ResponseCode":"13","ResponseMessage":"secret-detail"}""");

        var ex = await Assert.ThrowsAsync<AmeriabankApiException>(
            () => CreateClient(bank).GetBindingsAsync(CancellationToken.None));

        Assert.Equal("13", ex.GatewayCode);
        Assert.DoesNotContain("secret-detail", ex.Message);
    }

    /// <summary>Deactivating names the card holder and the binding payment type.</summary>
    [Fact]
    public async Task DeactivateBindingAsync_SendsTheCardHolderId()
    {
        var bank = new FakeHttpMessageHandler();
        bank.EnqueueJson("""{"ResponseCode":"00","CardHolderID":"client-7"}""");

        await CreateClient(bank).DeactivateBindingAsync("client-7", CancellationToken.None);

        var body = Assert.Single(bank.Requests).Json;
        Assert.Equal("client-7", body.GetProperty("CardHolderID").GetString());
        Assert.Equal((int)AmeriabankPaymentType.BindingMainRest, body.GetProperty("PaymentType").GetInt32());
    }

    /// <summary>A refused deactivation throws.</summary>
    [Fact]
    public async Task DeactivateBindingAsync_WhenRefused_Throws()
    {
        var bank = new FakeHttpMessageHandler();
        bank.EnqueueJson("""{"ResponseCode":"14"}""");

        await Assert.ThrowsAsync<AmeriabankApiException>(
            () => CreateClient(bank).DeactivateBindingAsync("client-7", CancellationToken.None));
    }

    /// <summary>A binding charge carries the card holder, the order and the amount, and omits an empty description.</summary>
    [Fact]
    public async Task MakeBindingPaymentAsync_SendsTheChargeAndReadsThePaymentId()
    {
        var bank = new FakeHttpMessageHandler();
        bank.EnqueueJson("""{"PaymentID":"p-2","ResponseCode":"00"}""");

        var answer = await CreateClient(bank).MakeBindingPaymentAsync(
            new AmeriabankBindingRequest("client-7", 55, 12.5m, "051", null, "\r\n", "INV-7"), CancellationToken.None);

        Assert.Equal(new AmeriabankBindingAnswer("p-2", "00", false), answer);
        var body = Assert.Single(bank.Requests).Json;
        Assert.Equal("client-7", body.GetProperty("CardHolderID").GetString());
        Assert.Equal(55, body.GetProperty("OrderID").GetInt64());
        Assert.Equal(12.5m, body.GetProperty("Amount").GetDecimal());
        Assert.Equal("INV-7", body.GetProperty("Opaque").GetString());
        Assert.False(body.TryGetProperty("Description", out _));
        Assert.False(body.TryGetProperty("BackURL", out _));
    }

    /// <summary>A refused charge is an answer, not an exception, and a 3-D Secure step is flagged.</summary>
    [Fact]
    public async Task MakeBindingPaymentAsync_ReadsARefusalAndAnAuthenticationStep()
    {
        var bank = new FakeHttpMessageHandler();
        bank.EnqueueJson("""{"PaymentID":null,"ResponseCode":"51"}""");
        bank.EnqueueJson("""{"PaymentID":"p-3","ResponseCode":"00","AcsUrl":"https://acs.example/3ds"}""");
        var request = new AmeriabankBindingRequest("client-7", 55, 12.5m, "051", "https://portal.example/r", null, null);

        var refused = await CreateClient(bank).MakeBindingPaymentAsync(request, CancellationToken.None);
        var challenged = await CreateClient(bank).MakeBindingPaymentAsync(request, CancellationToken.None);

        Assert.Equal(new AmeriabankBindingAnswer(null, "51", false), refused);
        Assert.True(challenged.RequiresAuthentication);
    }

    /// <summary>An answer with no order status and an error code is the bank refusing the question, and is thrown.</summary>
    [Fact]
    public async Task GetPaymentDetailsAsync_WithNoStatusAndAnErrorCode_Throws()
    {
        var bank = new FakeHttpMessageHandler();
        bank.EnqueueJson("""{"ResponseCode":"12","ResponseMessage":"secret-detail"}""");

        var ex = await Assert.ThrowsAsync<AmeriabankApiException>(
            () => CreateClient(bank).GetPaymentDetailsAsync("p-1", CancellationToken.None));

        Assert.Equal(AmeriabankFailureKind.Gateway, ex.Kind);
        Assert.Equal("12", ex.GatewayCode);
        Assert.DoesNotContain("secret-detail", ex.Message);
    }

    /// <summary>The card fields of the payment details are read.</summary>
    [Fact]
    public async Task GetPaymentDetailsAsync_ReadsTheCardAndBindingFields()
    {
        var bank = new FakeHttpMessageHandler();
        bank.EnqueueJson(
            """{"ResponseCode":"00","OrderStatus":2,"CardNumber":"411111******1111","ExpDate":"1230","CardHolderID":"client-7","BindingID":"b-1"}""");

        var details = await CreateClient(bank).GetPaymentDetailsAsync("p-1", CancellationToken.None);

        Assert.Equal("411111******1111", details.CardNumber);
        Assert.Equal("1230", details.ExpDate);
        Assert.Equal("client-7", details.CardHolderId);
        Assert.Equal("b-1", details.BindingId);
    }
}
