# Addis Eats API security review

Review scope: Day 63 API source, configuration, request models, middleware, logs, `.http` probes, and reachable Git history. Test data uses synthetic accounts; response identifiers and phone numbers are redacted here.

## Threat model

### 1. Authentication and authorization boundaries

- `POST /api/v1/auth/register`, `/login`, `/refresh`, and `/logout` are anonymous and rate-limited to five requests per client IP per minute.
- `GET /api/v1/auth/me` and `POST /api/v1/auth/change-password` require an authenticated Customer, Restaurant, or Courier.
- Restaurant and menu reads require an authenticated application role. `PUT /api/v1/menu-items/{id}` requires the Restaurant role and ownership of the menu item's restaurant.
- `POST /api/v1/restaurants/{restaurantId}/orders` requires the Customer role and the server-issued `orders:create` permission. Order ownership comes from the JWT subject.
- `GET /api/v1/orders/{id}` is limited to the owning Customer, the Restaurant that owns the order, or its assigned Courier. Courier assignment requires the owning Restaurant role; the Courier ID is a route parameter and is checked against a provisioned Courier account.
- `GET /admin` requires the Restaurant role. A fallback authorization policy protects routes without an explicit anonymous exception.
- JWT issuer, audience, signature, expiration, and signing-key validation are enabled. Access tokens last 15 minutes; rotating refresh tokens last 14 days.

### 2. Over-posting and trust boundaries

- The registration request accepts only phone number and password; new accounts always receive the Customer role in server code.
- Order bodies accept delivery notes and 1–20 item/quantity pairs. Restaurant selection is a route parameter; customer ownership and contact number come from the authenticated account.
- Menu updates accept name, category, and description only. Menu prices and order totals are server-owned and calculated from the menu catalog.
- Courier, customer, role, permission, payment-state, and money fields are not request-model properties. JSON deserialization rejects unknown fields, so over-post attempts fail validation rather than being silently bound.
- Baseline probe: `POST /api/v1/auth/register` with `"role":"Restaurant"` returned **201** and a profile with role **Customer**. The unsupported role was ignored; the account was not elevated. The response contained opaque account ID and phone number (both redacted).
- Hardened probe: the same hostile request returned **400** with validation errors for the unmapped `role` property. No account was created.

### 3. Data exposure and object-level access

- Order reads authorize against the server-loaded order resource before returning the response. Cross-customer and cross-restaurant access is denied; an assigned Courier can read only its assigned order.
- Responses use dedicated DTOs. Account profile responses omit phone numbers; order responses omit the stored customer contact number and delivery notes. Order creation does not echo those fields.
- Error responses use generic Problem Details. The exception middleware does not return exception text or stack traces. Audit/timing/error logs use action names, route templates, status/duration, and correlation IDs; authentication logs do not include account IDs or credentials.
- Opaque account IDs and roles remain part of the authenticated profile response to support authorized courier assignment and account role display; no direct contact details are returned.

### 4. Secrets and configuration

- No JWT signing-key value was found in the tracked Day 63 settings or scanned Git history. `Jwt:SigningKey` is absent from both appsettings files. A fresh 64-byte random signing key was placed in local .NET User Secrets for validation; it is not in the repository.
- Startup rejects missing, non-Base64, or shorter-than-32-byte signing keys. Deployment keys must come from a secret manager or protected environment configuration, not appsettings.
- Passwords use ASP.NET Core `PasswordHasher<User>`. Refresh tokens are random and only SHA-256 hashes are stored. Tokens and password data are not logged.
- **History finding:** a development `AdminApiKey` value was committed in the Day 59/60 appsettings and documentation history, and sample REST Client passwords were committed in the Day 61/62 request files. Values are intentionally not repeated here. These literals have been purged from reachable Git history. The checked-out settings, examples, and request files are also free of them; Day 59/60 load distinct replacement keys from local User Secrets, and Day 61/62 request files use ignored REST Client environment files. Day 63 does not use the legacy API key. Treat historic values as exposed and rotate any external credentials/accounts that may still accept them.

### 5. Abuse, payload sizes, and pagination

- Kestrel rejects request bodies larger than 2 MiB. Oversize requests receive a generic 413 response; the body is not logged.
- The order item collection is limited to 1–20 entries, and each quantity is limited to 1–20. Catalog list responses are capped at 50 items. No endpoint currently accepts pagination parameters, so no client-controlled page size is unbounded.
- Auth routes are limited to 5 requests per client IP per minute; order routes are limited to 10. Rejections return 429, a generic response, and `Retry-After`.
- The `.http` file includes hostile role/customer/total/payment/permission/price fields, a 21-item order, auth/order throttle sequences, CORS preflights, and the PowerShell command for a generated 10 MiB + 1 byte body.

### 6. CORS and HTTP response protections

- CORS uses only `Cors:AllowedOrigins` configuration. Development allows `http://localhost:5173` and `http://localhost:3000`; production defaults to an empty allowlist and must be configured for the deployed frontend. Credentials are not enabled.
- Outside Development, HSTS is enabled. Kestrel's `Server` header is disabled and response middleware removes it as defense in depth.
- Responses set `X-Content-Type-Options: nosniff`, `X-Frame-Options: DENY`, `Referrer-Policy: strict-origin-when-cross-origin`, and `X-Permitted-Cross-Domain-Policies: none`.

## Verification record

| Probe | Expected result | Observed |
|---|---|---|
| Register with `"role":"Restaurant"` before hardening | 201, server-assigned Customer role | 201, role Customer; profile included phone and opaque ID (redacted). |
| Register with `"role":"Restaurant"` after hardening | 400, no account elevated | 400; validation error named the unmapped `role` property. |
| Order body with `customerId`, `totalEtb`, `paid`, `role`, or `permission` | 400; no order created | 400; request body was rejected. |
| Menu update body with `price` | 400; server-owned price unchanged | 400; a normal update without price returned 200 and retained the server price. |
| Order body with 21 items | 400 | 400; validation reports the 20-item maximum. |
| Valid order with two units of the 850 ETB menu item | 201; total computed by the API | 201; total was 1,700 ETB; neither contact number nor delivery notes appeared in the response. |
| 10 MiB + 1 byte request body (10,485,761 bytes) | 413 with generic response | 413 `application/problem+json`; generic response says the body exceeds the allowed size; no payload content returned. |
| Auth: sixth request within one minute | 429 with `Retry-After` | Statuses `401,401,401,401,401,429`; `Retry-After: 59`. |
| Orders: eleventh request within one minute | 429 with `Retry-After` | Statuses were ten `401`s followed by `429`; `Retry-After: 60`. |
| CORS preflight from configured/unconfigured origin | Configured origin allowed; other origin not allowed | Development: allowed origin returned 204 and `Access-Control-Allow-Origin`; unconfigured origin returned no allow-origin header. |
| Response headers | Four required headers present; no `Server` header | All four values matched the configured policy; `Server` was absent. |
| Non-development HTTPS response | HSTS present | Production HTTPS response returned `Strict-Transport-Security: max-age=2592000`; localhost is excluded by ASP.NET Core HSTS, so this was verified using a non-localhost host name. |
| Production CORS without configured origins | No allow-origin header | Preflight returned 204 with no `Access-Control-Allow-Origin` header. |

## Release checklist

- [x] Server-assigned roles and customer ownership; server-computed order prices/totals.
- [x] Named CORS origins from configuration.
- [x] HSTS outside Development; four browser security headers; `Server` header disabled.
- [x] Request body, collection, and catalog response sizes capped; no unbounded page-size parameter exists.
- [x] Auth and order rate limits with `Retry-After`.
- [x] Signing key stored outside source control; no JWT signing-key value found in tracked history.
- [x] Known committed API-key and sample-password literals purged from reachable Git history; current configuration uses local User Secrets or ignored environment files.
- [x] Runtime probes above were recorded on local Development and Production instances.
