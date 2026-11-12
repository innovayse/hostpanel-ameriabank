using Innovayse.Hostpanel.Plugins.Ameriabank.Application;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;

namespace Innovayse.Hostpanel.Plugins.Ameriabank.Tests.Fixtures;

/// <summary>Builds the gateway under test, wired to a fake bank and in-memory settings.</summary>
internal static class TestGateway
{
    /// <summary>The API password every test configures; tests assert it never leaks into a message.</summary>
    public const string Password = "s3cret-pw";

    /// <summary>Builds a configuration holding valid settings, with the given keys replaced or removed.</summary>
    /// <param name="overrides">Setting keys (without the plugin prefix) mapped to a value; a null value removes the setting.</param>
    /// <returns>The configuration the host would hand the plugin.</returns>
    public static IConfiguration BuildConfig(Dictionary<string, string?>? overrides = null)
    {
        var values = new Dictionary<string, string?>
        {
            ["integration:ameriabank:clientId"] = "client-1",
            ["integration:ameriabank:username"] = "api-user",
            ["integration:ameriabank:password"] = Password,
        };

        foreach (var (key, value) in overrides ?? [])
        {
            values[$"integration:ameriabank:{key}"] = value;
        }

        return new ConfigurationBuilder().AddInMemoryCollection(values).Build();
    }

    /// <summary>Builds a gateway whose HTTP calls reach the given fake bank.</summary>
    /// <param name="handler">The fake bank.</param>
    /// <param name="overrides">Setting keys (without the plugin prefix) mapped to a value; a null value removes the setting.</param>
    /// <param name="log">The logger that keeps the gateway's lines; a logger that drops them when null.</param>
    /// <returns>The gateway under test.</returns>
    public static AmeriabankPaymentGateway Create(
        FakeHttpMessageHandler handler, Dictionary<string, string?>? overrides = null, RecordingLogger? log = null)
    {
        return new AmeriabankPaymentGateway(
            BuildConfig(overrides),
            log is null ? NullLogger<AmeriabankPaymentGateway>.Instance : new TypedLogger(log),
            new HttpClient(handler),
            TimeProvider.System);
    }
}
