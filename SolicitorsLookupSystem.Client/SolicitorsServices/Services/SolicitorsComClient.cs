using SolicitorsLookupSystem.Client.SolicitorsServices.Models;

namespace SolicitorsLookupSystem.Client.SolicitorsServices.Services;

/// <summary>
/// Sends HTTP requests to Solicitors.com and reads the HTML responses.
/// </summary>
public sealed class SolicitorsComClient : ISolicitorsComClient
{
    private static readonly Uri SiteRoot = new("https://www.solicitors.com/");

    private readonly HttpClient _httpClient;
    private readonly ILogger<SolicitorsComClient> _logger;

    /// <summary>
    /// Creates a client for fetching Solicitors.com pages.
    /// </summary>
    /// <param name="httpClient">The HTTP client used to fetch pages.</param>
    /// <param name="logger">The logger for failed HTTP requests.</param>
    public SolicitorsComClient(
        HttpClient httpClient,
        ILogger<SolicitorsComClient> logger)
    {
        _httpClient = httpClient;
        _logger = logger;
    }

    /// <inheritdoc />
    public async Task<SolicitorsComPage> GetPageAsync(Uri pageUri, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(pageUri);

        // Resolve site-relative paths and validate the destination before requesting links from HTML.
        var requestUri = new Uri(SiteRoot, pageUri);

        if (requestUri.Scheme != SiteRoot.Scheme || requestUri.Host != SiteRoot.Host || !requestUri.IsDefaultPort)
            throw new ArgumentException("The page URL must use HTTPS on www.solicitors.com.", nameof(pageUri));

        try
        {
            using var response = await _httpClient.GetAsync(requestUri, cancellationToken);
            response.EnsureSuccessStatusCode();

            var html = await response.Content.ReadAsStringAsync(cancellationToken);

            // Relative links must be resolved against the final URL if the site redirected the request.
            return new SolicitorsComPage(response.RequestMessage?.RequestUri ?? requestUri, html);
        }
        catch (Exception error) when (error is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            _logger.LogWarning(error, "Failed to fetch Solicitors.com page {PageUri}.", requestUri);
            throw;
        }
    }
}
