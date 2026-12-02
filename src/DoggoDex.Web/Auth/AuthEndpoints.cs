using Microsoft.AspNetCore.Antiforgery;

namespace DoggoDex.Web.Auth;

/// <summary>
/// The endpoints that only exist because a browser has to be able to ask for them with a form post.
/// </summary>
public static class AuthEndpoints
{
    /// <summary>
    /// <c>POST /logout</c>. A <b>post</b>, not a link: signing out has to be a deliberate, side-effecting
    /// request a GET (a prefetch, a stray image tag, a link in an e-mail) cannot trigger, and it carries an
    /// antiforgery token so another site cannot sign the visitor out either.
    /// </summary>
    public const string LogoutPath = "/logout";

    /// <summary>Maps the auth endpoints. Call after <c>MapRazorComponents</c>; order does not matter.</summary>
    public static IEndpointRouteBuilder MapDoggoDexAuthEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapPost(LogoutPath, async (HttpContext httpContext, IAntiforgery antiforgery) =>
        {
            // Validated explicitly: a route that takes no form fields gets no automatic antiforgery check, and
            // this one still changes state. A missing or stale token is a 400, not a silent sign-out.
            try
            {
                await antiforgery.ValidateRequestAsync(httpContext);
            }
            catch (AntiforgeryValidationException)
            {
                return Results.Problem(
                    title: "The sign-out request was rejected.",
                    detail: "Reload the page and try again.",
                    statusCode: StatusCodes.Status400BadRequest);
            }

            await AuthCookie.SignOutAsync(httpContext);

            // Post/redirect/get: a reload of the target must not re-post, and the visitor lands on a page that
            // no longer needs the cookie. The returnUrl is optional and, like the sign-in one, local only.
            return Results.LocalRedirect(
                ReturnUrl.Sanitize(httpContext.Request.Query["returnUrl"]));
        });

        return endpoints;
    }
}
