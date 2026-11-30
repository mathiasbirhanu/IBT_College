# Addis Eats API

## Run and explore

From this directory, configure a local JWT signing key once, then start the API:

```powershell
$keyBytes = [byte[]]::new(64)
$rng = [System.Security.Cryptography.RandomNumberGenerator]::Create()
$rng.GetBytes($keyBytes)
$rng.Dispose()
$signingKey = [Convert]::ToBase64String($keyBytes)
dotnet user-secrets set "Jwt:SigningKey" $signingKey --project .\AddisEats.Api.csproj
dotnet run --launch-profile http
```

The signing key is intentionally not stored in `appsettings.json` or source control. **This development signing-key setup is temporary until Day 63; replace it with the managed key-storage approach selected for deployment.** Do not reuse the development key in production. Day 62 has its own User Secrets ID, separate from Day 61.

Open Swagger UI at [http://localhost:5179/swagger](http://localhost:5179/swagger). Register or log in, copy the returned access token, then use **Authorize** and paste the token (without a `Bearer ` prefix) to call protected operations. The OpenAPI document is exported to `docs/openapi.json`. Orders, users, and refresh-token state are in memory and reset when the application restarts. Public registration creates `Customer` accounts only; role elevation must be done through a trusted provisioning process, never by accepting a caller-supplied role. For local role testing, optional `Auth:SeedUsers:<index>:PhoneNumber`, `Role`, and `Password` settings are read from Development User Secrets and hashed at startup. No seed credentials are committed or enabled by default.

## Route table

| Method | Route | Success | Other documented responses | Access |
|---|---|---:|---|---|
| POST | `/api/v1/auth/register` | 201 | 400, 409, 500 | Public; creates a customer account and returns a safe profile. |
| POST | `/api/v1/auth/login` | 200 | 400, 401, 500 | Public; exchanges credentials for a token pair. |
| POST | `/api/v1/auth/refresh` | 200 | 400, 401, 500 | Public route; requires a valid, unused refresh token. |
| POST | `/api/v1/auth/logout` | 204 | 400, 500 | Public route; revokes the supplied refresh token. |
| GET | `/api/v1/auth/me` | 200 | 401, 403, 500 | Bearer access token and an application role required. |
| POST | `/api/v1/auth/change-password` | 204 | 400, 401, 403, 500 | Bearer access token and an application role required; revokes all refresh tokens for the account. |
| GET | `/api/v1/restaurants` | 200 | 401, 403, 500 | Bearer access token and an application role required; lists Addis Ababa restaurants. |
| GET | `/api/v1/restaurants/{id}` | 200 | 401, 403, 404, 500 | Bearer access token and an application role required. |
| GET | `/api/v1/menu-items` | 200 | 401, 403, 500 | Bearer access token and an application role required; optional `category` filter. |
| GET | `/api/v1/menu-items/{id}` | 200 | 401, 403, 404, 500 | Bearer access token and an application role required. |
| PUT | `/api/v1/menu-items/{id}` | 200 | 400, 401, 403, 404, 500 | Restaurant role; resource handler requires ownership of the menu item's restaurant. |
| POST | `/api/v1/orders` | 201 | 400, 401, 403, 404, 409, 500 | Customer role plus `permission=orders:create`; server computes prices and binds ownership to the token subject. |
| GET | `/api/v1/orders/{id}` | 200 | 401, 403, 404, 500 | Customer owner, Restaurant for its restaurant, or Courier assigned to the order; response omits customer contact and delivery notes. |
| PUT | `/api/v1/orders/{id}/courier` | 204 | 400, 401, 403, 404, 500 | Restaurant role; resource handler requires ownership of the order's restaurant. |
| GET | `/admin` | 200 | 401, 403, 500 | Restaurant role required. |

`AddisEats.Api.http` contains registration, login, authenticated and unauthenticated calls, refresh, logout, refresh-reuse, password-change, role-denied, and cross-account resource requests. The restaurant and courier login requests use REST Client environment variables; define `restaurantOnePhone`, `restaurantOnePassword`, `restaurantTwoPhone`, `restaurantTwoPassword`, `courierPhone`, and `courierPassword` in a local `http-client.env.json` using the matching Development User Secrets. This environment file is ignored by Git. Use a fresh mobile number after restarting the API, or restart it to clear the in-memory account before replaying registration.

## Permission model

Every API controller has explicit authorization metadata. A fallback policy requires an authenticated principal for endpoints without an explicit anonymous exception. Only register, login, refresh, and logout are anonymous. Public registration always creates a Customer; Restaurant and Courier users must be provisioned through trusted Development User Secrets. Development seeds accept `PhoneNumber`, `Password`, and `Role`; Restaurant seeds also require a positive `RestaurantId`.

| Endpoint | Customer | Restaurant | Courier |
|---|---|---|---|
| Register, login, refresh, logout | Public | Public | Public |
| Read profile, change password | Own account | Own account | Own account |
| List/get restaurants | Allow | Allow | Allow |
| List/get menu items | Allow | Allow | Allow |
| Update menu item | Deny | Own restaurant only | Deny |
| Create order | `orders:create` policy | Deny | Deny |
| Read order | Own orders only | Own restaurant only | Assigned orders only |
| Assign courier to order | Deny | Own restaurant only | Deny |
| `/admin` status | Deny | Allow | Deny |

`OwnRestaurant` compares a trusted `restaurant_id` token claim, assigned during development user provisioning, with the restaurant identifier on the server-loaded resource. `OrderAccess` checks the authenticated subject against the stored customer or assigned courier ID, or checks the restaurant claim against the order's restaurant. Caller-supplied IDs never establish ownership. Failed resource checks return `403 Forbid`; missing resources return `404`, while missing or invalid bearer credentials return `401`.

The restaurant menu-edit route and courier-assignment route make the ownership rules testable. Courier assignment accepts only a provisioned account whose server-side role is Courier. For local role testing, configure users through User Secrets, for example:

```powershell
dotnet user-secrets set "Auth:SeedUsers:0:PhoneNumber" "+251911000001" --project .\AddisEats.Api.csproj
dotnet user-secrets set "Auth:SeedUsers:0:Password" "<local-secret-at-least-12-characters>" --project .\AddisEats.Api.csproj
dotnet user-secrets set "Auth:SeedUsers:0:Role" "Restaurant" --project .\AddisEats.Api.csproj
dotnet user-secrets set "Auth:SeedUsers:0:RestaurantId" "1" --project .\AddisEats.Api.csproj
```

Add separate entries for a second Restaurant (`RestaurantId` 2) and a Courier. Never commit the secret values or a populated REST Client environment file.

Use User Secrets indices `1` and `2` for the second Restaurant and Courier respectively; set the Courier's `Role` to `Courier` and omit `RestaurantId`. For the `.http` file, select a local REST Client environment with the six variables named above, keeping its `http-client.env.json` untracked. Restaurant and Courier accounts cannot be created through the public registration endpoint.

## Authentication behavior

- Access tokens are signed JWTs that expire after 15 minutes. Their payload contains the opaque user ID (`sub`), random token ID (`jti`), a generic role-based `name`, the account `role`, and non-personal authorization claims (`permission` for order creation or `restaurant_id` for Restaurant accounts), in addition to standard issuer/audience/time metadata. Phone numbers and other personal data are not token claims.
- Refresh tokens are 32-byte cryptographically random opaque values, valid for 14 days. The service stores only their SHA-256 hashes, rotates each token on use, and revokes active descendants if a revoked token is replayed.
- Passwords are hashed with ASP.NET Core `PasswordHasher<User>`. Passwords and hashes are never returned or logged. Public registration assigns the `Customer` role server-side.
- Logout revokes the submitted refresh token. Password change verifies the current password and revokes every refresh token belonging to that user; existing access tokens remain valid only until their normal expiry.
- JWT issuer, audience, signature, and lifetime validation are all enabled with a 30-second clock skew. Protected controller actions return `401` Problem Details when no valid bearer token is supplied.
- The signing key is read from User Secrets in Development (`Jwt:SigningKey`), or from an environment-backed configuration provider. It must be Base64 encoded and contain at least 32 bytes.

## Logging policy

- Use structured message templates with stable, named placeholders. Do not interpolate strings, concatenate values, or serialize request/response objects in log calls.
- Log levels are `AddisEats: Debug`, `Default: Information`, and `Microsoft` / `Microsoft.EntityFrameworkCore: Warning`. Console scopes are enabled.
- `CorrelationIdMiddleware` accepts only UUID correlation IDs; otherwise it creates one. It sets `HttpContext.TraceIdentifier`, returns `X-Correlation-Id`, and opens a logging scope. Service logs also include the `CorrelationId` property explicitly.
- Application logs may contain only operational metadata: correlation ID, action name, route template, HTTP method/status/duration, opaque entity IDs, role names, and counts.
- Never log customer names, phone numbers, addresses, email addresses, passwords, password hashes, access tokens, refresh tokens, authorization or cookie headers, request/response bodies, or exception messages/stacks. The audit filter logs the action and argument count, never argument values. Authentication service logs use user IDs and event metadata only.
- Order requests contain a contact number and optional delivery note, but neither value is logged or returned by the order response. Request examples use synthetic data.
- Application timing and exception logs use endpoint templates rather than raw paths. ASP.NET request scopes may include the URL path; current routes contain only static segments and numeric resource IDs, never customer contact fields or tokens.

This project includes no captured hour of production logs. Review an actual hour of output before claiming a completed live log audit; the policy above describes the data the application is designed to emit.
