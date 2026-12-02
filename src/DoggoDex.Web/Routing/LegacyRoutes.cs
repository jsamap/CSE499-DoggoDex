using DoggoDex.Shared.Profiles;
using DoggoDex.Web.Api;
using DoggoDex.Web.Auth;

namespace DoggoDex.Web.Routing;

/// <summary>
/// An address that moved, answered at the edge instead of by a page.
/// </summary>
/// <remarks>
/// <c>GET /dogs/{id}</c> was this app's first dog page (an interactive Bootstrap view that could edit and
/// remove the dog). A dog's public address is now its slug — <c>/p/{slug}</c> — so an old bookmark, or a link
/// someone pasted into a chat, still lands on the profile instead of a 404. It is an endpoint rather than a
/// component because there is nothing to render: the whole answer is a status code and a <c>Location</c>.
/// </remarks>
public static class LegacyRoutes
{
    /// <summary>The route the old page answered.</summary>
    public const string DogByIdPath = "/dogs/{id:guid}";

    /// <summary>Maps the legacy routes. Call after <c>MapRazorComponents</c>; order does not matter.</summary>
    public static IEndpointRouteBuilder MapDoggoDexLegacyRoutes(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet(DogByIdPath, async (Guid id, IDogApi dogs) =>
        {
            AccountOutcome<DogResponse> dog;

            try
            {
                dog = await dogs.GetAsync(id);
            }
            catch (SignInRequiredException)
            {
                // GET api/dogs/{id} is anonymous today, so this is only a guard: if that ever changes, an old
                // link asks for a sign-in and comes back to itself afterwards rather than becoming a 500.
                return Results.Redirect(ReturnUrl.Login($"/dogs/{id}", "required"));
            }
            catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException)
            {
                // Not a 404: the profile exists as far as anyone knows, the service that has to resolve it is down.
                return Results.Problem(
                    title: "The profile service is unreachable right now.",
                    statusCode: StatusCodes.Status503ServiceUnavailable);
            }

            if (dog.Status == AccountOutcomeStatus.NotFound || dog.Value is null)
            {
                return dog.Status == AccountOutcomeStatus.Unavailable
                    ? Results.Problem(
                        title: dog.Message ?? "The profile service could not answer.",
                        statusCode: StatusCodes.Status503ServiceUnavailable)
                    : Results.NotFound();
            }

            // A seeded or imported row could in principle arrive without a slug; the lookup endpoint also
            // accepts the legacy shareable id, so that is the fallback rather than a broken link.
            var key = string.IsNullOrWhiteSpace(dog.Value.Slug) ? dog.Value.ShareableId : dog.Value.Slug;

            // 302, not 301: a permanent redirect is cached by the browser indefinitely, and a slug is data that
            // can be regenerated — a cached 301 would then send every visitor to a dead address.
            return Results.Redirect($"/p/{Uri.EscapeDataString(key)}");
        });

        return endpoints;
    }
}
