using DoggoDex.Web.Api;
using DoggoDex.Web.Components;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.
builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents();

// Data sources (profiles, search, reviews, dogs). Api:UseMocks only turns on in Development
// (appsettings.Development.json): the fallback is false so a deployment that forgets to set it talks
// to the real API instead of quietly rendering seeded mock profiles. Every client — the interfaces
// below and main's DoggoDexApiClient — is registered in Api/ApiServiceCollectionExtensions.cs, which
// is also the single place that resolves ApiBaseUrl and attaches the bearer token.
builder.Services.AddDoggoDexApi(builder.Configuration, builder.Environment);

// A profile slug that does not exist answers 404 instead of 200 with a "not found" body, which
// needs the HttpResponse from a statically rendered page (Components/Pages/Profile.razor).
builder.Services.AddHttpContextAccessor();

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
app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode();

app.Run();