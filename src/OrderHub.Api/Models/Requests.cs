using System.ComponentModel.DataAnnotations;

namespace OrderHub.Api.Models;

public class LoginRequest
{
    [Required, MaxLength(256)]
    public string Email { get; set; } = string.Empty;

    [Required, MaxLength(256)]
    public string Password { get; set; } = string.Empty;
}

// S7: registration binds only email and password. Role and tier are set by the server.
public class RegisterRequest : IValidatableObject
{
    [Required, EmailAddress, MaxLength(256)]
    public string Email { get; set; } = string.Empty;

    [Required, MinLength(8), MaxLength(128)]
    public string Password { get; set; } = string.Empty;

    // S19: minimum password policy.
    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (string.IsNullOrEmpty(Password)) yield break;

        if (!Password.Any(char.IsUpper) || !Password.Any(char.IsLower) || !Password.Any(char.IsDigit))
        {
            yield return new ValidationResult(
                "Password must contain an upper-case letter, a lower-case letter and a digit.",
                new[] { nameof(Password) });
        }
    }
}

public class CreateOrderRequest
{
    // S6: an order needs at least one line.
    [Required, MinLength(1), MaxLength(50)]
    public List<CreateOrderItem> Items { get; set; } = new();
}

public class CreateOrderItem
{
    [Range(1, int.MaxValue)]
    public int ProductId { get; set; }

    // S6: a zero or negative quantity is rejected.
    [Range(1, 1000)]
    public int Quantity { get; set; }

    // S5: no UnitPrice. The price always comes from the product catalogue.
}

public class UpdatePriceRequest
{
    // S9: price must be positive.
    [Range(typeof(decimal), "0.01", "1000000")]
    public decimal Price { get; set; }
}

public class SalesReport
{
    public DateOnly Date { get; set; }
    public string TimeZone { get; set; } = "UTC";
    public int OrderCount { get; set; }
    public decimal Revenue { get; set; }
    public Dictionary<string, int> UnitsByProduct { get; set; } = new();
}
