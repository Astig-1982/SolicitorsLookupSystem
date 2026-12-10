using System.Text.Json;
using System.Text.RegularExpressions;
using SolicitorsLookupSystem.Client.SolicitorsServices.Models;

namespace SolicitorsLookupSystem.Client.SolicitorsServices.Services;

/// <inheritdoc />
public sealed class SolicitorsResultsParser : ISolicitorsResultsParser
{
    private static readonly Regex JsonLdScripts = new(
        """<script\b[^>]*\s+type\s*=\s*(?:"application/ld\+json"|'application/ld\+json')[^>]*>(?<json>.*?)</script\s*>""",
        RegexOptions.IgnoreCase | RegexOptions.Singleline | RegexOptions.CultureInvariant,
        TimeSpan.FromSeconds(1));

    /// <inheritdoc />
    public IReadOnlyList<SolicitorSearchResult> Parse(SolicitorsComPage page)
    {
        ArgumentNullException.ThrowIfNull(page);

        var results = new List<SolicitorSearchResult>();
        var foundListing = false;

        // The results pages embed a JSON-LD listing alongside the visible firm cards.
        foreach (Match script in JsonLdScripts.Matches(page.Html))
        {
            JsonDocument document;
            try
            {
                document = JsonDocument.Parse(script.Groups["json"].Value);
            }
            catch (JsonException)
            {
                // A malformed metadata block should not prevent reading a later block.
                continue;
            }

            using (document)
            {
                var graph = GetProperty(document.RootElement, "@graph");

                if (graph.ValueKind != JsonValueKind.Array)
                    continue;

                foreach (var node in graph.EnumerateArray())
                {
                    var listing = GetProperty(node, "mainEntity");

                    if (GetText(node, "@type") == "CollectionPage" && GetText(listing, "@type") == "ItemList")
                    {
                        ReadListing(listing, page.PageUri, results);
                        foundListing = true;
                    }
                }
            }
        }

        if (!foundListing)
            throw new InvalidDataException($"No recognised conveyancing listing data was found at {page.PageUri}.");

        return results;
    }

    private static void ReadListing(JsonElement listing, Uri pageUri, List<SolicitorSearchResult> results)
    {
        var entries = GetProperty(listing, "itemListElement");
        var count = GetProperty(listing, "numberOfItems");
        var hasExpectedCount = count.ValueKind == JsonValueKind.Number && count.TryGetInt32(out _);

        // An explicit zero count can also be published without an item array.
        if (entries.ValueKind == JsonValueKind.Undefined && hasExpectedCount && count.GetInt32() == 0)
            return;

        if (entries.ValueKind != JsonValueKind.Array
            || (hasExpectedCount && count.GetInt32() != entries.GetArrayLength()))
            throw new InvalidDataException($"The conveyancing listing data was incomplete at {pageUri}.");

        foreach (var entry in entries.EnumerateArray())
        {
            var firm = GetProperty(entry, "item");
            var firmName = GetText(firm, "name");

            if (GetText(firm, "@type") != "LegalService" || firmName is null)
                throw new InvalidDataException($"A conveyancing listing could not be read at {pageUri}.");

            var address = GetProperty(firm, "address");
            var phone = GetText(firm, "telephone");
            var profileUrl = GetText(firm, "url");
            var profileUri = profileUrl is not null
                && Uri.TryCreate(pageUri, profileUrl, out var uri)
                && uri.Scheme == Uri.UriSchemeHttps
                && uri.Host == pageUri.Host
                ? uri
                : null;

            results.Add(new SolicitorSearchResult(
                firmName,
                GetText(address, "addressLocality") ?? GetText(address, "addressRegion"),
                GetText(address, "streetAddress"),
                GetText(address, "postalCode"),
                phone == "0" ? null : phone,
                profileUri));
        }
    }

    private static JsonElement GetProperty(JsonElement element, string name)
    {
        return element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var value) ? value : default;
    }

    private static string? GetText(JsonElement element, string name)
    {
        var property = GetProperty(element, name);
        var text = property.ValueKind == JsonValueKind.String ? property.GetString()?.Trim() : null;
        return string.IsNullOrEmpty(text) ? null : text;
    }
}
