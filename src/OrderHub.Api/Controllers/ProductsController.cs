using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using OrderHub.Api.Models;
using OrderHub.Api.Services;

namespace OrderHub.Api.Controllers;

[Route("api/products")]
public class ProductsController : ApiControllerBase
{
    private readonly ProductService _products;

    public ProductsController(ProductService products)
    {
        _products = products;
    }

    [HttpGet]
    public async Task<ActionResult<List<ProductDto>>> GetProducts(CancellationToken ct) =>
        await _products.ListAsync(ct);

    // Only admins may change catalogue prices.
    [HttpPut("{id:int}/price")]
    [Authorize(Roles = Roles.Admin)]
    public async Task<ActionResult<ProductDto>> UpdatePrice(int id, [FromBody] UpdatePriceRequest request, CancellationToken ct) =>
        await _products.UpdatePriceAsync(id, request.Price, ct) is { } product ? product : NotFound();
}
