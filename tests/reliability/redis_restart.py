"""Exercise Redis AOF restart with the actual disposable CI API and basket."""
import os
import subprocess
import sys
import time
import urllib.error

sys.path.insert(0, "tests/http")
from http_regression import Client, EMAIL, BASKET

container = "smartclean-t21-redis"
if os.getenv("GITHUB_ACTIONS") != "true":
    raise SystemExit("CI only.")
label = subprocess.check_output(["docker", "inspect", "--format", '{{index .Config.Labels "smartclean.test"}}', container], text=True).strip()
if label != "ci":
    raise SystemExit("Labelled test Redis required.")
def redis_cli(*args):
    return subprocess.check_output(["docker", "exec", container, "redis-cli", "--raw", *args], text=True).strip()

if redis_cli("CONFIG", "GET", "appendonly").splitlines()[-1] != "yes":
    raise SystemExit("Expected AOF persistence in this test.")
client = Client()
if client.login(EMAIL)[0] != 200:
    raise SystemExit("Fixture login failed.")
status, basket, _ = client.send("GET", BASKET + "get-basket-item")
if status != 200 or len(basket["items"]) != 1:
    raise SystemExit("Seeded basket missing.")
product = basket["items"][0]
status, result, _ = client.send("POST", BASKET + "update-basket",
                                 {"items": [{"id": product["id"], "quantity": 4}]})
if status != 200 or result["items"][0]["quantity"] != 4:
    raise SystemExit("Basket update failed before restart.")
print("PASS: basket persisted to Redis with AOF enabled.")
subprocess.run(["docker", "restart", container], check=True, stdout=subprocess.DEVNULL)
deadline = time.monotonic() + 40
while time.monotonic() < deadline:
    try:
        if redis_cli("PING") == "PONG" and client.send("GET", "/health/ready")[0] == 200:
            status, basket, _ = client.send("GET", BASKET + "get-basket-item")
            if status == 200 and len(basket["items"]) == 1:
                if basket["items"][0]["id"] != product["id"] or basket["items"][0]["quantity"] != 4:
                    raise SystemExit("Basket content changed after restart.")
                if basket["items"][0]["price"] != product["price"]:
                    raise SystemExit("Server price changed after restart.")
                print("PASS: same API process reconnected to restarted Redis and preserved basket.")
                break
    except (OSError, urllib.error.URLError, subprocess.CalledProcessError):
        pass
    time.sleep(2)
else:
    raise SystemExit("Redis/API did not recover within deadline.")
