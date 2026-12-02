using DoggoDex.Api.Auth;
using DoggoDex.Api.Infrastructure;
using DoggoDex.Api.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.OpenApi.Models;

var builder = WebApplication.CreateBuilder(args);

var rawConnection = builder.Configuration.GetConnectionString("DefaultConnection")
    ?? throw new InvalidOperationException("Missing ConnectionStrings:DefaultConnection");
var connectionString = DatabaseUrl.ToNpgsql(rawConnection);

builder.Services.AddDbContext<AppDbContext>(o => o
    .UseNpgsql(connectionString)
    .AddInterceptors(new SlugSaveChangesInterceptor()));

builder.Services.AddDoggoDexAuth(builder.Configuration);
builder.Services.AddScoped<SearchService>();
builder.Services.AddHealthChecks();
builder.Services.AddControllers();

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

app.MapHealthChecks("/health");
app.UseAuthentication();   // must come before UseAuthorization
app.UseAuthorization();
app.MapControllers();

app.Run();

// Exposed so WebApplicationFactory<Program> in the test project can boot the API.
public partial class Program { }
