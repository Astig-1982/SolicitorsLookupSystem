# Solicitors Lookup System

A Blazor Interactive Server app that retrieves conveyancing solicitor listings from [Solicitors.com](https://www.solicitors.com/conveyancing.html). Results show the firm name, location, address, postcode, phone number and a link to the original listing where available. The table is sorted by location and then by firm name.

## Run locally

You need the **.NET 10 SDK** and an internet connection to retrieve live listings. The current app runs without a database or API key.

1. Clone or download and extract this repository, then open a terminal in the repository root, where `SolicitorsLookupSystem.slnx` is located.
2. On macOS or Windows, trust the ASP.NET Core development certificate if you haven’t already.

   ```bash
   dotnet dev-certs https --trust
   ```

3. Start the app using its HTTPS launch profile.

   ```bash
   dotnet run --project SolicitorsLookupSystem.Client --launch-profile https
   ```

4. Open [https://localhost:7198](https://localhost:7198). Keep the app running while you use it. Press **Ctrl+C** to stop it.

In VS Code with C# Dev Kit, you can also select **C#: SolicitorsLookupSystem.Client [https]** from the **Run and Debug** configuration picker.

## Use the app

- **Choose locations.** Bradford is selected and searched when the page opens. Select or deselect locations in the sidebar, enter a new one with **Add location**, or use **×** to remove a location from the sidebar. Removing a Results chip deselects that location.
- **Filter results.** Use **Firm name** and **Filter** to narrow the loaded rows. When London is selected, **London area** narrows the London rows and leaves other selected locations visible. **Clear** resets both filters.
- **Search London.** London covers many area pages, so the first search can take longer. Results appear in batches, with progress above the table, while you continue using the page. If an area fails, successful listings remain visible and the completion message indicates incomplete coverage.
- **Refresh results.** The app uses ASP.NET Core’s in-memory cache (`IMemoryCache`) to reuse results for recently searched locations and individual London areas. Cached results are treated as fresh for 24 hours. **Refresh results** fetches the selected locations again while keeping their existing rows visible. The cache clears when the app restarts.
- **View a profile.** Select **View Profile** to open the firm’s original Solicitors.com listing in a new tab.

## Future enhancements

- Add integration and unit tests.
- Connect the app to a SQL database and use Entity Framework Core for CRUD operations on saved search locations and preferences.
- Add authentication so each user can sign in and customise their search experience.
