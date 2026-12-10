namespace SolicitorsLookupSystem.Client.SolicitorsServices.Models;

/// <summary>
/// A snapshot of the London listings and directory progress after a batch.
/// </summary>
public sealed record LondonSearchProgress(
    IReadOnlyList<SolicitorSearchResult>? Listings,
    IReadOnlyList<string> AreaNames,
    int AreasChecked,
    int TotalAreas,
    int FailedAreas);
