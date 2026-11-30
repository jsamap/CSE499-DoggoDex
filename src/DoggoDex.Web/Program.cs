using DoggoDex.Web.Api;
using DoggoDex.Web.Components;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.
builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents();

// Data sources (profiles, search, reviews). Api:UseMocks only turns on in Development
// (appsettings.Development.json): the fallback is false so a deployment that forgets to set it talks
// to the real API instead of quietly rendering seeded mock profiles. Both paths emit the same
// DoggoDex.Shared DTOs. Registration lives in Api/ApiServiceCollectionExtensions.cs.
builder.Services.AddDoggoDexApi(builder.Configuration);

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