# Addis Eats API

## Run and explore

From this directory:

```powershell
dotnet user-secrets set "AdminApiKey" "<local-random-key>" --project .\AddisEats.Api.csproj
dotnet run --launch-profile http
```

Open Swagger UI at [http://localhost:5179/swagger](http://localhost:5179/swagger). The OpenAPI document is exported to `docs/openapi.json`. Orders and catalog data are in memory and reset when the application restarts.

## Route table

| Method | Route | Success | Other documented responses | Description |
|---|---|---:|---|---|
| GET | `/api/v1/restaurants` | 200 | 500 | List Addis Ababa restaurants and order availability. |
| GET | `/api/v1/restaurants/{id}` | 200 | 404, 500 | Get one restaurant. |
| GET | `/api/v1/menu-items` | 200 | 500 | List Ethiopian dishes; optional `category` query filter. |
| GET | `/api/v1/menu-items/{id}` | 200 | 404, 500 | Get one menu item. |
| POST | `/api/v1/orders` | 201 | 400, 404, 409, 500 | Create an order; prices are computed by the server. |
| GET | `/api/v1/orders/{id}` | 200 | 404, 500 | Get an order without customer contact or delivery-note data. |
| GET | `/admin` | 200 | 401, 500 | Demo admin branch; requires `X-Api-Key`. This branch is middleware-based, not a controller operation in Swagger. |

For local development, configure `AdminApiKey` in Development User Secrets; deployments must use a secure configuration provider. Never put the key in appsettings or source control. Rotate the key if it has been exposed.
For `.http` requests, set the `adminApiKey` variable through a local REST Client environment file; that file is ignored by Git.

## Logging policy

- Use structured message templates with stable, named placeholders. Do not interpolate strings, concatenate values, or serialize request/response objects in log calls.
- Log levels are `AddisEats: Debug`, `Default: Information`, and `Microsoft` / `Microsoft.EntityFrameworkCore: Warning`. Console scopes are enabled.
- `CorrelationIdMiddleware` accepts only UUID correlation IDs; otherwise it creates one. It sets `HttpContext.TraceIdentifier`, returns `X-Correlation-Id`, and opens a logging scope. Service logs also include the `CorrelationId` property explicitly.
- Application logs may contain only operational metadata: correlation ID, action name, route template, HTTP method/status/duration, entity IDs, counts, and ETB totals.
- Never log customer names, phone numbers, addresses, email addresses, delivery notes, request/response bodies, authorization or cookie headers, API keys, tokens, OTPs, or exception messages/stacks. The audit filter logs the action and argument count, never argument values. Exception handling logs only the exception type and route template.
- Order requests contain a contact number and optional delivery note, but neither value is logged or returned by the order response. Request examples use synthetic data.
- Application timing and exception logs use endpoint templates rather than raw paths. ASP.NET request scopes may include the URL path; current routes contain only numeric resource IDs, never customer contact fields.

This project includes no captured hour of production logs. Review an actual hour of output before claiming a completed live log audit; the policy above describes the data the application is designed to emit.
