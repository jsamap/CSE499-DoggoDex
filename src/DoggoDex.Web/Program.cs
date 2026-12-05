using DoggoDex.Web.Api;
using DoggoDex.Web.Auth;
using DoggoDex.Web.Components;
using DoggoDex.Web.Routing;
using DoggoDex.Web.Security;
using Microsoft.AspNetCore.HttpOverrides;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.
builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents();

// Before the API clients: HttpContextApiTokenStore reads the current user through this accessor, and it is
// the one thing that makes a singleton token store safe to share between requests.
builder.Services.AddHttpContextAccessor();

// Data sources (profiles, search, reviews, dogs). Api:UseMocks only turns on in Development
// (appsettings.Development.json): the fallback is false so a deployment that forgets to set it talks
// to the real API instead of quietly rendering seeded mock profiles. Every client — the interfaces
// below, plus the account pages' owner and dog clients — is registered in
// Api/ApiServiceCollectionExtensions.cs, which is also the single place that resolves ApiBaseUrl and
// attaches the bearer token.
builder.Services.AddDoggoDexApi(builder.Configuration, builder.Environment);

// E1: cookie sign-in for the web app, holding the API's JWT inside an HttpOnly ticket (Auth/AuthCookie.cs).
builder.Services.AddDoggoDexAuth(builder.Environment);

var app = builder.Build();

// First, before anything reads the scheme or the client's address: Render terminates TLS at its edge and
// forwards X-Forwarded-Proto/For, so without this the app would believe every request arrived over plain
// HTTP. That matters in two visible places — the redirect to https would become a redirect loop, and the auth
// cookie's Secure flag (always on outside Development) would be dropped by the browser because the app told it
// the connection was insecure. Render's proxy addresses are neither fixed nor published, so the known
// networks/proxies lists are cleared: the app is only ever reachable through that proxy, and the immediate
// peer is therefore the only hop worth trusting.
var forwardedHeaders = new ForwardedHeadersOptions
{
    ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto
};
forwardedHeaders.KnownIPNetworks.Clear();
forwardedHeaders.KnownProxies.Clear();
app.UseForwardedHeaders(forwardedHeaders);

app.UseDoggoDexSecurityHeaders(builder.Configuration, builder.Environment);

// Configure the HTTP request pipeline.
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
    // HSTS and the https redirect are Production-only, and both sit after the forwarded headers above:
    // Render has already terminated TLS, so a request that arrived as https must not be redirected again —
    // that is the loop this ordering prevents. In Development neither runs: redirection would send a
    // developer to an https port nothing is listening on, and HSTS would pin it in the browser afterwards.
    // The default HSTS value is 30 days. You may want to change this for production scenarios, see https://aka.ms/aspnetcore-hsts.
    app.UseHsts();
    app.UseHttpsRedirection();
}

// An API 401 becomes a trip to /login?returnUrl=… (Auth/SignInRedirectMiddleware).
//
// AFTER the exception handler, deliberately. A later-registered middleware is the inner one, so this is the
// first thing the exception the page's rendering throws passes through — which is what lets it answer with a
// redirect. The previous order (before the handler) made it the outer one, so outside Development the handler
// saw the exception first and turned a signed-out visitor into a 500. Development has no exception handler,
// which is why the redirect kept looking healthy in local runs and in this project's tests.
app.UseSignInRedirect();

app.UseStatusCodePagesWithReExecute("/not-found", createScopeForStatusCodePages: true);

// Authentication before authorization, and both before the endpoints that read the user.
app.UseAuthentication();

// DOG-9: after authentication (it needs the cookie's claims) and before anything renders, renew a session whose
// access token has expired or is about to. It never runs for /login, /register, /logout or a static asset, and it
// signs the visitor out with the usual message when the API refuses the refresh — no JavaScript involved.
app.UseTokenRefresh();

app.UseAuthorization();

app.UseAntiforgery();

app.MapStaticAssets();
app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode();

// POST /logout — the only endpoint of its own the web app needs in E1.
app.MapDoggoDexAuthEndpoints();

// GET /dogs/{id} → /p/{slug} (Routing/LegacyRoutes.cs): an address from before profiles were slugs.
app.MapDoggoDexLegacyRoutes();


app.Run();

/// <summary>
/// The entry point, named so <c>WebApplicationFactory&lt;Program&gt;</c> can start this app in tests.
/// </summary>
public partial class Program;
