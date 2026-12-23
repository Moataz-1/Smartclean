"""Disposable loopback OTLP HTTP sink used only by the CI smoke test."""
from http.server import BaseHTTPRequestHandler, HTTPServer
from pathlib import Path
import sys
import time

destination = Path(sys.argv[1])
destination.mkdir(parents=True, exist_ok=True)

class Handler(BaseHTTPRequestHandler):
    def do_POST(self):
        size = int(self.headers.get("Content-Length", "0"))
        if self.path != "/v1/metrics" or not 0 < size <= 5_000_000:
            self.send_error(400)
            return
        data = self.rfile.read(size)
        # Write atomically so concurrent verification only sees complete requests.
        path = destination / (str(time.time_ns()) + ".bin")
        temp = path.with_suffix(".tmp")
        temp.write_bytes(data)
        temp.rename(path)
        self.send_response(200)
        self.send_header("Content-Type", "application/x-protobuf")
        self.send_header("Content-Length", "0")
        self.end_headers()

    def log_message(self, *_):
        pass

HTTPServer(("127.0.0.1", 4318), Handler).serve_forever()
