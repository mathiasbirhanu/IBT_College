1. Six Threat-Model Questions (SECURITY.md)
Answer all six questions against your current API endpoints before editing code, and save the responses in SECURITY.md (including controls that are already safe):

Who can call each endpoint? (Anonymous vs. authenticated vs. role-restricted—e.g., POST /api/auth/register vs. POST /api/orders).

What sensitive or privileged fields can a client send? (Roles, account status, ownership IDs like customerId, or calculated values like totalEtb).

What data does each endpoint return, and could it leak PII or another user's records? (Object-level authorization / BOLA checks on order or profile reads).

How are secrets, tokens, and configuration handled? (JWT signing keys, connection strings, source control exposure, token expiration/validation).

How can a client abuse volume, payload size, or pagination? (Unbounded collections, large request bodies, large pageSize queries, auth/order brute-force or flood requests).

What browser and transport protections are active? (CORS origin allowlist, Server header disclosure, security headers such as X-Content-Type-Options, X-Frame-Options, Referrer-Policy, Content-Security-Policy or Permissions-Policy).

Security Threat Model

1. Authentication & Authorization Boundaries
- Document public vs. `[Authorize]` vs. role-gated routes and any gaps found.

2. Over-Posting & Trust Boundaries
- Document findings on registration (`role`) and order creation (`totalEtb`, `customerId`).

3. Data Exposure & Access Control
- Document resource ownership checks and response DTO shaping.

4. Secrets & Configuration
- Document JWT key storage (`appsettings.json` vs. User Secrets) and token rules.

5. Abuse, Size Limits & Pagination
- Document body size caps, collection length limits, pagination bounds, and rate limits.

6. CORS & HTTP Response Headers
- Document configured origins, `Server` header removal, and browser security headers.

2. Test & Harden Role Assignment on Register
Send POST /api/auth/register with "role": "Restaurant" in the JSON body and record the HTTP status code and response payload.

If "Restaurant" was accepted or persisted:

Replace direct entity binding with a dedicated RegisterRequestDto that omits Role (or only accepts allowed self-service roles server-side, defaulting new sign-ups to "Customer" and assigning elevated roles only through an authorized admin flow).

Re-test with "role": "Restaurant" and record both the before and after responses.

public sealed record RegisterRequestDto(
    string Email,
    string Password,
    string? FullName
);
3. Test totalEtb and customerId on Order Placement
Send POST /api/orders including both "totalEtb" and "customerId" in the request body, then record what happens for each field:

totalEtb: Confirm the API ignores any client-supplied total and computes TotalEtb server-side from authoritative menu item prices and quantities in the database.

customerId: Confirm the API derives the acting user from the authenticated JWT (User.FindFirstValue(ClaimTypes.NameIdentifier) / sub) rather than trusting a body field—or rejects/ignores mismatched customerId values so one user cannot place orders under another customer's ID.

Use a CreateOrderRequestDto that contains only order items/inputs (no TotalEtb or CustomerId), and record the observed behavior for both fields.

4. Replace AllowAnyOrigin with Named Origins from Configuration
Define allowed frontend origins in configuration (e.g., appsettings.Development.json or environment variables) instead of calling AllowAnyOrigin():

{
  "Cors": {
    "AllowedOrigins": [
      "http://localhost:5173",
      "http://localhost:3000"
    ]
  }
}

var allowedOrigins = builder.Configuration
    .GetSection("Cors:AllowedOrigins")
    .Get<string[]>() ?? [];

builder.Services.AddCors(options =>
{
    options.AddPolicy("FrontendPolicy", policy =>
    {
        policy.WithOrigins(allowedOrigins)
              .AllowAnyHeader()
              .AllowAnyMethod();
    });
});

// In pipeline (after UseRouting, before UseAuthorization):
app.UseCors("FrontendPolicy");
Launch your Module 3 frontend against the API and verify requests succeed without CORS errors in the browser console.

5. Add Security Headers and Remove the Server Header
Disable the Kestrel Server header and add middleware that sets four response headers on responses:
builder.WebHost.ConfigureKestrel(options =>
{
    options.AddServerHeader = false;
});

builder.WebHost.ConfigureKestrel(options =>
{
    options.AddServerHeader = false;
});
app.Use(async (context, next) =>
{
    context.Response.Headers["X-Content-Type-Options"] = "nosniff";
    context.Response.Headers["X-Frame-Options"] = "DENY";
    context.Response.Headers["Referrer-Policy"] = "strict-origin-when-cross-origin";
    context.Response.Headers["X-Permitted-Cross-Domain-Policies"] = "none";

    await next();
});

Open browser DevTools -> Network tab, inspect a response, and capture a screenshot showing all four headers (X-Content-Type-Options, X-Frame-Options, Referrer-Policy, and X-Permitted-Cross-Domain-Policies) along with the absence of Server.

6. Cap Request Body (2 MB), Add [MaxLength], and Clamp Page Size
2 MB body limit: Configure MaxRequestBodySize on Kestrel (and/or [RequestSizeLimit(2 * 1024 * 1024)] on endpoints):

builder.WebHost.ConfigureKestrel(options =>
{
    options.Limits.MaxRequestBodySize = 2 * 1024 * 1024; // 2 MB
});
[MaxLength] on every collection in every DTO: Add [MaxLength(...)] to list/collection properties so oversized arrays fail model validation cleanly.
using System.ComponentModel.DataAnnotations;

public sealed class CreateOrderRequestDto
{
    [Required]
    [MaxLength(50)]
    public List<OrderItemRequestDto> Items { get; set; } = [];
}
Clamp every page size: Enforce a minimum (e.g., 1) and maximum (e.g., 50) in query handling so callers cannot request thousands of records at once:
int clampedPage = Math.Max(1, page);
int clampedPageSize = Math.Clamp(pageSize, 1, 50);

Test with a 10 MB body: Send a 10 MB payload to an endpoint and record the status code (typically 413 Payload Too Large) and response body.
7. Move JWT Signing Key to User Secrets
In your project directory in PowerShell:
dotnet user-secrets init
dotnet user-secrets set "Jwt:Key" "replace-with-a-strong-random-secret-at-least-32-chars"
dotnet user-secrets init
dotnet user-secrets set "Jwt:Key" "replace-with-a-strong-random-secret-at-least-32-chars"
Verify:

Remove any hardcoded or placeholder signing key value from appsettings.json and appsettings.Development.json.

Run dotnet run and confirm the application starts cleanly and issues/validates tokens.

Check appsettings.json to confirm no key is present
8. Rate-Limit Auth and Order Endpoints with Retry-After
Use ASP.NET Core's built-in rate limiter (Microsoft.AspNetCore.RateLimiting) with distinct policies for auth and order endpoints, setting Retry-After on 429 Too Many Requests responses:
using System.Globalization;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;

builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;

    options.OnRejected = async (context, token) =>
    {
        if (context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter))
        {
            var seconds = Math.Max(1, (int)Math.Ceiling(retryAfter.TotalSeconds));
            context.HttpContext.Response.Headers.RetryAfter =
                seconds.ToString(CultureInfo.InvariantCulture);
        }

        context.HttpContext.Response.ContentType = "application/json";
        await context.HttpContext.Response.WriteAsync(
            """{"error":"Too many requests. Please try again later."}""",
            token);
    };

    options.AddFixedWindowLimiter("auth", limiter =>
    {
        limiter.PermitLimit = 5;
        limiter.Window = TimeSpan.FromMinutes(1);
        limiter.QueueLimit = 0;
    });

    options.AddFixedWindowLimiter("orders", limiter =>
    {
        limiter.PermitLimit = 10;
        limiter.Window = TimeSpan.FromMinutes(1);
        limiter.QueueLimit = 0;
    });
});

// In pipeline:
app.UseRateLimiter();
Apply [EnableRateLimiting("auth")] to your auth endpoints and [EnableRateLimiting("orders")] to your order endpoints, exceed each threshold in rapid requests, and record the 429 status code, Retry-After header value, and response body for both.