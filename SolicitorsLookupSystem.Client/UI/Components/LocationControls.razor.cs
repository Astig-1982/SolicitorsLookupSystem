using Microsoft.AspNetCore.Components;

namespace SolicitorsLookupSystem.Client.UI.Components;

public partial class LocationControls
{
    private string _newLocation = string.Empty;

    [Parameter, EditorRequired]
    public IReadOnlyList<string> Locations { get; set; } = [];

    [Parameter, EditorRequired]
    public IReadOnlySet<string> SelectedLocations { get; set; } = new HashSet<string>();

    [Parameter]
    public bool IsLoading { get; set; }

    [Parameter]
    public EventCallback<string> LocationToggled { get; set; }

    [Parameter]
    public EventCallback<string> LocationRemoved { get; set; }

    [Parameter]
    public EventCallback<string> LocationAdded { get; set; }

    private async Task AddLocationAsync()
    {
        var location = _newLocation.Trim();

        if (IsLoading || location.Length == 0)
            return;

        _newLocation = string.Empty;
        await LocationAdded.InvokeAsync(location);
    }
}
