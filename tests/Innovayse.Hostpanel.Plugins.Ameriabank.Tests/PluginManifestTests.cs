using System.Text.Json;
using Innovayse.Hostpanel.Plugins.Ameriabank.Application;
using Innovayse.Hostpanel.Plugins.Ameriabank.Domain;
using Innovayse.Hostpanel.Plugins.Ameriabank.Infrastructure.Configuration;
using Hostpanel.Sdk.Plugins.Enums;
using Hostpanel.Sdk.Plugins.Manifest;
using Hostpanel.Sdk.Plugins.Payment;
using Hostpanel.Sdk.Plugins.StoredCredentials;

namespace Innovayse.Hostpanel.Plugins.Ameriabank.Tests;

/// <summary>
/// Pins the manifest and the assembly to each other and to the SDK contract, because the host reads the manifest
/// before it runs any plugin code and a mismatch only shows up as a plugin that silently does not load.
/// </summary>
public class PluginManifestTests
{
    /// <summary>Reads the manifest copied beside the test assembly.</summary>
    /// <returns>The manifest root; the document is kept alive for the test run.</returns>
    private static JsonElement ReadManifest()
    {
        var json = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "plugin.json"));
        using var doc = JsonDocument.Parse(json);
        return doc.RootElement.Clone();
    }

    /// <summary>The manifest is version 2, a payment plugin, on the only contract level the host accepts.</summary>
    [Fact]
    public void Manifest_IsAVersion2PaymentPlugin()
    {
        var manifest = ReadManifest();

        Assert.Equal(2, manifest.GetProperty("manifestVersion").GetInt32());
        Assert.Equal("Payment", manifest.GetProperty("type").GetString());
        Assert.Equal("1.0", manifest.GetProperty("sdkVersion").GetString());
        Assert.Equal(AmeriabankPaymentGateway.PluginId, manifest.GetProperty("id").GetString());
        Assert.True(manifest.GetProperty("showInIntegrations").GetBoolean());
    }

    /// <summary>The entry point names a real type that implements the payment contract and the optional cancel capability.</summary>
    [Fact]
    public void Manifest_EntryPointIsThePaymentGateway()
    {
        var entryPoint = ReadManifest().GetProperty("entryPoint").GetString();

        Assert.Equal(typeof(AmeriabankPaymentGateway).FullName, entryPoint);
        Assert.True(typeof(IPaymentPlugin).IsAssignableFrom(typeof(AmeriabankPaymentGateway)));
        Assert.True(typeof(IPaymentCancelPlugin).IsAssignableFrom(typeof(AmeriabankPaymentGateway)), "The cancel capability is declared by the interface.");
    }

    /// <summary>The manifest lists the stored credential capability exactly because the entry point implements it.</summary>
    [Fact]
    public void Manifest_DeclaresTheStoredCredentialCapabilityTheCodeImplements()
    {
        var capabilities = ReadManifest().GetProperty("capabilities").EnumerateArray().Select(c => c.GetString()).ToList();

        Assert.Equal(new[] { PluginCapabilities.StoredCredentials }, capabilities);
        Assert.True(typeof(IStoredCredentialPlugin).IsAssignableFrom(typeof(AmeriabankPaymentGateway)));
    }

    /// <summary>The manifest names the SDK package it is built on and the first host release that ships it.</summary>
    [Fact]
    public void Manifest_DeclaresTheSdkPackageAndTheHostThatShipsIt()
    {
        var manifest = ReadManifest();

        Assert.Equal("3.19.0", manifest.GetProperty("sdkPackageVersion").GetString());
        Assert.Equal("0.12.0", manifest.GetProperty("minHostVersion").GetString());
    }

    /// <summary>The manifest version equals the assembly version, which the release workflow also checks against the tag.</summary>
    [Fact]
    public void Manifest_VersionMatchesTheAssembly()
    {
        var manifestVersion = Version.Parse(ReadManifest().GetProperty("version").GetString()!);
        var assemblyVersion = typeof(AmeriabankPaymentGateway).Assembly.GetName().Version!;

        Assert.Equal(manifestVersion.Major, assemblyVersion.Major);
        Assert.Equal(manifestVersion.Minor, assemblyVersion.Minor);
        Assert.Equal(manifestVersion.Build, assemblyVersion.Build);
    }

    /// <summary>The typed settings are exactly the keys the code reads, with the kinds the task requires.</summary>
    [Fact]
    public void Manifest_SettingsMatchTheKeysTheCodeReads()
    {
        var settings = ReadManifest().GetProperty("settings").EnumerateArray().ToList();

        var keys = settings.Select(s => s.GetProperty("key").GetString()!).OrderBy(k => k).ToList();
        var expected = new[]
        {
            AmeriabankConfigKeys.ClientId,
            AmeriabankConfigKeys.Username,
            AmeriabankConfigKeys.Password,
            AmeriabankConfigKeys.TestMode,
            AmeriabankConfigKeys.Currency,
        }.OrderBy(k => k).ToList();
        Assert.Equal(expected, keys);

        // Reads the declared kind of one setting from the list above.
        string TypeOf(string key) => settings.Single(s => s.GetProperty("key").GetString() == key).GetProperty("type").GetString()!;
        Assert.Equal("secret", TypeOf(AmeriabankConfigKeys.Password));
        Assert.Equal("boolean", TypeOf(AmeriabankConfigKeys.TestMode));
        Assert.Equal("select", TypeOf(AmeriabankConfigKeys.Currency));
    }

    /// <summary>Every setting kind is one the SDK defines, and the credentials are required.</summary>
    [Fact]
    public void Manifest_SettingKindsAreDefinedAndCredentialsAreRequired()
    {
        foreach (var setting in ReadManifest().GetProperty("settings").EnumerateArray())
        {
            Assert.True(Enum.TryParse<PluginSettingType>(setting.GetProperty("type").GetString(), ignoreCase: true, out _));
        }

        foreach (var key in new[] { AmeriabankConfigKeys.ClientId, AmeriabankConfigKeys.Username, AmeriabankConfigKeys.Password })
        {
            var setting = ReadManifest().GetProperty("settings").EnumerateArray()
                .Single(s => s.GetProperty("key").GetString() == key);
            Assert.True(setting.GetProperty("required").GetBoolean());
        }
    }

    /// <summary>The test mode switch defaults to on and every select option is a supported currency.</summary>
    [Fact]
    public void Manifest_DefaultsToTestModeAndOffersOnlySupportedCurrencies()
    {
        var settings = ReadManifest().GetProperty("settings").EnumerateArray().ToList();

        var testMode = settings.Single(s => s.GetProperty("key").GetString() == AmeriabankConfigKeys.TestMode);
        Assert.Equal("true", testMode.GetProperty("default").GetString());

        var currency = settings.Single(s => s.GetProperty("key").GetString() == AmeriabankConfigKeys.Currency);
        foreach (var option in currency.GetProperty("options").EnumerateArray())
        {
            Assert.NotNull(AmeriabankCurrencies.ToNumeric(option.GetProperty("value").GetString()));
        }
    }

    /// <summary>The host builds a plugin through its one public constructor, so exactly one may be public.</summary>
    [Fact]
    public void Gateway_HasOnePublicConstructorTheHostCanFill()
    {
        var constructor = Assert.Single(typeof(AmeriabankPaymentGateway).GetConstructors());

        var parameterTypes = constructor.GetParameters().Select(p => p.ParameterType).ToList();
        Assert.Contains(typeof(Microsoft.Extensions.Configuration.IConfiguration), parameterTypes);
        Assert.Contains(typeof(IHttpClientFactory), parameterTypes);
        Assert.Contains(typeof(Microsoft.Extensions.Logging.ILogger<AmeriabankPaymentGateway>), parameterTypes);
    }

    /// <summary>The plugin is built against the pinned SDK major, which is what the host checks.</summary>
    [Fact]
    public void Plugin_IsBuiltAgainstSdkMajor3()
    {
        var sdk = typeof(IPaymentPlugin).Assembly.GetName();

        Assert.Equal(3, sdk.Version!.Major);
        var referenced = typeof(AmeriabankPaymentGateway).Assembly.GetReferencedAssemblies()
            .Single(a => a.Name == sdk.Name);
        Assert.Equal(3, referenced.Version!.Major);
    }

    /// <summary>
    /// The manifest names an icon inside the package, a hex colour for the fallback block, and the icon file ships
    /// and is a plain SVG: an <c>svg</c> root, no script, no event handler and no reference outside the document.
    /// </summary>
    [Fact]
    public void Manifest_IconIsAPlainSvgInsideThePackage()
    {
        using var manifest = System.Text.Json.JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "plugin.json")));
        var icon = manifest.RootElement.GetProperty("icon").GetString();

        Assert.Equal("assets/icon.svg", icon);
        Assert.Matches("^#[0-9a-fA-F]{6}$", manifest.RootElement.GetProperty("color").GetString());

        var path = Path.Combine(AppContext.BaseDirectory, icon!);
        Assert.True(File.Exists(path), "The icon named by plugin.json must ship beside the manifest.");

        // XDocument.Load refuses a DTD by default, so an entity cannot pull in anything external.
        var root = System.Xml.Linq.XDocument.Load(path).Root!;
        Assert.Equal("svg", root.Name.LocalName);
        Assert.Equal("http://www.w3.org/2000/svg", root.Name.NamespaceName);

        var forbidden = new[] { "script", "foreignObject", "iframe", "object", "embed", "image", "a", "animate", "set" };
        foreach (var element in root.DescendantsAndSelf())
        {
            Assert.DoesNotContain(element.Name.LocalName, forbidden);

            foreach (var attribute in element.Attributes())
            {
                Assert.False(attribute.Name.LocalName.StartsWith("on", StringComparison.OrdinalIgnoreCase), $"Event handler {attribute.Name.LocalName} is not allowed.");

                if (attribute.Name.LocalName.Equals("href", StringComparison.OrdinalIgnoreCase))
                {
                    Assert.StartsWith("#", attribute.Value);
                }

                if (attribute.Name.LocalName != "xmlns" && attribute.Name.NamespaceName != "http://www.w3.org/2000/xmlns/")
                {
                    Assert.DoesNotContain("javascript:", attribute.Value, StringComparison.OrdinalIgnoreCase);
                    Assert.DoesNotContain("http:", attribute.Value, StringComparison.OrdinalIgnoreCase);
                    Assert.DoesNotContain("https:", attribute.Value, StringComparison.OrdinalIgnoreCase);
                    Assert.DoesNotContain("data:", attribute.Value, StringComparison.OrdinalIgnoreCase);
                }
            }
        }
    }
}
