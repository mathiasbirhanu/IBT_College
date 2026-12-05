# Addis Eats API

## Run locally

From this directory, run:

```powershell
dotnet user-secrets set "AdminApiKey" "<local-random-key>" --project .\AddisEats.Api.csproj
dotnet run --launch-profile http
```

In Development, Swagger UI is available at `http://localhost:5179/`. The API listens on `http://localhost:5179`.

## Menu items

- `GET /api/v1/menu-items` returns all menu items.
- `GET /api/v1/menu-items?category=pizza` filters by category, case-insensitively.
- `GET /api/v1/menu-items/{id}` returns one item or `404 Not Found`.

## Admin branch

`/admin` requires the `X-Api-Key` header. Configure `AdminApiKey` in Development User Secrets or a secure configuration provider; never put the key in appsettings or source control. Rotate the key if it has been exposed.
For `.http` requests, set the `adminApiKey` variable through a local REST Client environment file; that file is ignored by Git.

## Middleware pipeline

The pipeline runs in this order:

1. `GlobalExceptionMiddleware` catches unhandled downstream exceptions, logs them, and returns a generic `500` ProblemDetails response with the trace ID.
2. `CorrelationIdMiddleware` adopts or generates `X-Correlation-Id` before downstream processing, adds it to the response, and scopes logs.
3. `RequestTimingMiddleware` measures the full downstream request and logs at Information up to 1000 ms and Warning above 1000 ms.
4. `UseHttpsRedirection` redirects HTTP requests when an HTTPS endpoint is configured.
5. `Map("/admin", ...)` isolates admin requests in an API-key-protected branch before normal route matching.
6. `UseRouting` matches public requests to endpoints.
7. Development-only Swagger middleware serves the API documentation.
8. `MapControllers` dispatches matched controller requests; the global `AuditActionFilter` logs the selected action and bound arguments.

Authentication and authorization middleware are not enabled because this API does not yet configure an authentication scheme or authorization policies.
