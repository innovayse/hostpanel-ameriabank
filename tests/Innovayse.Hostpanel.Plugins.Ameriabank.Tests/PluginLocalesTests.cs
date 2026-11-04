using System.Text.Json;

namespace Innovayse.Hostpanel.Plugins.Ameriabank.Tests;

/// <summary>
/// Pins the manifest texts: every label, description and option of every setting is a key, and each key has a text in
/// English, Russian and Armenian, so the Integrations page never shows a raw key to an operator.
/// </summary>
public class PluginLocalesTests
{
    /// <summary>The locales the manifest must carry.</summary>
    private static readonly string[] Locales = ["en", "ru", "hy"];

    /// <summary>Reads the manifest copied beside the test assembly.</summary>
    /// <returns>The parsed manifest; the caller disposes it.</returns>
    private static JsonDocument Load()
    {
        return JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "plugin.json")));
    }

    /// <summary>Every text key a setting refers to exists in English, Russian and Armenian with a non-blank text.</summary>
    [Fact]
    public void Manifest_EveryTextKeyExistsInEveryLocale()
    {
        using var document = Load();
        var root = document.RootElement;
        var referenced = new List<string>();
        foreach (var setting in root.GetProperty("settings").EnumerateArray())
        {
            referenced.Add(setting.GetProperty("label").GetString()!);
            if (setting.TryGetProperty("description", out var description))
            {
                referenced.Add(description.GetString()!);
            }

            if (setting.TryGetProperty("options", out var options))
            {
                referenced.AddRange(options.EnumerateArray().Select(option => option.GetProperty("label").GetString()!));
            }
        }

        foreach (var locale in Locales)
        {
            var texts = root.GetProperty("locales").GetProperty(locale);
            foreach (var key in referenced)
            {
                Assert.True(
                    texts.TryGetProperty(key, out var text) && !string.IsNullOrWhiteSpace(text.GetString()),
                    $"{locale} is missing '{key}'.");
            }
        }
    }

    /// <summary>No locale carries a key that no setting refers to, so a renamed setting cannot leave a stale text behind.</summary>
    [Fact]
    public void Manifest_NoLocaleHoldsAnUnusedKey()
    {
        using var document = Load();
        var root = document.RootElement;
        var referenced = new HashSet<string>();
        foreach (var setting in root.GetProperty("settings").EnumerateArray())
        {
            referenced.Add(setting.GetProperty("label").GetString()!);
            referenced.Add(setting.GetProperty("description").GetString()!);
            if (setting.TryGetProperty("options", out var options))
            {
                foreach (var option in options.EnumerateArray())
                {
                    referenced.Add(option.GetProperty("label").GetString()!);
                }
            }
        }

        foreach (var locale in Locales)
        {
            foreach (var property in root.GetProperty("locales").GetProperty(locale).EnumerateObject())
            {
                Assert.True(referenced.Contains(property.Name), $"{locale} holds the unused key '{property.Name}'.");
            }
        }
    }
}
