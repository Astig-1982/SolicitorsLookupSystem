using SolicitorsLookupSystem.Client.SolicitorsServices.Models;

namespace SolicitorsLookupSystem.Client.SolicitorsServices.Services;

/// <summary>
/// Extracts solicitor firm listings from Solicitors.com results pages.
/// </summary>
public interface ISolicitorsResultsParser
{
    /// <summary>
    /// Maps the page's embedded listing data to search results. Unsupported or unreadable pages are treated as failures.
    /// </summary>
    /// <param name="page">The fetched Solicitors.com page.</param>
    /// <returns>The firm listings in source order, or an empty list when the page confirms there are none.</returns>
    IReadOnlyList<SolicitorSearchResult> Parse(SolicitorsComPage page);
}
