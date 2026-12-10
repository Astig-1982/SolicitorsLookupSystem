namespace SolicitorsLookupSystem.Client.SolicitorsServices.Models;

/// <summary>
/// An HTML page returned by Solicitors.com.
/// </summary>
/// <param name="PageUri">The final page URL, used to resolve relative links in the HTML.</param>
/// <param name="Html">The raw response body for the parser.</param>
public sealed record SolicitorsComPage(Uri PageUri, string Html);
