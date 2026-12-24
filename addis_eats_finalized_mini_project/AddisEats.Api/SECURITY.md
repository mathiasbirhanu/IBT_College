# Addis Eats API security review

Review scope: Day 63 API source, configuration, request models, middleware, logs, `.http` probes, and reachable Git history. Test data uses synthetic accounts; response identifiers and phone numbers are redacted here.

## Threat model

### 1. Authentication and authorization boundaries

- `POST /api/v1/accounts`, `POST /api/v1/sessions`, `POST /api/v1/tokens`, and `DELETE /api/v1/sessions/current` are anonymous and rate-limited to five requests per client IP per minute.
- `GET /api/v1/accounts/current` and `PATCH /api/v1/accounts/current` require an authenticated Customer, Restaurant, or Courier.
- Restaurant and menu reads require an authenticated application role. `GET /api/v1/restaurants/{id}/menu-items` returns the nested seeded menu. `PUT /api/v1/menu-items/{id}` requires the Restaurant role and ownership of the menu item's restaurant.
- `POST /api/v1/restaurants/{restaurantId}/orders` requires the Customer role and the server-issued `orders:create` permission. Order ownership comes from the JWT subject.
- `GET /api/v1/orders/{id}` and `PATCH /api/v1/orders/{id}/status` are limited to the owning Customer, the Restaurant that owns the order, or its assigned Courier. Courier assignment (`PUT /api/v1/orders/{id}/couriers/{courierUserId}`) requires the owning Restaurant role; the Courier ID is a route parameter and is checked against a provisioned Courier account.
- `GET /api/v1/admin-statuses/current` requires the Restaurant role. A fallback authorization policy protects routes without an explicit anonymous exception.
- JWT issuer, audience, signature, expiration, and signing-key validation are enabled. Access tokens last 15 minutes; rotating refresh tokens last 14 days.

### 2. Over-posting and trust boundaries

- The registration request accepts only phone number and password; new accounts always receive the Customer role in server code.
- Order bodies accept delivery notes and 1–20 item/quantity pairs, with duplicate menu item ids rejected by `IValidatableObject` and no more than 20 total portions accepted by the service. Restaurant selection is a route parameter; customer ownership and contact number come from the authenticated account. No order body accepts a monetary total.
- Menu updates accept name, category, and description only. Menu creation (`POST /api/v1/menu-items`, Restaurant role) accepts a single-item `priceEtb` unit price validated by `EtbAmountAttribute`; order totals are always server-owned and calculated from the menu catalog.
- Courier, customer, role, permission, payment-state, and money fields are not request-model properties. JSON deserialization rejects unknown fields, so over-post attempts fail validation rather than being silently bound.
- Baseline probe: `POST /api/v1/accounts` with `"role":"Restaurant"` returned **201** and a profile with role **Customer**. The unsupported role was ignored; the account was not elevated. The response contained opaque account ID and phone number (both redacted).
- Hardened probe: the same hostile request returned **400** with validation errors for the unmapped `role` property. No account was created.

### 3. Data exposure and object-level access

- Order reads authorize against the server-loaded order resource before returning the response. Cross-customer and cross-restaurant access is denied; an assigned Courier can read only its assigned order.
- Responses use dedicated DTOs. Account profile responses omit phone numbers; order responses omit the stored customer contact number and delivery notes. Order creation does not echo those fields.
- Error responses use generic Problem Details. The exception middleware does not return exception text or stack traces. Audit/timing/error logs use action names, route templates, status/duration, and correlation IDs; authentication logs do not include account IDs or credentials.
- Opaque account IDs and roles remain part of the authenticated profile response to support authorized courier assignment and account role display; no direct contact details are returned.
- `OrderHub` payloads carry only the order id, the change name, and a server timestamp — never a token, an order record, contact details, or amounts; clients refetch full order state over authorized HTTP, and the access token reaches the hub only through the `access_token` query string on `/hubs` paths, which stay header-authenticated everywhere else.
- Every hub group join (`WatchOrder`) is authorized with the Day 62 order-access resource handler (`OrderAccess` policy); refused joins throw `HubException` without revealing order existence or ownership details, and group membership never outlives a connection or a reconnect without re-authorization.

### 4. Secrets and configuration

- No JWT signing-key value was found in the tracked Day 63 settings or scanned Git history. `Jwt:SigningKey` is absent from both appsettings files. A fresh 64-byte random signing key was placed in local .NET User Secrets for validation; it is not in the repository.
- Startup rejects non-Base64 or shorter-than-32-byte signing keys and requires a configured key outside Development. In Development an ephemeral random key is generated when `Jwt:SigningKey` is absent so a clean clone runs with no manual steps; deployment keys must come from a secret manager or protected environment configuration, not appsettings.
- Passwords use ASP.NET Core `PasswordHasher<User>`. Refresh tokens are random and only SHA-256 hashes are stored. Tokens and password data are not logged.
- Week 14 notifications: SMTP credentials (`Notifications:Email:Smtp:*`) are read only from User Secrets or a protected environment-backed provider and are absent from both appsettings files. The development file senders write `.eml`/`.sms` artifacts and dead-letter mirrors outside the application, web, and repository roots (a startup guard rejects any path inside them). Notification subjects and SMS bodies carry order numbers only; recipient addresses, message bodies, and dead-letter content are never logged. The dead-letter store keeps operational error labels only (exception type names), never exception messages.
- **History finding:** a development `AdminApiKey` value was committed in the Day 59/60 appsettings and documentation history, and sample REST Client passwords were committed in the Day 61/62 request files. Values are intentionally not repeated here. These literals have been purged from reachable Git history. The checked-out settings, examples, and request files are also free of them; Day 59/60 load distinct replacement keys from local User Secrets, and Day 61/62 request files use ignored REST Client environment files. Day 63 does not use the legacy API key. Treat historic values as exposed and rotate any external credentials/accounts that may still accept them.

### 5. Abuse, payload sizes, and pagination

- Ordinary API requests are capped at 2 MiB. Multipart upload routes allow 6 MiB including form overhead, while each image is independently limited to 5 MiB. Oversize requests receive a generic 413 response; request bodies and storage paths are not logged or returned.
- The order item collection is limited to 1–20 entries, and each quantity is limited to 1–20. Restaurant list pagination uses `RestaurantQuery.Page`/`Limit` with `limit` capped at 50; menu lists return at most 50 items. No collection endpoint can return an unbounded result. Seed data contains 12 restaurants across four areas with six menu items each (72 items).
- Auth routes are limited to 5 requests per client IP per minute; order routes are limited to 10. Rejections return 429, a generic response, and `Retry-After`.
- Uploads accept only `.jpg`, `.jpeg`, `.png`, and `.webp`; the MIME type must match and JPEG/PNG/WebP signatures are checked before the seekable stream is rewound. Files use generated GUID names and are stored outside the Git, project, and web roots. The original sanitized filename is retained as display metadata.
- Menu photographs are public, resource-bound catalog assets and use `Cache-Control: public, max-age=86400`. Delivery confirmations are restricted to the Courier assigned to the order and always use `Cache-Control: private, no-store, no-cache, must-revalidate`, `Pragma: no-cache`, and `Expires: 0`.
- Replacement stores the new file and removes the previous file; sequential replacement probes leave one file per resource. Upload failures use generic catalog errors and never disclose a server path.
- The `.http` file includes hostile role/customer/total/payment/permission/price fields, a 21-item order, auth/order throttle sequences, CORS preflights, a generated 10 MiB + 1 byte body, and valid, oversized, disallowed-extension, mismatched-MIME, renamed-text, renamed-executable, public-photo, and private-confirmation probes.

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
| Menu photo upload by owning Restaurant | 201 with server-generated GUID name and public read URL | 201; the safe display name was retained, storage name was a GUID, and `Location` targeted the read route. |
| Menu photo upload by another Restaurant | 403; no file saved | 403. |
| File larger than 5 MiB | 400 `FILE_SIZE_INVALID` | 5 MiB + 1 byte returned 400 with `FILE_SIZE_INVALID`; no storage path in the response. |
| Disallowed `.txt` extension | 422 `FILE_EXTENSION_NOT_ALLOWED` | 422 with `FILE_EXTENSION_NOT_ALLOWED`. |
| Text renamed to `.jpg` | 422 `FILE_SIGNATURE_MISMATCH` | 422 with `FILE_SIGNATURE_MISMATCH`. |
| Executable renamed to `.jpg` | 422 `FILE_SIGNATURE_MISMATCH` | 422 with `FILE_SIGNATURE_MISMATCH`. |
| `.png` extension declared as `image/jpeg` | 415 `FILE_CONTENT_TYPE_NOT_ALLOWED` | 415 with `FILE_CONTENT_TYPE_NOT_ALLOWED`. |
| Stored public photo bytes | Original image signature and complete content retained | Stored file SHA-256 matched the uploaded 69-byte PNG, confirming the stream was rewound before storage. |
| Three sequential menu-photo uploads | Exactly one menu photo file remains | One file remained in the menu storage folder. |
| Assigned Courier uploads and reads confirmation | 201/200; only assigned Courier can read; no-store headers | Upload returned 201; Courier read returned 200 with private no-store headers; Customer read returned 403. Two sequential confirmation uploads left one file. |
| Unauthenticated private-confirmation request | 401 and private no-store headers | 401 included `Cache-Control: private, no-store, no-cache, must-revalidate` and `Pragma: no-cache`. |

## Release checklist

- [x] Server-assigned roles and customer ownership; server-computed order prices/totals.
- [x] Named CORS origins from configuration.
- [x] HSTS outside Development; four browser security headers; `Server` header disabled.
- [x] Ordinary bodies capped at 2 MiB; image requests capped at 6 MiB and files at 5 MiB; collections and catalog responses capped; no unbounded page-size parameter exists.
- [x] Auth and order rate limits with `Retry-After`.
- [x] Signing key stored outside source control; no JWT signing-key value found in tracked history.
- [x] Known committed API-key and sample-password literals purged from reachable Git history; current configuration uses local User Secrets or ignored environment files.
- [x] Scoped file storage stays outside the Git/project/web roots; GUID names, image size/extension/MIME/signature checks, and stream rewind verified.
- [x] Public menu-photo and assigned-Courier confirmation routes are documented; private responses are no-store and replacements clean up the previous file.
- [x] Runtime probes above were recorded on local Development and Production instances.
