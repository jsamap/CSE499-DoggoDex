using DoggoDex.Shared.Reviews;
using DoggoDex.Web.Routing;

namespace DoggoDex.Web.Reviews;

/// <summary>How a profile's review list is ordered. <see cref="Newest"/> is the API's own order.</summary>
public enum ReviewSort
{
    /// <summary>Newest first — the order <c>GET api/reviews</c> already returns.</summary>
    Newest,

    /// <summary>Highest <see cref="ReviewResponse.OverallRating"/> first.</summary>
    Highest,

    /// <summary>Lowest <see cref="ReviewResponse.OverallRating"/> first.</summary>
    Lowest
}

/// <summary>
/// Review ordering (DOG-22), read from <c>?sort=</c> and applied to the list the API returns.
/// </summary>
/// <remarks>
/// <para>
/// Sorting happens here rather than at the API because <c>GET api/reviews</c> answers every approved review
/// for one target as a bare array with a fixed newest-first order. The web app is the only consumer that
/// offers a choice, so the choice stays in the web app and the API contract is untouched.
/// </para>
/// <para>
/// Every ordering ends with the same two tie-breakers — <c>CreatedAt</c> descending, then <c>Id</c> ascending —
/// so it is a <b>total</b> order. Without that, two reviews with the same score could swap places between two
/// requests and a reviewer could appear on page 1 and page 2 of the same list.
/// </para>
/// </remarks>
public static class ReviewSorting
{
    /// <summary>The query-string key, so the link, the form field and this parser cannot drift apart.</summary>
    public const string QueryKey = "sort";

    /// <summary>The value used in a URL, or null for <see cref="ReviewSort.Newest"/> (the default).</summary>
    public static string? ToQuery(ReviewSort sort) => sort switch
    {
        ReviewSort.Highest => "highest",
        ReviewSort.Lowest => "lowest",
        _ => null
    };

    /// <summary>
    /// A sort from a raw query value. Anything unrecognised — absent, empty, mismatched case, an invented
    /// value — is <see cref="ReviewSort.Newest"/>, so a hand-edited URL can never produce an empty list or an
    /// error page.
    /// </summary>
    public static ReviewSort Parse(string? raw) => raw?.Trim().ToLowerInvariant() switch
    {
        "highest" => ReviewSort.Highest,
        "lowest" => ReviewSort.Lowest,
        _ => ReviewSort.Newest
    };

    /// <summary>The sort this request asked for, from <c>?sort=</c> on <paramref name="url"/>.</summary>
    public static ReviewSort Of(string url) => Parse(PageUrl.Value(url, QueryKey));

    /// <summary>The label a visitor reads for <paramref name="sort"/>.</summary>
    public static string Label(ReviewSort sort) => sort switch
    {
        ReviewSort.Highest => "Highest rated first",
        ReviewSort.Lowest => "Lowest rated first",
        _ => "Newest first"
    };

    /// <summary>
    /// <paramref name="reviews"/> in <paramref name="sort"/> order. The input is not modified, and the result
    /// is a new list: the caller slices pages out of it.
    /// </summary>
    public static IReadOnlyList<ReviewResponse> Order(IEnumerable<ReviewResponse> reviews, ReviewSort sort) =>
        sort switch
        {
            ReviewSort.Highest => reviews
                .OrderByDescending(review => review.OverallRating)
                .ThenByDescending(review => review.CreatedAt)
                .ThenBy(review => review.Id)
                .ToList(),

            ReviewSort.Lowest => reviews
                .OrderBy(review => review.OverallRating)
                .ThenByDescending(review => review.CreatedAt)
                .ThenBy(review => review.Id)
                .ToList(),

            // Not the API's order by accident: restated with the same tie-breakers everything else uses, so
            // "newest" is one page of one total order rather than a page of whatever the database returned.
            _ => reviews
                .OrderByDescending(review => review.CreatedAt)
                .ThenBy(review => review.Id)
                .ToList()
        };
}
