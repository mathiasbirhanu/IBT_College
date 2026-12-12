#!/usr/bin/env python3
"""Week 14 benchmark: POST /api/v1/restaurants/1/orders response times.

Measures client-observed end-to-end latency for two workloads (sequential,
then 8 concurrent workers) against a running local API. Prints percentiles.

Usage: bench_orders.py <base_url> <sequential_count> <concurrent_count>
"""
import json
import statistics
import sys
import threading
import time
import urllib.error
import urllib.request
import uuid

BASE = sys.argv[1] if len(sys.argv) > 1 else "http://127.0.0.1:5179"
N_SEQ = int(sys.argv[2]) if len(sys.argv) > 2 else 150
N_CON = int(sys.argv[3]) if len(sys.argv) > 3 else 150
WORKERS = int(__import__("os").environ.get("BENCH_WORKERS", "8"))


def http(method, path, body=None, token=None):
    req = urllib.request.Request(BASE + path, method=method)
    req.add_header("Content-Type", "application/json")
    if token:
        req.add_header("Authorization", f"Bearer {token}")
    data = json.dumps(body).encode() if body is not None else None
    with urllib.request.urlopen(req, data, timeout=30) as response:
        payload = response.read()
        return response.status, json.loads(payload) if payload else None


def login():
    phone = f"+2519{uuid.uuid4().int % 100000000:08d}"
    status, _ = http("POST", "/api/v1/auth/register", {
        "phoneNumber": phone,
        "password": "Passw0rd!SuperSecret",
        "email": f"bench-{uuid.uuid4().hex[:10]}@example.invalid",
    })
    if status != 201:
        raise SystemExit(f"register failed: {status}")
    status, body = http("POST", "/api/v1/auth/login", {
        "phoneNumber": phone,
        "password": "Passw0rd!SuperSecret",
    })
    if status != 200:
        raise SystemExit(f"login failed: {status}")
    return body["accessToken"]


def place_order(token):
    started = time.perf_counter()
    status, _ = http("POST", "/api/v1/restaurants/1/orders", {
        "items": [{"menuItemId": 2, "quantity": 1}]
    }, token)
    elapsed = (time.perf_counter() - started) * 1000.0
    if status != 201:
        raise SystemExit(f"order failed with HTTP {status}")
    return elapsed


def summarize(name, samples):
    if not samples:
        print(f"{name}: skipped (no samples)")
        return {"n": 0, "mean": 0, "p50": 0, "p95": 0, "p99": 0, "max": 0}
    samples = sorted(samples)
    p = lambda q: samples[min(len(samples) - 1, round(q * (len(samples) - 1)))]
    print(f"{name}: n={len(samples)} mean={statistics.mean(samples):.2f}ms "
          f"p50={p(0.50):.2f}ms p95={p(0.95):.2f}ms p99={p(0.99):.2f}ms max={samples[-1]:.2f}ms")
    return {"n": len(samples), "mean": statistics.mean(samples), "p50": p(0.50),
            "p95": p(0.95), "p99": p(0.99), "max": samples[-1]}


def main():
    token = login()
    print(f"logged in ({BASE})")

    sequential = [place_order(token) for _ in range(N_SEQ)]
    seq_summary = summarize("sequential", sequential)

    concurrent = []
    lock = threading.Lock()
    stop = threading.Event()

    def worker(remaining):
        local = []
        while remaining[0] > 0 and not stop.is_set():
            with lock:
                if remaining[0] <= 0:
                    break
                remaining[0] -= 1
            try:
                local.append(place_order(token))
            except SystemExit as error:
                print(error)
                stop.set()
        with lock:
            concurrent.extend(local)

    remaining = [N_CON]
    threads = [threading.Thread(target=worker, args=(remaining,)) for _ in range(WORKERS)]
    started = time.perf_counter()
    for thread in threads:
        thread.start()
    for thread in threads:
        thread.join()
    wall = time.perf_counter() - started
    con_summary = summarize("concurrent(8 workers)", concurrent)
    print(f"concurrent wall time: {wall:.2f}s throughput: {N_CON / wall:.1f} req/s")


if __name__ == "__main__":
    main()
