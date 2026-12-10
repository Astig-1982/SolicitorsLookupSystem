using SolicitorsLookupSystem.Client.UI;
using SolicitorsLookupSystem.Client.SolicitorsServices.Services;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.
builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents();
builder.Services.AddHttpClient<ISolicitorsComClient, SolicitorsComClient>(client =>
{
    // Solicitors.com can return a placeholder body to requests without a User-Agent.
    client.DefaultRequestHeaders.UserAgent.ParseAdd("SolicitorsLookupSystem/1.0");
});
builder.Services.AddTransient<ISolicitorsSearchService, SolicitorsSearchService>();
builder.Services.AddTransient<ISolicitorsResultsParser, SolicitorsResultsParser>();
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<LondonAreaResultsCache>();
builder.Services.AddSingleton<SolicitorResultsCache>();

var app = builder.Build();

// Configure the HTTP request pipeline.
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
    // The default HSTS value is 30 days. You may want to change this for production scenarios, see https://aka.ms/aspnetcore-hsts.
    app.UseHsts();
}
app.UseStatusCodePagesWithReExecute("/not-found", createScopeForStatusCodePages: true);
app.UseHttpsRedirection();

app.UseAntiforgery();

app.MapStaticAssets();
app.MapGet("/images/infotrack-logo.png", () =>
{
    var logo = typeof(App).Assembly.GetManifestResourceStream("InfoTrackLogo.png")
        ?? throw new InvalidOperationException("The embedded InfoTrack logo is missing.");
    return Results.File(logo, "image/png");
});
app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode();

app.Run();
