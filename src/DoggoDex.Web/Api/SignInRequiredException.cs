namespace DoggoDex.Web.Api;

/// <summary>
/// Raised when the API answers <c>401</c>: the endpoint needs a signed-in caller and the web app has no
/// token yet (DOG-11 brings sign-in). It is deliberately distinct from a transport failure — retrying
/// cannot help, so pages say "Sign in to continue" and link to /login instead of offering a retry.
/// </summary>
/// <remarks>
/// Only a <c>401</c> raises this. A <c>403</c> means the token exists but lacks the role, which is a
/// different story, and a <c>5xx</c> or a dead socket stays an <see cref="HttpRequestException"/> so the
/// generic retry card keeps covering those.
/// </remarks>
public sealed class SignInRequiredException(string message) : Exception(message);
