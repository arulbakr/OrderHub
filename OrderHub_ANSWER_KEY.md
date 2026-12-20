# OrderHub: Answer Key

> Don't open this until you have finished your timed session and written your own `REVIEW.md`.

**Legend:** 🤖✓ AI assistants usually catch this · 🤖? hit or miss · 🤖✗ AI usually misses this. It needs business rules, behaviour across files, or running the code.

The 🤖✗ items are what separate candidates in an AI-assisted interview. Finding even two or three of them on your own is a strong result.

---

## 1. Security

| ID | Location | Issue | Sev | AI | Fix |
|---|---|---|---|---|---|
| S1 | `OrdersController.Search` | SQL injection: `FromSqlRaw` with string concatenation. Try `term = %' OR 1=1 --` | Critical | 🤖✓ | LINQ `Where(o => EF.Functions.Like(o.OrderNumber, $"%{term}%"))`, or `FromSqlInterpolated`. Scope the results to the caller |
| S2 | `Program.cs` | `UseAuthorization()` runs **before** `UseAuthentication()`. `HttpContext.User` is never populated before authorization, so every `[Authorize]` endpoint returns 401 even with a valid token | Critical | 🤖? | Call `UseAuthentication()` and then `UseAuthorization()`. You find this the moment you run the app and call an endpoint |
| S3 | `GetOrder`, `GetOrderTotal`, `UpdateOrder`, `UploadAttachment` | IDOR: any authenticated user can read or modify any order by ID | Critical | 🤖? | Check ownership (`order.UserId == currentUserId \|\| User.IsInRole("Admin")`). Return 404 (not 403) to avoid revealing which IDs exist |
| S4 | `OrdersController.GetOrders` | Returns **every customer's orders** to any logged-in user, including the `User` entity with `PasswordHash` | Critical | 🤖✗ | Filter by the current user unless the caller is an Admin, and project to a DTO. AI usually reports the N+1 here and misses the data exposure |
| S5 | `CreateOrder` | **Price tampering:** `UnitPrice` comes from the request. A client can buy a monitor for 0.01 | Critical | 🤖✗ | Remove `UnitPrice` from the request and use `product.Price` from the database |
| S6 | `CreateOrder` | `Quantity` is not validated. A negative quantity **increases** stock and produces a negative total (a refund-style exploit); zero creates empty line items | High | 🤖✗ | Validate `Quantity > 0` (FluentValidation or `[Range]`), require at least one item, reject duplicate product lines |
| S7 | `AuthController.Register` | Over-posting: binds the `User` entity, so `{"role":"Admin","tier":"Gold"}` gives you admin rights and a 15% discount | Critical | 🤖✓ | `RegisterRequest(email, password)` DTO; the server sets role and tier |
| S8 | `OrdersController.UpdateOrder` | Over-posting on the `Order` entity: a customer can set `Total = 0`, `Status = "Shipped"` or `AttachmentPath`. No status-transition rules | Critical | 🤖? | Remove the generic update. Add explicit, authorised commands (`/pay`, `/ship`, `/cancel`) with a state machine |
| S9 | `ProductsController.UpdatePrice` | Any authenticated customer can change catalogue prices. The README says admins only | High | 🤖✗ | `[Authorize(Roles = "Admin")]`, and validate `Price > 0` |
| S10 | `PasswordHelper` | Unsalted MD5 password hashing | High | 🤖✓ | `PasswordHasher<User>` (PBKDF2), BCrypt or Argon2. Re-hash on next login |
| S11 | Register, Login, GetOrders, GetOrder | Entities returned to clients leak `PasswordHash`, role and internal fields | High | 🤖✓ | Response DTOs |
| S12 | `AuthController.Login` | Logs the **plain-text password** on failed login and the full JWT on success | High | 🤖✓ | Never log secrets. Log user ID and outcome only, using structured templates |
| S13 | `Program.cs`, `TokenService` | JWT `ValidateIssuer/Audience/Lifetime = false`. Tokens last 30 days, so a leaked token is valid forever | High | 🤖✓ | Validate all three, set `ClockSkew`, use short-lived access tokens (15–60 min) plus refresh tokens, `DateTime.UtcNow` |
| S14 | `appsettings.json` | Signing key and notification API key committed in source control | High | 🤖✓ | User Secrets for development; Key Vault or environment variables in production. Rotate the leaked keys |
| S15 | `Program.cs` CORS | `SetIsOriginAllowed(_ => true)` combined with `AllowCredentials()`, so any website can call the API with credentials | High | 🤖✓ | Explicit origin allow-list from configuration |
| S16 | `Program.cs` | `UseDeveloperExceptionPage()` runs unconditionally, exposing stack traces in production | Medium | 🤖✓ | `if (app.Environment.IsDevelopment())`; otherwise `UseExceptionHandler()` plus `AddProblemDetails()` |
| S17 | `UploadAttachment` | Path traversal via `file.FileName` (`../../appsettings.json`), no size or type limits, no ownership check, files written under the content root, null reference for an unknown order | Critical | 🤖✓ (traversal) / 🤖? (rest) | Generated file name (`Guid`), allow-list of extensions and content types, `[RequestSizeLimit]`, storage outside the web root or in blob storage, ownership check |
| S18 | `IRepository.ExecuteRawSqlAsync(string)` | A public API that invites SQL injection | Medium | 🤖? | Remove it, or accept `FormattableString` and use `ExecuteSqlInterpolatedAsync` |
| S19 | `AuthController` | No rate limiting or lockout on login (brute force); no password policy | Medium | 🤖? | `AddRateLimiter` on auth endpoints, lockout, minimum password rules |

## 2. Correctness and reliability

| ID | Location | Issue | Sev | AI | Fix |
|---|---|---|---|---|---|
| C1 | `Program.cs` + `ReportService` | **Captive dependency in disguise.** The singleton factory calls `CreateScope()` and resolves a scoped `DbContext` that is never disposed and is shared across all concurrent requests. `DbContext` is not thread-safe, and its change tracker grows and goes stale. This also bypasses the DI scope validation that would normally catch the problem. The comment above it is misleading | High | 🤖✗ | Register `ReportService` as scoped, or inject `IDbContextFactory<AppDbContext>` and create a context per call. Cache the *result*, not the context |
| C2 | `CreateOrder` | `SaveChanges()` inside the loop. If item 2 has insufficient stock, item 1's stock has **already been decremented and saved**, but no order exists. Inventory leaks | High | 🤖? | Validate every item first, then apply changes and call `SaveChanges()` once inside a transaction |
| C3 | `CreateOrder` | Race condition: two concurrent orders both pass the stock check and oversell | High | 🤖? | Concurrency token (`[Timestamp]`/`IsConcurrencyToken`) on `Stock` with retry, or a conditional update (`ExecuteUpdate ... WHERE Stock >= qty`) |
| C4 | `OrdersController._orderCounter` | Static counter: `++` is not atomic (duplicates under load), resets on every restart (duplicate `ORD-1001`), and is per instance when scaled out. No unique index | High | 🤖✓ (thread safety) / 🤖✗ (restart) | Generate from the database (sequence or identity) or use a GUID or ULID-based number; add a unique index on `OrderNumber` |
| C5 | `NotificationService` | `async void` fire-and-forget with all exceptions swallowed; failures are invisible | High | 🤖✓ | Return `Task`. Queue the work (`Channel<T>` with a `BackgroundService`, or an outbox), and log failures |
| C6 | `NotificationService` | `new HttpClient()` per call, never disposed, so sockets are exhausted under load | Medium | 🤖✓ | Typed client via `IHttpClientFactory` (`AddHttpClient<NotificationService>`) |
| C7 | `OrderService.GetOrderTotal` | `.Result` on an async call (sync-over-async, thread-pool starvation) | Medium | 🤖✓ | `async Task<decimal>` all the way down |
| C8 | `CreateOrder`, `UploadAttachment`, `DeleteOrder` | `product!` / `order!` / `user!`: an unknown ID causes a `NullReferenceException` and a 500 | Medium | 🤖✓ | Null checks returning 400 or 404 |
| C9 | Several | Wrong status codes: 200 with `{error}` for not found, duplicate email and insufficient stock. `DeleteOrder` swallows every exception and returns 200 | Medium | 🤖✓ | 404 / 409 / 400 with ProblemDetails; 201 + `Location` for create; 204 for delete |
| C10 | `ReportService.GetDailySales` | **Revenue includes `Cancelled` orders.** Check the seeded data: ORD-0903 is cancelled but is counted | High | 🤖✗ | Exclude cancelled orders (and decide with the business whether `Pending` counts). Only visible if you read the business rules or the seed data |
| C11 | Everywhere | `DateTime.Now` (server local time). The daily report's "day" depends on the server's time zone | Medium | 🤖? | Store UTC; inject `TimeProvider`; the report accepts a time zone or uses a business time zone |
| C12 | `AppDbContext` | Money stored with `HasConversion<double>()`, so binary floating point introduces rounding errors | Medium | 🤖? | Keep `decimal` (EF Core's SQLite provider stores it as TEXT) or store minor units as `long`; round discounts with `Math.Round(x, 2, MidpointRounding.ToEven)` |
| C13 | `CreateOrder` discount | An unknown or null tier silently gets no discount; no rounding | Low | 🤖? | Tier enum and validated configuration |
| C14 | `Register` | No validation of email format or password strength; the duplicate-email check is racy (no unique index) | Medium | 🤖✓ | Validation plus a unique index on `Email`; handle `DbUpdateException` |

## 3. Performance: database

| ID | Location | Issue | Sev | AI | Fix |
|---|---|---|---|---|---|
| P1 | `GetOrders` | `ToListAsync()` before filtering: the whole table is loaded, then filtered in memory | High | 🤖✓ | Filter in the `IQueryable` |
| P2 | `GetOrders` | N+1: 1 + N(users) + N(items) + M(products) queries | High | 🤖✓ | `Select` projection to a DTO (generates one SQL query with joins) |
| P3 | `GetOrders`, `GetProducts` | No pagination | Medium | 🤖✓ | `Skip/Take` with a capped page size, plus a total count or keyset pagination |
| P4 | Read endpoints | Tracked entities and full rows returned | Low | 🤖✓ | `AsNoTracking()` plus projection |
| P5 | `ReportService.GetDailySales` | Loads **all orders, items and products** into memory, then filters by date. `o.CreatedAt.Date` cannot use an index | High | 🤖✓ | Range filter in SQL (`CreatedAt >= start && CreatedAt < end`) and aggregate in SQL (`GroupBy` + `Sum`) |
| P6 | `HasPendingOrders` | `Where(...).Count() > 0` | Low | 🤖✓ | `AnyAsync(o => o.Status == ...)` |
| P7 | Schema | Missing indexes: unique `OrderNumber`, `(UserId, CreatedAt)` for "my orders", `(Status)` / `(CreatedAt)` for reports. (EF already indexes foreign keys) | Medium | 🤖? | `HasIndex(...)` in `OnModelCreating` plus a migration |
| P8 | Most actions | Synchronous DB calls (`Find`, `ToList`, `SaveChanges`) and no `CancellationToken` | Medium | 🤖✓ | Async versions, passing `HttpContext.RequestAborted` / the action's `CancellationToken` through |
| P9 | `ReportService` | The comment says reports are expensive, yet nothing is cached | Low | 🤖? | `IMemoryCache` / `HybridCache`: long TTL for past days, short TTL for today |

## 4. Design, SOLID, readability, testability

| ID | Location | Issue | Sev | AI | Fix |
|---|---|---|---|---|---|
| D1 | `OrdersController` | **SRP:** pricing, discount, stock and persistence all in the controller; `OrderService` barely used | Medium | 🤖✓ | Move into `OrderService` (or command handlers); keep controllers thin |
| D2 | Discount `switch` | **OCP:** every new tier means editing the controller; magic numbers 0.15 / 0.10 / 500 / 25 | Medium | 🤖✓ | `IDiscountPolicy` strategy per tier, or rules in `IOptions<DiscountOptions>` |
| D3 | `IRepository<T>` | **ISP:** a fat generic interface. **LSP:** members throw `NotImplementedException`. Controllers bypass it anyway, so layering is inconsistent | Medium | 🤖✓ | Remove the generic repository (EF already provides unit of work and repository) or define small, purpose-built interfaces. Pick one approach and use it everywhere |
| D4 | `PasswordHelper` | **DIP:** a static helper that can't be swapped or mocked | Low | 🤖✓ | Inject `IPasswordHasher<User>` |
| D5 | `Program.cs` `ReferenceHandler.IgnoreCycles` | Hides the real problem (entities serialised as API contracts) | Medium | 🤖✗ | DTOs. Once projections are used, the cycle handling isn't needed |
| D6 | Everywhere | Magic strings for statuses, roles and tiers | Low | 🤖✓ | Enums (stored as strings) and constants for role and policy names |
| D7 | Logging | String interpolation in log calls (no structured properties; formatting cost when the level is off) | Low | 🤖✓ | Message templates: `LogInformation("Order {OrderNumber} confirmed", ...)` |
| D8 | Comments | Misleading: "plain password in PasswordHash field" (a confusing contract); "keep a single instance" (justifies C1) | Low | 🤖? | Fix the contract (DTO) and delete the comments |
| D9 | `ReportService` | Nested `if`/`ContainsKey` | Low | 🤖✓ | `GroupBy` in SQL, or `CollectionsMarshal`/`TryGetValue` |
| D10 | Misc | Unused `_logger` in `OrdersController`; manual loop instead of `Sum` | Low | 🤖✓ | Clean up |
| D11 | Tests | The existing tests only check MD5 is deterministic. There are no tests for business rules, and the logic can't be unit tested while it lives in the controller | Medium | 🤖? | Unit tests for pricing, discount and stock services; `WebApplicationFactory` integration tests for authorization rules |
| D12 | `Program.cs` | `EnsureCreated()` plus seeding on every start; no migrations | Low | 🤖✓ | EF migrations; seed only in development |
| D13 | Cross-cutting | No input-validation framework, no global ProblemDetails, no health checks | Low | 🤖? | FluentValidation, `AddProblemDetails`, `MapHealthChecks("/health")` |

---

## 5. A sensible fix order for a time-boxed session

1. **S2** (middleware order): you can't test anything until this is fixed.
2. **S1** (SQL injection), **S7** (self-registering as admin)
3. **S5 + S6** (price tampering and negative quantity)
4. **S3 + S4** (IDOR and the all-orders exposure), done together with **P1/P2** by moving to DTO projections
5. **S17** (upload path traversal), **S8** (remove the generic order update)
6. **C2** (transaction around order creation), **C1** (ReportService lifetime)
7. Log everything else in `REVIEW.md` with severity

---

## 6. Feature reference solutions (outline)

### Feature 1: Cancel

```csharp
[HttpPost("{id:int}/cancel")]
public async Task<IActionResult> Cancel(int id, CancellationToken ct)
{
    var order = await _db.Orders.Include(o => o.Items)
                                .FirstOrDefaultAsync(o => o.Id == id, ct);
    if (order is null || (!User.IsInRole(Roles.Admin) && order.UserId != CurrentUserId))
        return NotFound();                                      // don't reveal other users' orders

    if (order.Status is not (OrderStatus.Pending or OrderStatus.Paid))
        return Problem(statusCode: 409, title: $"Cannot cancel an order that is {order.Status}");

    await using var tx = await _db.Database.BeginTransactionAsync(ct);
    var productIds = order.Items.Select(i => i.ProductId).ToList();
    var products = await _db.Products.Where(p => productIds.Contains(p.Id)).ToDictionaryAsync(p => p.Id, ct);
    foreach (var item in order.Items)
        products[item.ProductId].Stock += item.Quantity;        // restock

    order.Status = OrderStatus.Cancelled;
    // (stretch) _db.OrderStatusHistory.Add(new(order.Id, old, OrderStatus.Cancelled, CurrentUserId, _time.GetUtcNow()));
    await _db.SaveChangesAsync(ct);
    await tx.CommitAsync(ct);

    return Ok(OrderSummaryDto.From(order));
}
```

Points to check: ownership returns 404 rather than 403 (both are defensible if you explain the choice); 409 for an invalid state; restocking happens in the **same transaction**; **no N+1** when restocking; `Paid` orders should trigger a refund (mention it as a follow-up); logic placed in a service rather than the controller.

Tests: owner cancels pending → 200 and stock restored · non-owner → 404 · admin cancels any → 200 · shipped → 409 · already cancelled → 409 · unknown ID → 404.

### Feature 2: My orders

```csharp
[HttpGet("mine")]
public async Task<ActionResult<PagedResult<OrderSummaryDto>>> Mine(
    [FromQuery] OrderStatus? status, [FromQuery] int page = 1, [FromQuery] int pageSize = 20,
    CancellationToken ct = default)
{
    page = Math.Max(page, 1);
    pageSize = Math.Clamp(pageSize, 1, 100);

    var query = _db.Orders.AsNoTracking().Where(o => o.UserId == CurrentUserId);
    if (status is not null) query = query.Where(o => o.Status == status);

    var total = await query.CountAsync(ct);
    var items = await query
        .OrderByDescending(o => o.CreatedAt).ThenByDescending(o => o.Id)   // stable ordering
        .Skip((page - 1) * pageSize).Take(pageSize)
        .Select(o => new OrderSummaryDto(o.OrderNumber, o.Status, o.Total, o.CreatedAt, o.Items.Count))
        .ToListAsync(ct);

    return new PagedResult<OrderSummaryDto>(items, page, pageSize, total);
}
```

Points to check: filtering and paging happen **in SQL**; projection (with `Items.Count` as a subquery, not loading items); page size capped; stable ordering (tie-breaker); invalid status → 400; supporting index `(UserId, CreatedAt)`; adding `{id:int}` route constraints to the existing ID routes is a good tidy-up.

### Feature 3 (stretch): Status history

`OrderStatusChange { Id, OrderId, FromStatus, ToStatus, ChangedByUserId, ChangedAtUtc }`. Write it **in the same `SaveChanges`** as every status change. A single `ChangeStatus(order, newStatus, userId)` method in the service, or a domain method on `Order`, keeps it consistent; an EF `SaveChanges` interceptor also works. `GET /{id}/history` uses the same ownership rule as `GET /{id}`, ordered by time.

---

## 7. Self-scoring rubric

| Area | Strong | Weak |
|---|---|---|
| **Coverage** | Found most Critical issues, including at least 2 of S4/S5/S6/S9/C1/C2/C10 | Only style and well-known issues |
| **Prioritisation** | Fixed S2 → S1/S7 → S5/S6 → S3/S4 first; explained the order | Fixed naming while injection was still present |
| **Verification** | Showed exploits or behaviour (e.g. SQL logging, a negative-quantity order, registering as admin) | "The AI said so" |
| **AI usage** | Narrow prompts; rejected at least one wrong or over-engineered suggestion; found issues the AI missed | Pasted everything; accepted large diffs without reading them |
| **Features** | Thin controller, DTOs, SQL-side paging, transaction for cancel, correct status codes, tests | Copied the existing patterns (entity binding, 200 + error, filtering in memory) |
| **Communication** | Clear REVIEW.md: impact and trade-off for each item; honest about what's left | A long unranked list |

**Rough guide:** a strong 90-minute result fixes 8–12 high-impact issues, logs the rest with severity, delivers features 1 and 2 with tests, and can explain every AI-assisted change.
