using DoggoDex.Api.Auth;
using DoggoDex.Api.Infrastructure;
using DoggoDex.Api.Models;
using DoggoDex.Api.RateLimiting;
using DoggoDex.Shared.Auth;
using DoggoDex.Shared.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;

namespace DoggoDex.Api.Controllers;

[ApiController]
[Route("api/auth")]
public class AuthController(
    AppDbContext db,
    IPasswordHasher<User> hasher,
    ITokenService tokens,
    LoginAttemptTracker attempts) : ControllerBase
{
    [HttpPost("register")]
    [AllowAnonymous]
    [EnableRateLimiting(RateLimitingExtensions.AuthPolicy)]
    public async Task<ActionResult<AuthResponse>> Register(RegisterRequest request)
    {
        if (request.Role == UserRole.Admin)
        {
            ModelState.AddModelError(nameof(request.Role), "Admin accounts cannot be self-registered.");
            return ValidationProblem(ModelState);
        }

        var email = NormalizeEmail(request.Email);

        if (await db.Users.AnyAsync(u => u.Email == email))
            return Conflict(new ProblemDetails { Title = "That email is already registered." });

        var user = new User
        {
            Email = email,
            Role = request.Role
        };
        user.PasswordHash = hasher.HashPassword(user, request.Password);

        db.Users.Add(user);
        await db.SaveChangesAsync();

        return Ok(BuildResponse(user));
    }

    [HttpPost("login")]
    [AllowAnonymous]
    [EnableRateLimiting(RateLimitingExtensions.AuthPolicy)]
    public async Task<ActionResult<AuthResponse>> Login(LoginRequest request)
    {
        var invalid = new ProblemDetails { Title = "Invalid email or password." };
        var email = NormalizeEmail(request.Email);

        // Checked before the account is looked up, and for every address: an attacker who has locked one address
        // learns nothing about whether it exists, because the answer is identical either way.
        if (await attempts.LockedForAsync(email, HttpContext.RequestAborted) is { } lockedFor)
        {
            return LockedOut(lockedFor);
        }

        var user = await db.Users.FirstOrDefaultAsync(u => u.Email == email);
        if (user is null)
        {
            // Counted exactly like a wrong password on a real account, which is what keeps the two
            // indistinguishable.
            await attempts.RegisterFailureAsync(email, HttpContext.RequestAborted);
            return Unauthorized(invalid);
        }

        var verification = hasher.VerifyHashedPassword(user, user.PasswordHash, request.Password);
        if (verification == PasswordVerificationResult.Failed)
        {
            await attempts.RegisterFailureAsync(email, HttpContext.RequestAborted);
            return Unauthorized(invalid);
        }

        if (verification == PasswordVerificationResult.SuccessRehashNeeded)
        {
            user.PasswordHash = hasher.HashPassword(user, request.Password);
            await db.SaveChangesAsync();
        }

        // A successful sign-in proves the owner is present, so the failures stop counting.
        await attempts.ClearAsync(email, HttpContext.RequestAborted);

        return Ok(BuildResponse(user));
    }

    [HttpGet("me")]
    [Authorize]
    public async Task<ActionResult<UserInfo>> Me()
    {
        var user = await db.Users.AsNoTracking()
            .FirstOrDefaultAsync(u => u.Id == User.GetUserId());

        return user is null ? Unauthorized() : Ok(ToInfo(user));
    }

    private AuthResponse BuildResponse(User user)
    {
        var (token, expires) = tokens.CreateToken(user, user.Role);
        return new AuthResponse { Token = token, ExpiresAtUtc = expires, User = ToInfo(user) };
    }

    /// <summary>
    /// 429 with a <c>Retry-After</c>, which is what makes the lock something a client can obey instead of a wall
    /// it retries into. The body is the same ProblemDetails for a locked address whether or not an account exists.
    /// </summary>
    private ActionResult LockedOut(TimeSpan remaining)
    {
        Response.Headers.RetryAfter =
            Math.Ceiling(remaining.TotalSeconds).ToString(System.Globalization.CultureInfo.InvariantCulture);

        return StatusCode(StatusCodes.Status429TooManyRequests, new ProblemDetails
        {
            Status = StatusCodes.Status429TooManyRequests,
            Title = "Too many sign-in attempts.",
            Detail = "This address is locked for a few minutes after too many failed sign-ins. Wait for the lock to "
                + "expire and try again."
        });
    }

    private static UserInfo ToInfo(User user) => new()
    {
        Id = user.Id,
        Email = user.Email,
        Role = user.Role
    };

    private static string NormalizeEmail(string email) => email.Trim().ToLowerInvariant();
}
