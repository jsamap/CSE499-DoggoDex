namespace DoggoDex.Api.Security;

/// <summary>
/// Response headers the API sets on every answer. Cheap, and they close the whole class of "the browser
/// decided to sniff this JSON as HTML/script" and "someone framed the API's error page" problems.
/// </summary>
/// <remarks>
/// A CSP is deliberately absent: this app renders no HTML, so a policy would protect nothing, and the
/// web app — which does render HTML — carries its own (report-only) policy in
/// <c>src/DoggoDex.Web/Security/SecurityHeaders.cs</c>.
/// </remarks>
public static class SecurityHeaders
{
    /// <summary>Registers the header middleware. Call before anything that can answer a request.</summary>
    public static IApplicationBuilder UseDoggoDexSecurityHeaders(this IApplicationBuilder app) =>
        app.Use((context, next) =>
        {
            var headers = context.Response.Headers;

            headers["X-Content-Type-Options"] = "nosniff";
            // No outbound link in an API response needs to know where the request came from.
            headers["Referrer-Policy"] = "no-referrer";
            // Nothing in this app is meant to be framed; DENY is the stricter of the two spellings and the
            // one every browser this targets still honours.
            headers["X-Frame-Options"] = "DENY";
            // Swagger UI is HTML, but it is Development-only and needs no device APIs either.
            headers["Permissions-Policy"] = "camera=(), microphone=(), geolocation=(), payment=(), usb=(), magnetometer=(), gyroscope=()";
            headers["Cross-Origin-Resource-Policy"] = "same-site";

            return next();
        });
}
