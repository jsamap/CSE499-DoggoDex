using DoggoDex.Api.Auth;
using DoggoDex.Api.Infrastructure;
using DoggoDex.Api.Photos;
using DoggoDex.Api.RateLimiting;
using DoggoDex.Api.Security;
using DoggoDex.Api.Services;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Microsoft.OpenApi.Models;

var builder = WebApplication.CreateBuilder(args);

var rawConnection = builder.Configuration.GetConnectionString("DefaultConnection")
    ?? throw new InvalidOperationException("Missing ConnectionStrings:DefaultConnection");
var connectionString = DatabaseUrl.ToNpgsql(rawConnection);

builder.Services.AddDbContext<AppDbContext>(o => o
    .UseNpgsql(connectionString)
    .AddInterceptors(new SlugSaveChangesInterceptor()));

builder.Services.AddDoggoDexAuth(builder.Configuration);
builder.Services.AddDoggoDexRateLimiting();
builder.Services.AddScoped<SearchService>();
builder.Services.AddHealthChecks();
builder.Services.AddControllers();

// DOG-15: photos live in PostgreSQL (Render's free services have an ephemeral filesystem), behind an
// abstraction so a future sprint can swap in object storage without touching the controller.
builder.Services.Configure<PhotoOptions>(builder.Configuration.GetSection(PhotoOptions.SectionName));
builder.Services.AddScoped<IPhotoStorage, DatabasePhotoStorage>();

builder.Services.AddScoped<RatingAggregationService>();

// --- ADD SWAGGER SERVICES ---
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(options => 
{
    //enable swagger to use JWT authentication
    options.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
    {
        Name = "Authorization",
        Type = SecuritySchemeType.Http,
        Scheme = "bearer",
        BearerFormat = "JWT",
        In = ParameterLocation.Header,
        Description = "Enter your JWT token"
    });

    options.AddSecurityRequirement(new OpenApiSecurityRequirement
    {
        {
            new OpenApiSecurityScheme
            {
                Reference = new OpenApiReference
                {
                    Type = ReferenceType.SecurityScheme,
                    Id = "Bearer"
                }
            },
            Array.Empty<string>()
        }
    });
});

var app = builder.Build();

// Before the database is touched: a deployment with a missing or too-short Jwt:Key must stop before it
// applies migrations, not after. ValidateOnStart only runs when the host starts, which is below this block,
// so a misconfigured boot used to migrate first and die second (docs/QA-platform.md, finding 1). Resolving the
// options runs the same Validate rule the startup check would.
_ = app.Services.GetRequiredService<IOptions<JwtOptions>>().Value;

// --- AUTOMATIC MIGRATION & SEEDING ---
using (var scope = app.Services.CreateScope())
{
    var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    await dbContext.Database.MigrateAsync();

    // Demo data is opt-in outside Development (Seed:Enabled) and defaults to off, so Production is never
    // seeded. The published SeedPassword and the Admin account go further and never leave Development, even
    // with Seed:Enabled=true: see SeedPolicy.
    if (SeedPolicy.IsSeedingEnabled(builder.Configuration, builder.Environment))
    {
        var allowDemoAccounts = SeedPolicy.AllowsDemoAccounts(builder.Environment);

        await DbSeeder.SeedAsync(dbContext, allowDemoAccounts);

        app.Logger.LogInformation(
            "Seeding ran in {Environment} (Seed:Enabled={SeedingEnabled}, demo accounts={AllowDemoAccounts}).",
            builder.Environment.EnvironmentName,
            builder.Configuration.GetValue<bool>(SeedPolicy.EnabledKey),
            allowDemoAccounts);
    }
    else
    {
        app.Logger.LogInformation(
            "Seeding disabled in {Environment}. Set {Key}=true to seed demo data.",
            builder.Environment.EnvironmentName,
            SeedPolicy.EnabledKey);
    }
}

// First in the pipeline, before anything reads the scheme or the client's address: Render terminates TLS at
// its edge and forwards X-Forwarded-Proto/For, so the API would otherwise believe every call arrived over
// plain HTTP from the proxy's own address. That matters twice — the per-IP rate limiter would throttle the
// proxy instead of its client, and the https redirect below would loop — which is why the known
// networks/proxies lists are cleared: Render's proxy addresses are neither fixed nor published, the app is
// only reachable through that proxy, and the immediate peer is therefore the only hop worth trusting.
// (docs/SECURITY.md records this as a deliberate, environment-specific choice.)
var forwardedHeaders = new ForwardedHeadersOptions
{
    ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto
};
forwardedHeaders.KnownIPNetworks.Clear();
forwardedHeaders.KnownProxies.Clear();
app.UseForwardedHeaders(forwardedHeaders);

app.UseDoggoDexSecurityHeaders();

// Both of these are Production-only on purpose: a developer running the API over http://localhost:5020
// would get a redirect to an https port that is not listening, and HSTS would then pin that scheme in the
// browser for the whole machine. Note the order — HSTS first, and both after the forwarded headers, so a
// request Render already terminated as TLS is not redirected again.
if (!app.Environment.IsDevelopment())
{
    app.UseHsts();

    // The health check is exempt from the redirect on purpose. Render's health checker calls the path
    // directly on the container's port, so it arrives as plain HTTP with no X-Forwarded-Proto to say
    // otherwise — and a 307 to an https port nothing is listening on reads as "unhealthy", which fails the
    // deploy. Every other path keeps the redirect: behind Render's proxy it never fires (the proxy says
    // https), and on a direct plain-HTTP request it is exactly what should happen.
    app.UseWhen(
        context => !context.Request.Path.StartsWithSegments("/health"),
        branch => branch.UseHttpsRedirection());
}

// --- ENABLE SWAGGER MIDDLEWARE ---
if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI(options =>
    {
        options.SwaggerEndpoint("/swagger/v1/swagger.json", "DoggoDex API V1");
        options.RoutePrefix = "swagger";
    });
}

// After routing (so [EnableRateLimiting] on an action is visible as endpoint metadata) and before
// authentication: a throttled request should cost the server as little as possible.
app.UseRateLimiter();

app.MapHealthChecks("/health");
app.UseAuthentication();   // must come before UseAuthorization
app.UseAuthorization();
app.MapControllers();

app.Run();

// Exposed so WebApplicationFactory<Program> in the test project can boot the API.
public partial class Program { }
