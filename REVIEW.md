# OrderHub review

Each finding has a location, the issue, its impact, a severity (Critical / High / Medium / Low), the fix, and a status.

**Status:** ✅ Fixed · 🟡 Partly fixed · ⬜ Open

## Summary

- **Fixed:** all 19 security findings (S1–S19) and all 14 correctness and reliability findings (C1–C14). Several performance and design items were fixed along the way, because the same code was being rewritten.
- **Still open:** the vulnerable package versions, most performance and design items (section 4), and features 1–3 from the README.
- **Verification:**
  - 19 unit tests: password hashing, discounts, daily report, unique indexes, notification retries.
  - Each security and correctness finding was replayed against the running API, both the attack and the concurrency case. Results are in the tables.
- **Breaking change:** the database layout changed (unique indexes, tier stored as text). Delete any existing `orderhub.db` and let it be recreated.

## Fix order and why

1. **S2, middleware order.** No `[Authorize]` endpoint worked with a valid token, so nothing else could be tested until this was fixed.
2. **S1 (SQL injection) and S7 (registering as admin).** Either one gives full compromise with a single request.
3. **S5 and S6 (price tampering, negative quantity).** Direct money loss, and invisible to a code-only review because it needs the business rules.
4. **S3, S4 and S11 (other users' orders, password hashes in responses).** Fixed together by moving to response DTOs and caller-scoped queries, which also removed the N+1 in `GetOrders`.
5. **S17 (upload path traversal) and S8 (generic order update).**
6. **The remaining security items (S9–S19)**, then **C1–C14**, data integrity first: C2 and C3 stock, then C1 shared DbContext, C10 wrong revenue, and the rest.

---

## 1. Security

| ID | Location | Issue | Impact | Sev | Fix | Status |
|---|---|---|---|---|---|---|
| S1 | `OrdersController.Search` | `FromSqlRaw` with string concatenation | SQL injection: read or alter any data | Critical | LINQ `EF.Functions.Like` with escaped wildcards, scoped to the caller | ✅ `%' OR 1=1 --` returns `[]` |
| S2 | `Program.cs` | `UseAuthorization()` before `UseAuthentication()` | Every `[Authorize]` endpoint returned 401, even with a valid token | Critical | Authentication, then authorization (after routing, CORS and rate limiting) | ✅ Valid token → 200 |
| S3 | `GetOrder`, `GetOrderTotal`, `UpdateOrder`, `UploadAttachment` | No ownership check (IDOR) | Any user can read or change any order | Critical | Caller-scoped query; another user's order returns 404 | ✅ Alice → Bob's order: 404 |
| S4 | `OrdersController.GetOrders` | Returned every customer's orders, with the `User` entity and its `PasswordHash` | Leaks all orders and password hashes | Critical | Filtered to the caller unless Admin; projected to `OrderSummaryDto` | ✅ Customer sees only own orders; no hashes |
| S5 | `CreateOrder` | `UnitPrice` taken from the request | Buy a 429.00 monitor for 0.01 | Critical | `UnitPrice` removed from the request; catalogue price used | ✅ `unitPrice: 0.01` charged 429.00 |
| S6 | `CreateOrder` | Quantity not validated | Negative quantity adds stock and makes negative totals | High | `[Range(1, 1000)]`, at least one line, no duplicate products, unknown product → 400 | ✅ All → 400 |
| S7 | `AuthController.Register` | Bound the `User` entity | `{"role":"Admin"}` self-registers as admin; `tier: Gold` gets 15% off | Critical | `RegisterRequest` (email, password); server sets role and tier | ✅ Created as Customer / Standard |
| S8 | `OrdersController.UpdateOrder` | Generic `PUT` on the `Order` entity | Customer sets `Total = 0`, `Status = Shipped` or `AttachmentPath` | Critical | `PUT` removed; admin-only `/pay` and `/ship` enforce Pending → Paid → Shipped | ✅ `PUT` 405, customer `/pay` 403, skipped step 409 |
| S9 | `ProductsController.UpdatePrice` | Any user could change prices | Breaks the "admins only" rule | High | `[Authorize(Roles = Admin)]`, price must be > 0 | ✅ Customer 403, negative price 400 |
| S10 | `PasswordHelper` | Unsalted MD5 | Hashes cracked instantly if leaked | High | `PasswordHasher<User>` (PBKDF2); MD5 hashes accepted once and re-hashed at login | ✅ Unit tests |
| S11 | Register, Login, GetOrders, GetOrder | Entities returned to clients | Leaks `PasswordHash` and internal fields | High | Response DTOs (`UserDto`, `OrderSummaryDto`, `OrderDetailDto`) | ✅ |
| S12 | `AuthController.Login` | Logged the plain-text password on failure and the JWT on success | Credentials and tokens in the logs | High | Structured logs with user ID and outcome only | ✅ No password or token in the log |
| S13 | `Program.cs`, `TokenService` | Issuer, audience and lifetime not validated; 30-day tokens | A leaked token works forever | High | All validated, 1-minute clock skew, 60-minute tokens, UTC | ✅ (no refresh tokens, see section 5) |
| S14 | `appsettings.json` | JWT signing key and notification API key committed | Anyone with the repo can forge tokens | High | Removed. User Secrets in development (random key per run if unset); the app refuses to start without a key elsewhere | ✅ Leaked keys still need **rotating** |
| S15 | `Program.cs` CORS | Any origin allowed, with credentials | Any website can call the API as the user | High | Allow-list from `Cors:AllowedOrigins` (empty by default) | ✅ Unknown origin not allowed |
| S16 | `Program.cs` | Developer exception page always on | Stack traces in production | Medium | Development only; `UseExceptionHandler` + `AddProblemDetails` elsewhere | ✅ (production 500 path not triggered in tests) |
| S17 | `UploadAttachment` | Client file name used as the path; no size, type or ownership checks; unknown order caused a 500 | Overwrite files such as `appsettings.json`; upload anything to anyone's order | Critical | Ownership check, generated name, PDF/PNG/JPEG checked against the file's bytes, 5 MB limit, stored outside the content root | ✅ `../../` name made safe; fake PDF and `.html` → 400 |
| S18 | `IRepository.ExecuteRawSqlAsync` | Public raw-SQL method | Invites SQL injection | Medium | Removed | ✅ |
| S19 | `AuthController` | No rate limit, lockout or password policy | Brute-force logins; weak passwords | Medium | 10 requests per minute per IP on auth endpoints; 5 failures lock the account for 15 min; password ≥ 8 characters with upper case, lower case and a digit | ✅ Lockout 429, rate limit 429, weak password 400 |
| — | Package references | 8 build warnings for known vulnerabilities (`Microsoft.OpenApi` 2.0.0, `SQLitePCLRaw.lib.e_sqlite3` 2.1.11) | Known high-severity vulnerabilities in dependencies | High | Upgrade to patched versions | ⬜ Open (needs new package downloads) |

## 2. Correctness and reliability

| ID | Location | Issue | Impact | Sev | Fix | Status |
|---|---|---|---|---|---|---|
| C1 | `Program.cs`, `ReportService` | Singleton holding one never-disposed `DbContext`, shared across requests | Not thread-safe; stale data; memory growth | High | Scoped `ReportService`; scope validation on at startup | ✅ 20 concurrent reports → 20 × 200 |
| C2 | `CreateOrder` | `SaveChanges()` inside the loop | A failed line leaves earlier stock taken with no order | High | Validate everything first, then one transaction | ✅ Failed order leaves stock unchanged |
| C3 | `CreateOrder` | Check-then-update on stock | Concurrent orders oversell | High | Conditional `ExecuteUpdate … WHERE Stock >= qty` inside the transaction | ✅ 5 × 4 monitors with 15 in stock → 3 succeed, 3 left |
| C4 | `OrdersController._orderCounter` | Static counter: not atomic, resets on restart, per instance | Duplicate order numbers | High | Number from the database identity (`ORD-000005`); unique index | ✅ Continues after restart |
| C5 | `NotificationService` | `async void` fire-and-forget, errors swallowed | Lost notifications nobody sees | High | Bounded queue + `BackgroundService` with retries and logged failures | ✅ Order placed in 8 ms with the endpoint down; failures logged |
| C6 | `NotificationService` | `new HttpClient()` per call | Socket exhaustion under load | Medium | Named client via `IHttpClientFactory`, 10 s timeout | ✅ |
| C7 | `OrderService.GetOrderTotal` | `.Result` on async | Thread-pool starvation | Medium | `async` throughout | ✅ |
| C8 | `CreateOrder`, `UploadAttachment`, `DeleteOrder` | `!` on lookups | Unknown ID → 500 | Medium | Null checks → 400 / 404 | ✅ |
| C9 | Several | 200 with `{error}`; `DeleteOrder` swallowed exceptions | Clients can't detect failures | Medium | 400 / 404 / 409 ProblemDetails, 201 + `Location`, 204 | ✅ |
| C10 | `ReportService.GetDailySales` | Revenue included cancelled orders | Overstated revenue | High | Cancelled orders excluded from count, revenue and units | ✅ Pending still counts (business decision) |
| C11 | Everywhere | `DateTime.Now` | Report "day" depends on the server's time zone | Medium | UTC stored and returned; report takes `timeZone` (default `Reporting:TimeZone`) | ✅ |
| C12 | `AppDbContext` | Money stored as `double` | Rounding errors | Medium | `decimal`; discounts rounded to cents | ✅ |
| C13 | Discount `switch` | Unknown tier silently gets no discount; no rounding | Wrong totals | Low | `CustomerTier` enum; one `DiscountCalculator` that throws on a tier with no rule | ✅ |
| C14 | `Register` | No validation; racy duplicate-email check | Duplicate accounts | Medium | Validation; unique index on `Email`; constraint error → 409 | ✅ 5 concurrent sign-ups → 1 × 201, 4 × 409 |

## 3. Performance (database)

| ID | Location | Issue | Sev | Status |
|---|---|---|---|---|
| P1 | `GetOrders` | Whole table loaded, then filtered in memory | High | ✅ Filtered in SQL |
| P2 | `GetOrders` | N+1 queries | High | ✅ One projected query |
| P3 | `GetOrders`, `GetProducts` | No pagination | Medium | ⬜ Open (comes with Feature 2) |
| P4 | Read endpoints | Tracked entities, full rows | Low | 🟡 `AsNoTracking` + projection for orders; products not done |
| P5 | `ReportService` | All orders loaded, then filtered by date | High | ✅ UTC range and `GroupBy` in SQL |
| P6 | `HasPendingOrders` | `Count() > 0` | Low | ✅ `AnyAsync` |
| P7 | Schema | Missing indexes | Medium | 🟡 Unique `OrderNumber` and `Email` added; `(UserId, CreatedAt)`, `Status`, `CreatedAt` still missing |
| P8 | Most actions | Synchronous DB calls, no `CancellationToken` | Medium | 🟡 Orders, auth and reports are async; `ProductsController` is not |
| P9 | `ReportService` | No caching | Low | ⬜ Open |

## 4. Design, SOLID, readability, testability

| ID | Issue | Sev | Status |
|---|---|---|---|
| D1 | Pricing, stock and persistence logic in `OrdersController` (SRP) | Medium | 🟡 Discount moved to `DiscountCalculator`; order creation still in the controller |
| D2 | Discount `switch` with magic numbers (OCP) | Medium | 🟡 One place now, but rates aren't configurable |
| D3 | Fat `IRepository<T>` with `NotImplementedException` members (ISP/LSP); repository used inconsistently | Medium | 🟡 `ExecuteRawSqlAsync` removed; the rest still open |
| D4 | Static `PasswordHelper` (DIP) | Low | ✅ Injected `IPasswordService` |
| D5 | `ReferenceHandler.IgnoreCycles` hides entities used as API contracts | Medium | 🟡 Orders and users use DTOs; products still return entities, so the setting stays |
| D6 | Magic strings for statuses, roles and tiers | Low | 🟡 `CustomerTier` enum; `Roles` and `OrderStatuses` constants; statuses still strings in the database |
| D7 | String interpolation in log calls | Low | ✅ Structured templates in all changed code |
| D8 | Misleading comments | Low | ✅ Removed with the code they described |
| D9 | Nested `if`/`ContainsKey` in the report | Low | ✅ `GroupBy` in SQL |
| D10 | Unused logger, manual loops | Low | 🟡 Logger now used; `OrderService` loop remains |
| D11 | Tests only checked MD5 | Medium | 🟡 19 unit tests; no `WebApplicationFactory` integration tests yet |
| D12 | `EnsureCreated()` and seeding on every start; no migrations | Low | ⬜ Open (this is why the schema change needs a fresh DB) |
| D13 | No validation framework, ProblemDetails or health checks | Low | 🟡 DataAnnotations + ProblemDetails; no health checks |

---

## 5. What remains, and next steps

1. **Rotate the leaked secrets.** The old JWT signing key and the `ntf_live_…` notification key are still in earlier copies of the code.
2. **Upgrade the vulnerable packages.**
3. **Features 1–3:** cancel order (restock in the same transaction), my orders (SQL paging, `(UserId, CreatedAt)` index), status history.
4. **Move order creation into `OrderService`** and add `WebApplicationFactory` integration tests for authorisation (IDOR, roles, price tampering), so the exploits above become regression tests.
5. **EF migrations** in place of `EnsureCreated`.
6. **Known trade-offs to revisit:**
   - Refresh tokens: users log in again after 60 minutes.
   - The login lockout and the notification queue are in memory: per instance and lost on restart. Use a distributed cache and an outbox table when scaling out.
   - Registration returns 409 for an existing email, which reveals that the email exists.
   - Pending orders count toward daily revenue; confirm with the business.

## 6. AI usage

- **Done with Claude Code:** reading the codebase, building a knowledge graph of it, and implementing and testing the fixes above.
- **My own first-pass findings:** package warnings, FromSqlRaw, inconsistent repository pattern, middleware order, interface segregation in `IRepository`, JWT key in `appsettings.json`. All are covered above.
- **Source of the full finding list:** `OrderHub_ANSWER_KEY.md`. The S and C fixes were made against its security and correctness sections.
- **Not accepted as-is:**
  - **Lockout in the database.** The assistant first considered storing it there. It was kept in memory to avoid a schema change, and noted as a trade-off.
  - **An early diagnosis of "broken doc links" in the graph.** It turned out to be framework imports and was corrected.
  - **The background notification worker.** It was changed to catch every send failure, because an unhandled exception there would stop the whole app.
