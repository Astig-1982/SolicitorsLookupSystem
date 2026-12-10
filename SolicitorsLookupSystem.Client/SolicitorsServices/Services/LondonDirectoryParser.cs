using System.Net;
using System.Text.RegularExpressions;
using SolicitorsLookupSystem.Client.SolicitorsServices.Models;

namespace SolicitorsLookupSystem.Client.SolicitorsServices.Services;

/// <summary>
/// Identifies the London conveyancing directory and extracts its area names and listing URLs.
/// </summary>
internal static class LondonDirectoryParser
{
    private const string DirectoryPath = "/london-conveyancing-towns.html";
    private const string ListingPrefix = "/conveyancing+";
    private const string ListingSuffix = ".html";

    private static readonly Regex AreaAnchors = new(
        """<li\b[^>]*>\s*<a\b[^>]*\s+href\s*=\s*(?:"(?<url>[^"]+)"|'(?<url>[^']+)')[^>]*>(?<name>[^<]+)</a\s*>""",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant,
        TimeSpan.FromSeconds(1));

    /// <summary>
    /// Checks whether the final page URL is the London conveyancing directory.
    /// </summary>
    public static bool IsDirectory(SolicitorsComPage page)
    {
        return page.PageUri.AbsolutePath.Equals(DirectoryPath, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Returns distinct area listing URLs and their names in directory order.
    /// </summary>
    public static IReadOnlyList<(Uri Uri, string Name)> GetAreaLinks(SolicitorsComPage page)
    {
        var links = new List<(Uri Uri, string Name)>();
        var seenPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (Match match in AreaAnchors.Matches(page.Html))
        {
            var href = WebUtility.HtmlDecode(match.Groups["url"].Value);

            if (!Uri.TryCreate(page.PageUri, href, out var url)
                || url.Scheme != Uri.UriSchemeHttps
                || url.Host != page.PageUri.Host
                || !url.IsDefaultPort)
                continue;

            var path = Uri.UnescapeDataString(url.AbsolutePath);
            var name = WebUtility.HtmlDecode(match.Groups["name"].Value).Trim();

            if (!path.StartsWith(ListingPrefix, StringComparison.OrdinalIgnoreCase)
                || !path.EndsWith(ListingSuffix, StringComparison.OrdinalIgnoreCase)
                || path.Equals("/conveyancing+london.html", StringComparison.OrdinalIgnoreCase)
                || name.Length == 0
                || !seenPaths.Add(path))
                continue;

            // Normalise both spellings of the separator to the encoded form served by the site.
            var encodedPath = url.AbsolutePath.Replace("+", "%2B", StringComparison.Ordinal);
            links.Add((new Uri(page.PageUri, encodedPath), name));
        }

        return links;
    }
}
