# OrderHub API: Code Review and Feature Exercise

OrderHub is a small order-management API built with ASP.NET Core 10, EF Core (SQLite) and JWT authentication. It is in use by an internal team and is about to be opened to external customers.

## Your task

**Time box: 90 minutes.** An AI coding assistant is allowed.

1. **Review (about 40 minutes)**
   - Identify issues in the existing code: security, correctness, performance (database and application), design (SOLID), readability and testability.
   - Record each finding in `REVIEW.md` with: location, issue, impact, severity (Critical / High / Medium / Low) and the proposed fix.
   - Fix the issues you consider most important. You are not expected to fix everything; explain your prioritisation.

2. **Features (about 40 minutes)**: see below.

3. **Wrap-up (about 10 minutes)**
   - Summarise what you fixed, what remains, and what you would do next with more time.
   - If you used AI, note what you delegated, what you rejected, and why.

## Running the project

Requirements: .NET 10 SDK (10.0.100 or later).

```bash
dotnet build
dotnet run --project src/OrderHub.Api
```

API reference (Scalar): http://localhost:5139/scalar  
OpenAPI document: http://localhost:5139/openapi/v1.json

The database (`orderhub.db`) is created and seeded on first run. Delete the file to reset it.

Secrets are not stored in `appsettings.json`. In Development the app makes a random JWT signing key on each run (tokens stop working after a restart). To keep a stable key, use User Secrets:

```bash
dotnet user-secrets set "Jwt:Key" "$(openssl rand -base64 48)" --project src/OrderHub.Api
```

Outside Development the app will not start without `Jwt:Key` (for example the `Jwt__Key` environment variable). Set `Notifications:ApiKey` the same way.

### Seeded accounts

| Email | Password | Role | Tier |
|---|---|---|---|
| admin@orderhub.local | Admin123! | Admin | Standard |
| alice@example.com | Alice123! | Customer | Gold |
| bob@example.com | Bob123! | Customer | Standard |

Call `POST /api/auth/login` and copy the `token`. The quickest way to call the API is `src/OrderHub.Api/OrderHub.Api.http` (Visual Studio, Rider, or VS Code with the REST Client extension): paste the token into `@token`. In Scalar, add an `Authorization: Bearer <token>` header to the request.

## Business rules

- Customers can see and manage **only their own orders**. Admins can see and manage all orders.
- Order prices come from the product catalogue. Only admins may change product prices.
- Tier discounts: Gold 15%, Silver 10%, Standard gets 25.00 off orders above 500.00.
- Order statuses: `Pending` → `Paid` → `Shipped`. An order can also become `Cancelled`.
- Stock is reserved when an order is placed.
- The daily sales report shows the number of orders and revenue for a given day.

## Features to add

### Feature 1: Cancel an order
`POST /api/orders/{id}/cancel`

- The order owner or an admin may cancel.
- Only `Pending` or `Paid` orders can be cancelled.
- Cancelling returns the reserved stock to the catalogue.
- Return suitable status codes for: success, not found, not allowed, and invalid state.

### Feature 2: My orders
`GET /api/orders/mine?status=&page=&pageSize=`

- Returns the current customer's orders, newest first.
- Optional status filter.
- Paginated (default page size 20, maximum 100). Include the total count.
- Each entry shows: order number, status, total, created date and item count.

### Feature 3 (stretch): Status history
Record every status change of an order (old status, new status, who changed it, when) and expose it via `GET /api/orders/{id}/history`.

## Notes

- You may restructure the code as you see fit, but explain significant changes.
- Tests are welcome. A test project exists at `tests/OrderHub.Tests`.
