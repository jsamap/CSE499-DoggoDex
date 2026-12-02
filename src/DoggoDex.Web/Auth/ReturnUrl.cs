namespace DoggoDex.Web.Auth;

/// <summary>
/// Validates the <c>returnUrl</c> a signed-out visitor arrives with, and builds the sign-in link that carries
/// it. Sign-in must land the user back where they were; it must never become an open redirect, so only a
/// path on this site is accepted.
/// </summary>
/// <remarks>
/// The rules mirror ASP.NET Core's <c>UrlHelperBase.IsLocalUrl</c> (the <c>Url.IsLocalUrl</c> MVC call),
/// which is not reachable from a Blazor component — there is no <c>IUrlHelper</c> outside MVC. A URL is
/// local when it starts with a single <c>/</c>: not <c>//host</c> (protocol-relative) and not
/// <c>/\host</c> (which browsers treat as protocol-relative), no backslash anywhere, and no scheme. The
/// tests pin the bypass set rather than the happy path alone.
/// </remarks>
public static class ReturnUrl
{
    /// <summary>Where to go when there is no usable <c>returnUrl</c>.</summary>
    public const string Home = "/";

    /// <summary>
    /// <paramref name="candidate"/> when it is a local path worth returning to, otherwise <see cref="Home"/>.
    /// A <c>returnUrl</c> of the sign-in page itself is dropped: bouncing back to /login after signing in
    /// would look like the sign-in failed.
    /// </summary>
    public static string Sanitize(string? candidate) =>
        IsLocal(candidate) && !IsSignIn(candidate!) ? candidate! : Home;

    /// <summary>
    /// True when <paramref name="url"/> is a path on this site. Deliberately strict: a relative path is
    /// required, so an absolute URL, a scheme, a backslash or a second leading slash is refused.
    /// </summary>
    public static bool IsLocal(string? url)
    {
        if (string.IsNullOrWhiteSpace(url))
        {
            return false;
        }

        var value = url.Trim();

        // Anything that is not a path is not local. "#fragment" and "?query" are excluded too: they are
        // harmless, but the sign-in flow only ever needs a path, and accepting less is easier to audit.
        if (value[0] != '/' || value.Length == 1)
        {
            return false;
        }

        // "//host" and "/\host" both leave the site in a browser, and "\" can be read as "/" by some stacks.
        if (value[1] == '/' || value[1] == '\\' || value.Contains('\\', StringComparison.Ordinal))
        {
            return false;
        }

        // A path cannot contain a scheme; reject "http://", "javascript:" and friends even mid-string.
        return !value.Contains("://", StringComparison.Ordinal)
            && Uri.TryCreate(value, UriKind.Relative, out _);
    }

    /// <summary>
    /// The sign-in URL to send a visitor to, carrying where they were and optionally why they were sent.
    /// </summary>
    public static string Login(string? returnUrl, string? reason = null)
    {
        var parameters = new List<string>();

        var target = Sanitize(returnUrl);
        if (target != Home)
        {
            parameters.Add($"returnUrl={Uri.EscapeDataString(target)}");
        }

        if (!string.IsNullOrWhiteSpace(reason))
        {
            parameters.Add($"reason={Uri.EscapeDataString(reason.Trim())}");
        }

        return parameters.Count == 0
            ? AuthCookie.LoginPath
            : $"{AuthCookie.LoginPath}?{string.Join('&', parameters)}";
    }

    private static bool IsSignIn(string url) =>
        url.Equals(AuthCookie.LoginPath, StringComparison.OrdinalIgnoreCase)
        || url.StartsWith($"{AuthCookie.LoginPath}?", StringComparison.OrdinalIgnoreCase)
        || url.StartsWith($"{AuthCookie.LoginPath}/", StringComparison.OrdinalIgnoreCase)
        || url.StartsWith($"{AuthCookie.LoginPath}#", StringComparison.OrdinalIgnoreCase);
}
