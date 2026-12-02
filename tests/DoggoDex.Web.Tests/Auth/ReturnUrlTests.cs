using DoggoDex.Web.Auth;

namespace DoggoDex.Web.Tests.Auth;

/// <summary>
/// <c>?returnUrl=</c> comes from the URL, so it is attacker-controlled. These tests pin the rule that signing in
/// can only ever land the visitor back on this site — the classic open-redirect payloads, not just the happy
/// path.
/// </summary>
public class ReturnUrlTests
{
    [Theory]
    [InlineData("/search")]
    [InlineData("/p/sky-the-lab")]
    [InlineData("/search?q=lab&page=2")]
    [InlineData("/profiles/abc-123#reviews")]
    public void LocalPaths_AreAccepted(string url)
    {
        Assert.True(ReturnUrl.IsLocal(url));
        Assert.Equal(url, ReturnUrl.Sanitize(url));
    }

    [Theory]
    [InlineData("https://evil.example/steal")]
    [InlineData("http://evil.example")]
    [InlineData("//evil.example")]
    [InlineData("///evil.example")]
    [InlineData("/\\evil.example")]
    [InlineData("/\\\\evil.example")]
    [InlineData("javascript:alert(1)")]
    [InlineData("http:/evil.example")]
    [InlineData("search")]
    [InlineData("#reviews")]
    [InlineData("?q=lab")]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(null)]
    public void AnythingThatLeavesTheSite_IsRefused(string? url)
    {
        Assert.False(ReturnUrl.IsLocal(url));
        Assert.Equal(ReturnUrl.Home, ReturnUrl.Sanitize(url));
    }

    [Theory]
    [InlineData("/login")]
    [InlineData("/login?returnUrl=%2Fsearch")]
    [InlineData("/Login")]
    public void TheSignInPageItself_IsNotAWorthwhileReturnTarget(string url)
    {
        // Bouncing back to /login after a successful sign-in looks like the sign-in failed, so it goes home.
        Assert.Equal(ReturnUrl.Home, ReturnUrl.Sanitize(url));
    }

    [Fact]
    public void TheSignInLink_CarriesTheIntendedPathAndTheReason()
    {
        Assert.Equal("/login?returnUrl=%2Fp%2Fsky&reason=expired", ReturnUrl.Login("/p/sky", "expired"));
    }

    [Fact]
    public void TheSignInLink_DropsAPathItWouldNotHonour()
    {
        // Nothing leaks through the link either: an external target is never echoed back into the query string.
        Assert.Equal("/login?reason=required", ReturnUrl.Login("https://evil.example", "required"));
    }

    [Fact]
    public void TheBareSignInLink_IsTheLoginPath()
    {
        Assert.Equal("/login", ReturnUrl.Login(null));
    }
}
