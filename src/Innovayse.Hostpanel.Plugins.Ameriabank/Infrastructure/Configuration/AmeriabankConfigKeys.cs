namespace Innovayse.Hostpanel.Plugins.Ameriabank.Infrastructure.Configuration;

/// <summary>
/// Keys of the plugin's admin-configured settings, matching the <c>key</c> values declared in
/// <c>plugin.json</c> (which stays literal: it is data read by the host, not compiled C#).
/// </summary>
internal static class AmeriabankConfigKeys
{
    /// <summary>Key of the merchant ClientID.</summary>
    public const string ClientId = "clientId";

    /// <summary>Key of the API user name.</summary>
    public const string Username = "username";

    /// <summary>Key of the API password (a secret setting).</summary>
    public const string Password = "password";

    /// <summary>Key of the test mode switch.</summary>
    public const string TestMode = "testMode";

    /// <summary>Key of the ISO 4217 numeric currency code.</summary>
    public const string Currency = "currency";
}
