using System.Text.Json;

namespace Innovayse.Hostpanel.Plugins.Ameriabank.Tests.Fixtures;

/// <summary>One request the fake gateway received.</summary>
/// <param name="Method">The HTTP method.</param>
/// <param name="Uri">The full address the request was sent to.</param>
/// <param name="Body">The request body as text.</param>
public sealed record RecordedRequest(HttpMethod Method, Uri Uri, string Body)
{
    /// <summary>Gets the body parsed as JSON; the element stays valid after the document goes away.</summary>
    public JsonElement Json
    {
        get
        {
            using var doc = JsonDocument.Parse(Body);
            return doc.RootElement.Clone();
        }
    }
}
