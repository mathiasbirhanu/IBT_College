
## Exercise 1: Import `docs/openapi.json` into Postman

### What to Do
1. Open Postman → **Import** → select `docs/openapi.json`
2. Postman creates a collection with folders matching your OpenAPI tags (Auth, Restaurants, MenuItems, Orders, Notifications, etc.)
3. Rename/organize folders to numbered prefixes matching your controllers:
   `01-Auth`, `02-Restaurants`, `03-MenuItems`, `04-Orders`, `05-Notifications`, `06-Authorization`, `07-Validation`, `08-RateLimits`, `09-Uploads`, `10-Concurrency`

### What the Import Could Not Generate

| Missing | Why |
|---|---|
| **Pre-request scripts** for unique phone numbers | OpenAPI has no concept of test data generation |
| **Environment variable capture** (token → `{{customerToken}}`) | OpenAPI doesn't describe test orchestration |
| **Status assertions** | OpenAPI describes *possible* responses, not *expected* ones for a given test |
| **Schema tests with `additionalProperties: false`** | OpenAPI schemas are permissive by default |
| **Cross-account test data** (second customer) | Requires multi-user test choreography |
| **File upload multipart bodies** | OpenAPI describes the schema, not the test file fixtures |
| **Rate-limit sequence** (6 rapid requests) | Requires ordered execution, not just endpoint definitions |
| **Concurrency demo endpoints** | Custom routes not in main API surface |

**Record these gaps** in your test plan — they become the manual work in Exercises 2–6.

---

## Exercise 2: Local Environment with Secrets from Process Env

### Create `http-client.env.json.template` (committed)
```json
{
  "baseUrl": "http://localhost:5179",
  "testPhone": "",
  "testPassword": "",
  "changedPassword": "",
  "otherCustomerPhone": "",
  "restaurantOnePhone": "",
  "restaurantOnePassword": "",
  "restaurantTwoPhone": "",
  "restaurantTwoPassword": "",
  "courierPhone": "",
  "courierPassword": ""
}
```

### Create `http-client.env.json` (gitignored, populated at runtime)
```bash
# PowerShell
$env:TEST_PHONE = "+2519" + (Get-Random -Minimum 10000000 -Maximum 99999999)
$env:TEST_PASSWORD = "TestPass123!@#"
# ... etc for all variables

# Then generate the env file
$envContent = @{
    baseUrl = "http://localhost:5179"
    testPhone = $env:TEST_PHONE
    testPassword = $env:TEST_PASSWORD
    # ...
} | ConvertTo-Json -Depth 5
$envContent | Out-File -Encoding utf8 tests/http-client.env.json
```

### In Requests, Use Variables Only
```json
{
  "phoneNumber": "{{testPhone}}",
  "password": "{{testPassword}}"
}
```

**Never** hard-code credentials in the collection. The template documents required secrets; the actual values come from CI/CD or local shell.

---

## Exercise 3: Setup Folder with Pre-Request Script

### Folder: `01-Setup`

#### Request 1: Generate Unique Data (pre-request only)
```javascript
// prerequest script
const unique = Date.now().toString(36) + Math.random().toString(36).substr(2, 5);
const phone = '+2519' + unique.slice(0, 8);

pm.collectionVariables.set('testPhone', phone);
pm.collectionVariables.set('testPassword', 'TestPass123!@#');
pm.collectionVariables.set('changedPassword', 'ChangedPass456$%^');
pm.collectionVariables.set('otherCustomerPhone', '+2519' + (parseInt(unique.slice(0,8)) + 1).toString().padStart(8, '0'));
```

#### Request 2: Register Customer
```http
POST {{baseUrl}}/api/v1/auth/register
Content-Type: application/json
X-Correlation-Id: {{correlationId}}

{
  "phoneNumber": "{{testPhone}}",
  "password": "{{testPassword}}"
}
```
**Tests:**
```javascript
pm.test('Status is 201', () => pm.response.to.have.status(201));
pm.test('Response has userId and role Customer', () => {
  const json = pm.response.json();
  pm.expect(json.userId).to.be.a('string');
  pm.expect(json.role).to.equal('Customer');
});
```

#### Request 3: Login & Capture Token
```http
POST {{baseUrl}}/api/v1/auth/login
Content-Type: application/json
X-Correlation-Id: {{correlationId}}

{
  "phoneNumber": "{{testPhone}}",
  "password": "{{testPassword}}"
}
```
**Tests:**
```javascript
pm.test('Status is 200', () => pm.response.to.have.status(200));
pm.test('Capture accessToken', () => {
  const json = pm.response.json();
  pm.expect(json.accessToken).to.be.a('string').and.not.empty;
  pm.collectionVariables.set('customerToken', json.accessToken);
});
```

**Result**: Every run gets a fresh customer, fresh token, no collisions.

---

## Exercise 4: Twelve Scenarios Named by Outcome

### Naming Convention

|  Bad |  Good |
|---|---|
| `GET /api/v1/restaurants` | `List Restaurants (Authorized)` |
| `POST /api/v1/auth/login` | `Login as Test Customer` |
| `GET /api/v1/orders/1001` | `Customer Reads Own Order (200)` |
| `GET /api/v1/orders/1001` (with other token) | `Different Customer Cannot Read Order (403)` |

### The Twelve Scenarios (from your regression table)

| # | Folder | Request Name | Expected Status |
|---|---|---|---|
| 1 | 02-Auth | `Change Password` | 204 |
| 2 | 02-Auth | `Login with Changed Password` | 200 |
| 3 | 02-Auth | `Refresh Token` | 200 |
| 4 | 02-Auth | `Logout` | 204 |
| 5 | 02-Auth | `Reuse Consumed Refresh Token (401)` | 401 |
| 6 | 02-Auth | `Confirm Password Change Revoked Old Refresh Token (401)` | 401 |
| 7 | 03-Restaurants | `List Restaurants (Authorized)` | 200 |
| 8 | 04-MenuItems | `List Menu Items` | 200 |
| 9 | 05-Orders | `Create Order (Customer)` | 201 |
| 10 | 06-Authorization | `Different Customer Cannot Read Order (403)` | 403 |
| 11 | 08-RateLimits | `Auth Rate Limit - Request 6 (429)` | 429 |
| 12 | 09-Uploads | `Upload Menu Photo (201)` | 201 |

Each request is **one outcome**. No "happy path + error" in same request.

---

## Exercise 5: Schema Test with `additionalProperties: false`

### For `/api/v1/restaurants` (List)
```javascript
pm.test('Status is 200', () => pm.response.to.have.status(200));

pm.test('Schema: additionalProperties false', () => {
  const json = pm.response.json();
  pm.expect(json).to.be.an('array');
  
  json.forEach(item => {
    const allowed = ['id', 'name', 'address', 'phoneNumber', 'isAcceptingOrders'];
    Object.keys(item).forEach(key => {
      pm.expect(allowed).to.include(key); // Fails if extra property exists
    });
  });
});
```

### For `/api/v1/menu-items` (List)
```javascript
pm.test('Schema: additionalProperties false', () => {
  const json = pm.response.json();
  pm.expect(json).to.be.an('array');
  
  json.forEach(item => {
    const allowed = ['id', 'restaurantId', 'name', 'category', 'description', 'price'];
    Object.keys(item).forEach(key => pm.expect(allowed).to.include(key));
  });
});
```

### Deliberately Break It (Return Entity Instead of DTO)
In `RestaurantController.cs`, change:
```csharp
// BAD: Returns entity with internal fields
return Ok(_restaurants.Values.Select(r => r).ToArray());

// GOOD: Returns DTO
return Ok(_restaurants.Values.Select(r => new RestaurantResponse { ... }).ToArray());
```

**Run the test** → **Fails** because entity has `CreatedAt`, `UpdatedAt`, `Version`, etc. not in `allowed` list.

This proves the test catches over-exposure.

---

## Exercise 6: Cross-Account 403 Test

### Prerequisite: Second Customer in Setup
```javascript
// In 01-Setup, after first customer login
pm.collectionVariables.set('otherCustomerPhone', '+2519' + (parseInt(unique.slice(0,8)) + 2).toString().padStart(8, '0'));

// Request: Register second customer
POST {{baseUrl}}/api/v1/auth/register
{
  "phoneNumber": "{{otherCustomerPhone}}",
  "password": "{{testPassword}}"
}

// Request: Login as second customer
POST {{baseUrl}}/api/v1/auth/login
{
  "phoneNumber": "{{otherCustomerPhone}}",
  "password": "{{testPassword}}"
}
// Test: pm.collectionVariables.set('otherCustomerToken', json.accessToken);
```

### The Test Request
```http
GET {{baseUrl}}/api/v1/orders/{{orderId}}
Authorization: Bearer {{otherCustomerToken}}
Accept: application/json
```

### Assertions — **403 Specifically**
```javascript
pm.test('Status is 403 (not just "not 200")', () => {
  pm.expect(pm.response.code).to.equal(403);
});

pm.test('Response is ProblemDetails with 403', () => {
  const json = pm.response.json();
  pm.expect(json.status).to.equal(403);
  pm.expect(json.title).to.be.a('string');
});
```

**Why not `pm.response.to.not.have.status(200)`?**  
That would also pass for 401, 404, 500 — masking bugs. **403 means "you're authenticated but not authorized for this resource"** — the precise contract.

---

## Exercise 7: Run Twice Without Touching Database

### The Command
```bash
# Run 1
newman run tests/addiseats-api-tests.postman_collection.json \
  -e tests/http-client.env.json \
  --reporters cli

# Run 2 (immediately after, no DB reset)
newman run tests/addiseats-api-tests.postman_collection.json \
  -e tests/http-client.env.json \
  --reporters cli
```

### What Fails on Run 2 (and How to Fix)

| Failure | Cause | Fix |
|---|---|---|
| `Register` → 409 Conflict | Phone already exists from Run 1 | **Pre-request script generates unique phone** (Exercise 3) |
| `Login` → 401 | Password changed in Run 1 | **Setup re-registers fresh customer each run** |
| `Create Order` → 409 | Restaurant not accepting orders | **Use restaurant that accepts orders** (or reset state) |
| Token capture fails | Token from Run 1 invalid | **Setup folder runs first, captures fresh token** |
| Cross-account test fails | `otherCustomerToken` stale | **Second customer also re-registered in setup** |

### Key Principle
> **The suite must be idempotent.** Every run starts from zero state. The `01-Setup` folder creates all test data dynamically. No manual `TRUNCATE TABLE`, no seed scripts, no "run this once" steps.

If Run 2 fails, **fix the test** (make it generate unique data, capture fresh tokens), not the database.

---

## Exercise 8: HTML Report + README Line

### Newman Command with HTML Export
```bash
newman run tests/addiseats-api-tests.postman_collection.json \
  -e tests/http-client.env.json \
  --reporters cli,htmlextra \
  --reporter-htmlextra-export docs/api-tests.html \
  --reporter-htmlextra-title "AddisEats API Regression Suite" \
  --bail
```

### Install Reporter
```bash
npm install -g newman newman-reporter-htmlextra
```

### Commit `docs/api-tests.html`
- Generated after each successful run
- Contains: request/response bodies, assertion results, timings, pass/fail per test
- **Committed to repo** — audit trail, not regenerated on CI

### README Addition
```markdown
## Running the Regression Suite

```bash
# Prerequisites
npm install -g newman newman-reporter-htmlextra

# Start API (in separate terminal)
dotnet run --launch-profile http

# Run suite (exits 0 on success, non-zero on failure)
newman run tests/addiseats-api-tests.postman_collection.json \
  -e tests/http-client.env.json \
  --reporters cli,htmlextra \
  --reporter-htmlextra-export docs/api-tests.html \
  --bail
```

