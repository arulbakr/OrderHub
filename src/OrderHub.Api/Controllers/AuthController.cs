using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.Sqlite;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using OrderHub.Api.Data;
using OrderHub.Api.Models;
using OrderHub.Api.Services;

namespace OrderHub.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
[EnableRateLimiting(RateLimitPolicies.Auth)] // S19: brute-force protection
public class AuthController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly TokenService _tokens;
    private readonly IPasswordService _passwords;
    private readonly LoginLockout _lockout;
    private readonly ILogger<AuthController> _logger;

    public AuthController(AppDbContext db, TokenService tokens, IPasswordService passwords,
        LoginLockout lockout, ILogger<AuthController> logger)
    {
        _db = db;
        _tokens = tokens;
        _passwords = passwords;
        _lockout = lockout;
        _logger = logger;
    }

    private static string Normalize(string email) => email.Trim().ToLowerInvariant();

    // S7: binds RegisterRequest, not the User entity. Role and tier are always set here.
    [HttpPost("register")]
    public async Task<ActionResult<UserDto>> Register([FromBody] RegisterRequest request, CancellationToken ct)
    {
        var email = Normalize(request.Email);

        if (await _db.Users.AnyAsync(u => u.Email == email, ct))
        {
            return Problem(statusCode: StatusCodes.Status409Conflict, title: "Email already registered");
        }

        var user = new User
        {
            Email = email,
            Role = Roles.Customer,
            Tier = CustomerTier.Standard,
            CreatedAt = DateTime.UtcNow
        };
        user.PasswordHash = _passwords.Hash(user, request.Password);

        _db.Users.Add(user);
        try
        {
            await _db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (ex.InnerException is SqliteException { SqliteErrorCode: 19 })
        {
            // C14: two registrations raced past the check above; the unique index caught the second.
            return Problem(statusCode: StatusCodes.Status409Conflict, title: "Email already registered");
        }

        _logger.LogInformation("Registered user {UserId}", user.Id);

        // S11: a DTO, never the entity with its PasswordHash.
        return Created($"/api/users/{user.Id}", UserDto.From(user));
    }

    [HttpPost("login")]
    public async Task<ActionResult<LoginResponse>> Login([FromBody] LoginRequest request, CancellationToken ct)
    {
        var email = Normalize(request.Email);

        if (_lockout.IsLockedOut(email))
        {
            _logger.LogWarning("Login rejected: account temporarily locked");
            return Problem(statusCode: StatusCodes.Status429TooManyRequests,
                title: "Too many failed login attempts. Try again later.");
        }

        var user = await _db.Users.FirstOrDefaultAsync(u => u.Email == email, ct);

        var result = user is null ? PasswordCheck.Failed : _passwords.Verify(user, request.Password);
        if (user is null)
        {
            // Spend the same hashing time as a real check so response time does not reveal unknown emails.
            _passwords.Hash(new User(), request.Password);
        }

        if (result == PasswordCheck.Failed)
        {
            _lockout.RecordFailure(email);
            // S12: never log the password; log the outcome and the user ID only.
            if (user is null)
                _logger.LogWarning("Failed login for unknown account");
            else
                _logger.LogWarning("Failed login for user {UserId}", user.Id);

            return Problem(statusCode: StatusCodes.Status401Unauthorized, title: "Invalid email or password");
        }

        if (user is null)
        {
            return Problem(statusCode: StatusCodes.Status401Unauthorized, title: "Invalid email or password");
        }

        _lockout.Reset(email);

        // S10: upgrade legacy MD5 (or outdated PBKDF2) hashes on a successful login.
        if (result == PasswordCheck.SuccessRehashNeeded)
        {
            user.PasswordHash = _passwords.Hash(user, request.Password);
            await _db.SaveChangesAsync(ct);
            _logger.LogInformation("Re-hashed password for user {UserId}", user.Id);
        }

        var (token, expires) = _tokens.CreateToken(user);
        // S12: the token itself is never logged.
        _logger.LogInformation("User {UserId} logged in", user.Id);

        return Ok(new LoginResponse(token, expires, UserDto.From(user)));
    }
}
