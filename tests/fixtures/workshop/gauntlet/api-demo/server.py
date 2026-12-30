import json
import os
import sys
from http.server import BaseHTTPRequestHandler, HTTPServer

SEEN_KEYS = set()
ORDERS = []


class ApiHandler(BaseHTTPRequestHandler):
    def _send_json(self, status, payload):
        raw = json.dumps(payload).encode("utf-8")
        self.send_response(status)
        self.send_header("Content-Type", "application/json")
        self.send_header("traceparent", "00-4bf92f3577b34da6a3ce929d0e0e4736-00f067aa0ba902b7-01")
        self.end_headers()
        self.wfile.write(raw)

    def do_GET(self):
        if self.path == "/health":
            self._send_json(200, {"ok": True, "archetype": "api-demo"})
            return
        if self.path == "/api/orders":
            self._send_json(200, {"orders_count": len(ORDERS), "orders": ORDERS})
            return
        self._send_json(404, {"error": "not_found"})

    def do_POST(self):
        length = int(self.headers.get("Content-Length", "0"))
        body = self.rfile.read(length).decode("utf-8") if length > 0 else "{}"
        if self.path == "/webhooks/order":
            data = json.loads(body or "{}")
            key = str(data.get("event_key", "evt-1"))
            duplicate = key in SEEN_KEYS
            SEEN_KEYS.add(key)
            ORDERS.append({"event_key": key, "duplicate": duplicate})
            self._send_json(200, {"ok": True, "orders_count": len(ORDERS), "duplicate": duplicate})
            return
        self._send_json(404, {"error": "not_found"})

    def log_message(self, format, *args):
        return


if __name__ == "__main__":
    port = int(sys.argv[1]) if len(sys.argv) > 1 else int(os.environ.get("PORT", "3003"))
    HTTPServer(("127.0.0.1", port), ApiHandler).serve_forever()
