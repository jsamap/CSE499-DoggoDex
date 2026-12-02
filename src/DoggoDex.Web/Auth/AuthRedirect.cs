namespace DoggoDex.Web.Auth;

/// <summary>
/// The one way a server-rendered form ends a successful POST: a redirect. The site renders statically, so
/// there is no circuit to navigate and no <c>NavigationException</c> to lean on — the response is redirected
/// directly, which also means the browser's address bar and the reload button both behave.
/// </summary>
public static class AuthRedirect
{
    /// <summary>
    /// Sends the browser to <paramref name="url"/> and reports whether it worked. False means the response had
    /// already started — the component then renders a "you're signed in" card instead of an error, because by
    /// then the only thing left to do is give the visitor a link.
    /// </summary>
    public static bool Try(HttpContext? httpContext, string url)
    {
        if (httpContext is not { Response.HasStarted: false })
        {
            return false;
        }

        httpContext.Response.Redirect(url);

        return true;
    }
}
