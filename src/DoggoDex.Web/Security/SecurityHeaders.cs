using DoggoDex.Web.Api;

namespace DoggoDex.Web.Security;

/// <summary>
/// Response headers for the pages, including a <b>report-only</b> Content-Security-Policy.
/// </summary>
/// <remarks>
/// <para>
/// The policy is report-only on purpose and must stay that way: Blazor's own framework script, the enhanced
/// navigation it installs and the SignalR circuit all add things a strict policy would block, and a blocked
/// framework script does not degrade the page — it removes the app. Until every one of those is accounted
/// for, the header's job is to tell us what a real policy would have to allow, and it does that from the
/// browser console and any report endpoint an operator configures. See docs/SECURITY.md.
/// </para>
/// <para>
/// The API origin is read from the same <c>ApiBaseUrl</c> the typed clients use, so a deployment that points
/// at a different API does not need a second place to remember. Images may come from that origin (a profile
/// photo URL is a URL, not necessarily ours) and <c>data:</c> (inline icons and the avatar initials are
/// rendered, not fetched, but <c>data:</c> is cheap to allow and ends a class of stray violations).
/// </para>
/// </remarks>
public static class SecurityHeaders
{
    public const string ContentSecurityPolicyHeader = "Content-Security-Policy-Report-Only";

    /// <summary>Registers the header middleware. Call before anything that can answer a request.</summary>
    public static IApplicationBuilder UseDoggoDexSecurityHeaders(
        this IApplicationBuilder app,
        IConfiguration configuration,
        IHostEnvironment environment)
    {
        var apiOrigin = ApiConfiguration.ResolveBaseAddress(configuration, environment).GetLeftPart(UriPartial.Authority);
        var contentSecurityPolicy = BuildContentSecurityPolicy(apiOrigin);

        return app.Use((context, next) =>
        {
            var headers = context.Response.Headers;

            headers["X-Content-Type-Options"] = "nosniff";
            // A shared profile link is a normal thing to post; the path is worth sending on, the query is not.
            headers["Referrer-Policy"] = "strict-origin-when-cross-origin";
            // Belt and braces with frame-ancestors below: nothing here is designed to be embedded.
            headers["X-Frame-Options"] = "DENY";
            headers["Permissions-Policy"] = "camera=(), microphone=(), geolocation=(), payment=(), usb=(), magnetometer=(), gyroscope=()";
            headers[ContentSecurityPolicyHeader] = contentSecurityPolicy;

            return next();
        });
    }

    /// <summary>
    /// The policy itself, exposed so a test can assert its shape without starting a server.
    /// </summary>
    internal static string BuildContentSecurityPolicy(string apiOrigin) => string.Join("; ",
        [
            "default-src 'self'",
            // 'unsafe-inline' is what Blazor's import map and inline bootstrapping need today; 'unsafe-eval'
            // is not granted — the circuit does not need it, and granting it would make the policy decorative.
            "script-src 'self' 'unsafe-inline'",
            // Google Fonts' stylesheet plus the inline style width on the review metric bars.
            "style-src 'self' 'unsafe-inline' https://fonts.googleapis.com",
            "font-src 'self' https://fonts.gstatic.com data:",
            $"img-src 'self' data: {apiOrigin}",
            // The Blazor circuit (websockets) and anything the app itself fetches with fetch/XHR.
            $"connect-src 'self' ws: wss: {apiOrigin}",
            "form-action 'self'",
            "frame-ancestors 'none'",
            "base-uri 'self'",
            "object-src 'none'"
        ]);
}
