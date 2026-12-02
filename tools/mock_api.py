#!/usr/bin/env python3
"""Serve the test fixtures as a fake Wargaming API, for running wot-export locally without an app id.

Usage: mock_api.py [fixtures_dir] [port]
Routes mirror tests/WotCompanion.Tests/ApiFixtures.cs. Icon URLs in responses are rewritten to this server.
"""
import json, os, sys
from http.server import BaseHTTPRequestHandler, HTTPServer
from urllib.parse import parse_qs, urlparse

FIX = sys.argv[1] if len(sys.argv) > 1 else "tests/WotCompanion.Tests/Fixtures"
PORT = int(sys.argv[2]) if len(sys.argv) > 2 else 8765
REAL = "https://api.worldoftanks.eu"

PROFILES = {  # (tank_id, turret_id, gun_id) -> fixture
    ("1", "113", "114"): "profile_t34_zis4.json",
    ("1", "113", "112"): "profile_t34_f34.json",
    ("2049", "133", "135"): "profile_t3485_d25t.json",
    ("2049", "133", "134"): "profile_t3485_d5t.json",
}


class Handler(BaseHTTPRequestHandler):
    def log_message(self, *args):
        pass

    def send(self, body: bytes, ctype="application/json", code=200):
        self.send_response(code)
        self.send_header("Content-Type", ctype)
        self.end_headers()
        self.wfile.write(body)

    def fixture(self, name):
        with open(os.path.join(FIX, name), encoding="utf-8") as f:
            text = f.read().replace(REAL, f"http://127.0.0.1:{PORT}")
        self.send(text.encode("utf-8"))

    def do_GET(self):
        u = urlparse(self.path)
        q = {k: v[-1] for k, v in parse_qs(u.query).items()}
        p = u.path
        if p.startswith("/icons/"):
            with open(os.path.join(FIX, "icon.png"), "rb") as f:
                return self.send(f.read(), "image/png")
        if p == "/wot/encyclopedia/vehicles/":
            return self.fixture(f"vehicles_p{q.get('page_no', '1')}.json")
        if p == "/wot/encyclopedia/modules/":
            return self.fixture("modules.json")
        if p == "/wot/encyclopedia/vehicleprofile/":
            key = (q.get("tank_id"), q.get("turret_id"), q.get("gun_id"))
            return self.fixture(PROFILES.get(key, "profile_invalid.json"))
        if p == "/wot/account/list/":
            return self.fixture("account_list.json" if q.get("search", "").lower() == "sample_player" else "account_list_empty.json")
        if p == "/wot/account/tanks/":
            return self.fixture("account_tanks.json")
        self.send(json.dumps({"status": "error", "error": {"code": 404, "message": "METHOD_NOT_FOUND"}}).encode(), code=200)


if __name__ == "__main__":
    print(f"mock API on http://127.0.0.1:{PORT} serving {FIX}")
    HTTPServer(("127.0.0.1", PORT), Handler).serve_forever()
