using System.Text;
using DoggoDex.Api.Models;
using DoggoDex.Shared.Models;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.IdentityModel.Tokens;

namespace DoggoDex.Api.Auth;

public static class AuthServiceCollectionExtensions
{
    public static IServiceCollection AddDoggoDexAuth(this IServiceCollection services, IConfiguration config)
    {
        services.AddOptions<JwtOptions>()
            .Bind(config.GetSection(JwtOptions.SectionName))
            .Validate(o => Encoding.UTF8.GetByteCount(o.Key ?? "") >= 32,
                "Jwt:Key must be at least 32 characters.")
            .ValidateOnStart();

        var jwt = config.GetSection(JwtOptions.SectionName).Get<JwtOptions>() ?? new JwtOptions();

        // Users live in the shared AppDbContext (Models.User); only Identity's password
        // hashing primitive is used, so no Identity stores or extra tables are required.
        services.AddScoped<IPasswordHasher<User>, PasswordHasher<User>>();
        services.AddScoped<ITokenService, TokenService>();

        // DOG-9: the other half of a session. Refresh tokens are opaque, stored as a SHA-256 hash, rotated on every
        // use and revocable — which is the part a JWT cannot do.
        services.AddScoped<IRefreshTokenService, RefreshTokenService>();

        // DOG-9: failed sign-ins are counted per normalised e-mail and the address is locked for a few minutes
        // after too many. The clock is injected so a lock expiry can be tested without sleeping; the framework
        // does not register TimeProvider itself.
        services.Configure<LockoutOptions>(config.GetSection(LockoutOptions.SectionName));
        services.TryAddSingleton(TimeProvider.System);
        services.AddScoped<LoginAttemptTracker>();

        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
            .AddJwtBearer(o =>
            {
                o.MapInboundClaims = false;
                o.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidateIssuer = true,
                    ValidIssuer = jwt.Issuer,
                    ValidateAudience = true,
                    ValidAudience = jwt.Audience,
                    ValidateIssuerSigningKey = true,
                    IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwt.Key)),
                    ValidateLifetime = true,
                    ClockSkew = TimeSpan.FromMinutes(1),
                    NameClaimType = "name",
                    RoleClaimType = "role",

                    // Only the algorithm TokenService signs with is accepted. Without this the handler will
                    // honour any algorithm it has a key for, which is the opening for an "alg" swap — a token
                    // claiming a different family signed with the same secret, or "none" on a misconfigured
                    // handler. Pinning it makes that token fail validation instead of being trusted.
                    ValidAlgorithms = [SecurityAlgorithms.HmacSha256]
                };
            });

        services.AddAuthorizationBuilder()
            .AddPolicy(Policies.OwnerOnly, p => p.RequireRole(nameof(UserRole.Owner)))
            .AddPolicy(Policies.BusinessOnly, p => p.RequireRole(nameof(UserRole.Establishment)))
            .AddPolicy(Policies.AnyUser, p => p.RequireAuthenticatedUser());

        return services;
    }
}
