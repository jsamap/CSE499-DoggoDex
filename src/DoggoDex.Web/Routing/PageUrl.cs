using System.Globalization;
using Microsoft.AspNetCore.WebUtilities;

namespace DoggoDex.Web.Routing;

/// <summary>
/// Query-string helpers for the statically rendered pages. URLs are built by hand because the site
/// renders on the server without a circuit: every filter, page and retry action has to be a real
/// link that survives a reload and can be shared or bookmarked.
/// </summary>
public static class PageUrl
{
    /// <summary>Raw value of <paramref name="key"/>, or null when it is absent or blank.</summary>
    public static string? Value(string url, string key)
    {
        var query = QueryHelpers.ParseQuery(Split(url).Query);

        return query.TryGetValue(key, out var values) && values.Count > 0 && !string.IsNullOrWhiteSpace(values[0])
            ? values[0]
            : null;
    }

    /// <summary>A 1-based page number from <paramref name="key"/>; anything unparseable means page 1.</summary>
    public static int PageOf(string url, string key = "page")
    {
        var raw = Value(url, key);

        return int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed) && parsed > 0
            ? parsed
            : 1;
    }

    /// <summary>
    /// The same URL with <paramref name="key"/> set, or with it removed when
    /// <paramref name="value"/> is null or blank. Other parameters are preserved.
    /// </summary>
    public static string Set(string url, string key, string? value)
    {
        var (path, queryString) = Split(url);
        var parameters = QueryHelpers.ParseQuery(queryString)
            .Where(parameter => !Is(parameter.Key, key))
            .SelectMany(parameter => parameter.Value.Select(item =>
                $"{Uri.EscapeDataString(parameter.Key)}={Uri.EscapeDataString((string?)item ?? string.Empty)}"))
            .ToList();

        if (!string.IsNullOrWhiteSpace(value))
        {
            parameters.Add($"{Uri.EscapeDataString(key)}={Uri.EscapeDataString(value)}");
        }

        return parameters.Count == 0 ? path : $"{path}?{string.Join('&', parameters)}";
    }

    /// <summary>Link to another page of the current view; page 1 keeps the bare URL.</summary>
    public static string SetPage(string url, int page) =>
        Set(url, "page", page > 1 ? page.ToString(CultureInfo.InvariantCulture) : null);

    /// <summary>Current path and query, for "reload this view" links.</summary>
    public static string Current(string url)
    {
        var (path, queryString) = Split(url);
        return $"{path}{queryString}";
    }

    /// <summary>
    /// The path of <paramref name="url"/>, without its query or fragment. Used as a form's <c>action</c> when
    /// submitting must drop the current filters — a GET form appends its own fields to exactly this value, so
    /// an action that kept <c>?page=3</c> would keep a visitor on a page that no longer exists.
    /// </summary>
    public static string PathOf(string url) => Split(url).Path;

    private static bool Is(string left, string right) => string.Equals(left, right, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Splits a URL into path and query. Deliberately not <c>new Uri(url)</c>: given a relative value
    /// such as "/search?q=sky" that constructor reads it as a file path and escapes the "?" to "%3F",
    /// so editing one of our own links would quietly corrupt it.
    /// </summary>
    private static (string Path, string Query) Split(string url)
    {
        if (Uri.TryCreate(url, UriKind.Absolute, out var absolute) && absolute.Scheme != Uri.UriSchemeFile)
        {
            return (absolute.AbsolutePath, absolute.Query);
        }

        var target = url;
        var fragment = target.IndexOf('#');
        if (fragment >= 0)
        {
            target = target[..fragment];
        }

        var mark = target.IndexOf('?');
        return mark < 0 ? (target, "") : (target[..mark], target[mark..]);
    }
}
