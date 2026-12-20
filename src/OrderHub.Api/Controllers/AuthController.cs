using Microsoft.AspNetCore.Mvc;
using OrderHub.Api.Data;
using OrderHub.Api.Models;
using OrderHub.Api.Services;

namespace OrderHub.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
public class AuthController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly TokenService _tokens;
    private readonly ILogger<AuthController> _logger;

    public AuthController(AppDbContext db, TokenService tokens, ILogger<AuthController> logger)
    {
        _db = db;
        _tokens = tokens;
        _logger = logger;
    }

    // The client sends the plain password in the PasswordHash field
    [HttpPost("register")]
    public IActionResult Register([FromBody] User user)
    {
        if (_db.Users.Any(u => u.Email == user.Email))
        {
            return Ok(new { error = "Email already registered" });
        }

        user.PasswordHash = PasswordHelper.Hash(user.PasswordHash);
        user.CreatedAt = DateTime.Now;

        _db.Users.Add(user);
        _db.SaveChanges();

        return Ok(user);
    }

    [HttpPost("login")]
    public IActionResult Login([FromBody] LoginRequest request)
    {
        var hash = PasswordHelper.Hash(request.Password);
        var user = _db.Users.FirstOrDefault(u => u.Email == request.Email && u.PasswordHash == hash);

        if (user == null)
        {
            _logger.LogWarning($"Failed login for {request.Email} using password '{request.Password}'");
            return Unauthorized("Invalid email or password");
        }

        var token = _tokens.CreateToken(user);
        _logger.LogInformation($"User {user.Email} logged in. Token: {token}");

        return Ok(new { token, user });
    }
}
