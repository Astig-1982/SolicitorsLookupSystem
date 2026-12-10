using SolicitorsLookupSystem.Client.SolicitorsServices.Models;

namespace SolicitorsLookupSystem.Client.SolicitorsServices.Services;

/// <summary>
/// Retrieves HTML pages from Solicitors.com.
/// </summary>
public interface ISolicitorsComClient
{
    /// <summary>
    /// Fetches a page and returns its HTML and the final URL after redirects.
    /// </summary>
    /// <param name="pageUri">A Solicitors.com HTTPS URL or a path relative to the site root.</param>
    /// <param name="cancellationToken">Cancels the request and response read.</param>
    /// <returns>The fetched HTML and the URL it was served from.</returns>
    Task<SolicitorsComPage> GetPageAsync(Uri pageUri, CancellationToken cancellationToken = default);
}
