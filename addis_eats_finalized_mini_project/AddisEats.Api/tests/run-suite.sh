#!/usr/bin/env bash
#
# Addis Eats API — regression suite runner.
#
# What it does:
#   1. Generates fresh secrets for this run (JWT signing key, seeded restaurant
#      and courier phone numbers and passwords). Nothing is hard-coded and
#      nothing is stored in source control.
#   2. Generates the oversized upload fixtures (5.5 MiB and 6.5 MiB) and the
#      .txt-named copy of the committed PNG used by the 422 case.
#   3. Builds a derived Newman environment from the committed template
#      (tests/addiseats.postman_environment.json keeps every secret empty).
#   4. Starts the API with those seeds and raised rate limits so the suite can
#      hammer the auth endpoints without tripping the production throttle.
#   5. Runs Newman twice against the same untouched API instance (default;
#      override with RUNS=n). Run 1 writes docs/api-tests.html.
#   6. Stops the API and exits non-zero if any run failed.
#
# Usage:
#   bash tests/run-suite.sh            # two consecutive runs, report in docs/
#   RUNS=1 bash tests/run-suite.sh     # single run
#
set -euo pipefail

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
PROJECT_DIR="$(cd "$SCRIPT_DIR/.." && pwd)"
RUNS="${RUNS:-2}"
PORT="${SUITE_PORT:-5080}"
BASE_URL="http://127.0.0.1:${PORT}"

GENERATED_DIR="$SCRIPT_DIR/.generated"
API_LOG="$GENERATED_DIR/api.log"
DERIVED_ENV="$GENERATED_DIR/newman.local.json"
mkdir -p "$GENERATED_DIR"

# --- 0. prerequisites -------------------------------------------------------
if ! command -v dotnet >/dev/null 2>&1; then
    if [ -x /tmp/dotnet/dotnet ]; then export PATH="/tmp/dotnet:$PATH"; else
        echo "ERROR: dotnet SDK not found on PATH" >&2; exit 3; fi
fi
if ! command -v newman >/dev/null 2>&1; then
    echo "ERROR: newman not found. Install with: npm install -g newman newman-reporter-htmlextra" >&2
    exit 3
fi
command -v python3 >/dev/null 2>&1 || { echo "ERROR: python3 required" >&2; exit 3; }

# --- 1. fresh secrets for this run ------------------------------------------
eval "$(python3 - "$GENERATED_DIR/run.env" <<'PY'
import base64, secrets, sys

def phone():
    return "+2519" + str(secrets.randbelow(90000000) + 10000000)

def password():
    return "Pw-" + secrets.token_urlsafe(12)   # 19 chars, inside the 12..128 rule

lines = [
    f'SUITE_JWT_KEY={base64.b64encode(secrets.token_bytes(48)).decode()}',
    f'SUITE_REST_PHONE={phone()}',
    f'SUITE_REST_PASSWORD={password()}',
    f'SUITE_COURIER_PHONE={phone()}',
    f'SUITE_COURIER_PASSWORD={password()}',
]
with open(sys.argv[1], "w") as fh:
    fh.write("\n".join(lines) + "\n")
print("\n".join(lines))
PY
)"
chmod 600 "$GENERATED_DIR/run.env"

# --- 2. upload fixtures ------------------------------------------------------
FIXTURES="$SCRIPT_DIR/fixtures"
PNG="$FIXTURES/menu-photo.jpg"
[ -f "$PNG" ] || { echo "ERROR: $PNG missing" >&2; exit 3; }
cp "$PNG" "$GENERATED_DIR/photo.txt"
python3 - "$GENERATED_DIR/photo-oversize-400.png" "$GENERATED_DIR/photo-oversize-413.png" <<'PY'
import sys
png_magic = b"\x89PNG\r\n\x1a\n"
for path, extra_mib in ((sys.argv[1], 5.5), (sys.argv[2], 6.5)):
    size = int(extra_mib * 1024 * 1024)
    with open(path, "wb") as fh:
        fh.write(png_magic)
        remaining = size - len(png_magic)
        chunk = b"\x00" * (1 << 20)
        while remaining > 0:
            n = min(remaining, len(chunk))
            fh.write(chunk[:n])
            remaining -= n
PY

# --- 3. derived Newman environment (template stays secret-free) --------------
python3 - "$SCRIPT_DIR/addiseats.postman_environment.json" "$DERIVED_ENV" <<PY
import json, sys

with open(sys.argv[1]) as fh:
    env = json.load(fh)
overrides = {
    "baseUrl": "$BASE_URL",
    "restaurantPhone": "$SUITE_REST_PHONE",
    "restaurantPassword": "$SUITE_REST_PASSWORD",
    "courierPhone": "$SUITE_COURIER_PHONE",
    "courierPassword": "$SUITE_COURIER_PASSWORD",
    "photoPngPath": "$PNG",
    "photoTxtPath": "$GENERATED_DIR/photo.txt",
    "photo400Path": "$GENERATED_DIR/photo-oversize-400.png",
    "photo413Path": "$GENERATED_DIR/photo-oversize-413.png",
}
for v in env["values"]:
    if v["key"] in overrides:
        v["value"] = overrides[v["key"]]
with open(sys.argv[2], "w") as fh:
    json.dump(env, fh, indent=2)
PY
chmod 600 "$DERIVED_ENV"

# --- 4. start the API --------------------------------------------------------
cd "$PROJECT_DIR"
dotnet build -v q --nologo > "$GENERATED_DIR/build.log" 2>&1 || {
    echo "ERROR: API build failed; see $GENERATED_DIR/build.log" >&2; exit 3; }

API_PID=""
stop_api() {
    if [ -n "$API_PID" ]; then
        kill -TERM "$API_PID" 2>/dev/null || true
        wait "$API_PID" 2>/dev/null || true
        API_PID=""
    fi
}
trap stop_api EXIT

env \
    Jwt__SigningKey="$SUITE_JWT_KEY" \
    Auth__SeedUsers__0__PhoneNumber="$SUITE_REST_PHONE" \
    Auth__SeedUsers__0__Role=Restaurant \
    Auth__SeedUsers__0__Password="$SUITE_REST_PASSWORD" \
    Auth__SeedUsers__0__RestaurantId=1 \
    Auth__SeedUsers__1__PhoneNumber="$SUITE_COURIER_PHONE" \
    Auth__SeedUsers__1__Role=Courier \
    Auth__SeedUsers__1__Password="$SUITE_COURIER_PASSWORD" \
    RateLimiting__Auth__PermitLimit=1000 \
    RateLimiting__Orders__PermitLimit=1000 \
    ASPNETCORE_URLS="$BASE_URL" \
    ASPNETCORE_ENVIRONMENT=Development \
    dotnet run --no-build --no-launch-profile > "$API_LOG" 2>&1 &
API_PID=$!

echo "waiting for the API on $BASE_URL ..."
READY=0
for _ in $(seq 1 120); do
    if curl -s -o /dev/null "$BASE_URL/swagger/v1/swagger.json"; then READY=1; break; fi
    if ! kill -0 "$API_PID" 2>/dev/null; then
        echo "ERROR: API exited during startup; last log lines:" >&2
        tail -20 "$API_LOG" >&2
        exit 3
    fi
    sleep 0.5
done
[ "$READY" = "1" ] || { echo "ERROR: API did not become ready" >&2; tail -20 "$API_LOG" >&2; exit 3; }
echo "API is up (pid $API_PID, run id $SUITE_REST_PHONE)."

# --- 5. run Newman ------------------------------------------------------------
COLLECTION="$SCRIPT_DIR/addiseats-regression.postman_collection.json"
FAILED=0
for i in $(seq 1 "$RUNS"); do
    if [ "$i" = "1" ]; then
        REPORT_TARGET="$PROJECT_DIR/docs/api-tests.html"
    else
        REPORT_TARGET="$GENERATED_DIR/report-run$i.html"
    fi
    echo
    echo "=== Newman run $i of $RUNS (report: $REPORT_TARGET) ==="
    if newman run "$COLLECTION" \
        -e "$DERIVED_ENV" \
        --reporters cli,json,htmlextra \
        --reporter-json-export "$GENERATED_DIR/newman-run$i.json" \
        --reporter-htmlextra-export "$REPORT_TARGET" \
        --reporter-htmlextra-title "Addis Eats API — Regression Suite (run $i of $RUNS)"; then
        echo "run $i: PASS"
    else
        echo "run $i: FAIL" >&2
        FAILED=1
    fi
done

stop_api
trap - EXIT

if [ "$FAILED" = "0" ]; then
    echo
    echo "SUITE PASSED: $RUNS consecutive run(s), no manual data work between them."
else
    echo
    echo "SUITE FAILED: see $GENERATED_DIR for per-run JSON reports." >&2
fi
exit "$FAILED"
