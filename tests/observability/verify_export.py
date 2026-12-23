"""Verify the binary OTLP envelope contains expected instrument names, not raw request canaries."""
from pathlib import Path
import sys
import time

path = Path(sys.argv[1])
required = [
    b"smartclean.http.requests",
    b"smartclean.http.duration",
    b"smartclean.dependency.status",
    b"smartclean.dependency.check.duration",
    b"smartclean.worker.outcomes",
    b"dotnet.process.cpu.time",
    b"dotnet.process.memory.working_set",
]
deadline = time.monotonic() + 40
while True:
    payload = b"".join(p.read_bytes() for p in path.glob("*.bin"))
    if b"telemetry-privacy-canary" in payload:
        raise SystemExit("FAIL: raw request canary found in exported telemetry.")
    missing = [name for name in required if name not in payload]
    if not missing:
        print("PASS: verified all seven metric names in received OTLP protobuf exports; raw request canary absent.")
        for name in required:
            print("  " + name.decode())
        break
    if time.monotonic() >= deadline:
        raise SystemExit("FAIL: missing metric names: " + ", ".join(name.decode() for name in missing))
    time.sleep(2)
