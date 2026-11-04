using System.Text;

namespace Innovayse.Hostpanel.Plugins.Ameriabank.Infrastructure.Configuration;

/// <summary>Connection settings for the Ameriabank vPOS API.</summary>
/// <param name="BaseUrl">Environment base address including the <c>/VPOS</c> path, no trailing slash needed.</param>
/// <param name="ClientId">Merchant ClientID.</param>
/// <param name="UserName">API user name.</param>
/// <param name="Password">API password.</param>
internal sealed record AmeriabankClientOptions(string BaseUrl, string ClientId, string UserName, string Password)
{
    /// <summary>Prints the members a log line may carry; the password is never written out.</summary>
    /// <param name="builder">The builder the record's <c>ToString</c> fills.</param>
    /// <returns>Always true, since members were written.</returns>
    private bool PrintMembers(StringBuilder builder)
    {
        builder.Append("BaseUrl = ").Append(BaseUrl)
            .Append(", ClientId = ").Append(ClientId)
            .Append(", UserName = ").Append(UserName);
        return true;
    }
}
