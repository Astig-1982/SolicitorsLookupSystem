namespace SolicitorsLookupSystem.Client.SolicitorsServices.Models;

/// <summary>
/// A solicitor firm listing for the search results report.
/// </summary>
public sealed class SolicitorSearchResult
{
    /// <summary>
    /// Creates a result from a firm listing.
    /// </summary>
    /// <param name="firmName">The name of the firm.</param>
    /// <param name="location">The town, neighbourhood, or region shown for the office.</param>
    /// <param name="address">The street address, when available.</param>
    /// <param name="postcode">The office postcode, when available.</param>
    /// <param name="phoneNumber">The listed office telephone number, when available.</param>
    /// <param name="profileUri">The Solicitors.com listing URL, when available.</param>
    public SolicitorSearchResult(
        string firmName,
        string? location,
        string? address,
        string? postcode,
        string? phoneNumber,
        Uri? profileUri)
    {
        FirmName = firmName;
        Location = location;
        Address = address;
        Postcode = postcode;
        PhoneNumber = phoneNumber;
        ProfileUri = profileUri;
    }

    public string FirmName { get; }
    public string? Location { get; }
    public string? Address { get; }
    public string? Postcode { get; }
    public string? PhoneNumber { get; }
    public Uri? ProfileUri { get; }

    /// <summary>
    /// The London directory areas whose result pages contained this listing.
    /// </summary>
    public IReadOnlyList<string> LondonAreas { get; init; } = [];
}
