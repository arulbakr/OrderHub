using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using OrderHub.Api.Data;
using OrderHub.Api.Models;

namespace OrderHub.Api.Controllers;

[ApiController]
[Route("api/products")]
public class ProductsController : ControllerBase
{
    private readonly AppDbContext _db;

    public ProductsController(AppDbContext db)
    {
        _db = db;
    }

    [HttpGet]
    public IActionResult GetProducts()
    {
        return Ok(_db.Products.ToList());
    }

    [HttpPut("{id}/price")]
    [Authorize(Roles = Roles.Admin)] // S9: README says only admins may change prices
    public IActionResult UpdatePrice(int id, [FromBody] UpdatePriceRequest request)
    {
        var product = _db.Products.Find(id);
        if (product == null) return NotFound();

        product.Price = request.Price;
        _db.SaveChanges();
        return Ok(product);
    }
}
