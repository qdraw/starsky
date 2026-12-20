#!/usr/bin/env python3
"""Stand-in for the Starsky backend, used by the desktop end-to-end test.

Started by the app as its Local backend (port from ASPNETCORE_URLS) or by the test as a "remote
server" (`--port N`). It answers /api/health, serves a page that reports key presses, and records
what it was asked so the test can assert on what the desktop app did.
"""
import http.server
import json
import os
import re
import sys
import threading
import urllib.parse

PAGE = b"""<!doctype html><title>Starsky fake</title><body>fake starsky</body>
<script>
const go = (url) => { window.location.href = url; };
// Digits stand in for clicks on links so the test needs no pixel coordinates:
// 1 external link, 2 internal link with target=_blank, 3 and 4 internal navigation.
document.addEventListener('keydown', (e) => {
  if (e.ctrlKey || e.altKey) return;
  if (e.key === '1') go('https://example.org/outside');
  if (e.key === '2') { const a = document.createElement('a'); a.href = '/?f=/Blank'; a.target = '_blank'; document.body.appendChild(a); a.click(); }
  if (e.key === '3') go('/?f=/Photos/a.jpg');
  if (e.key === '4') go('/?f=/Second');
});
const post = (body) => fetch('/__event', { method: 'POST', body: JSON.stringify(body) });
document.addEventListener('keydown', (e) => post({ key: e.key, ctrl: e.ctrlKey, shift: e.shiftKey }));
</script>"""

lock = threading.Lock()
state = {"events": [], "requests": [], "agents": []}


def port_from_args_or_env():
    if "--port" in sys.argv:
        return int(sys.argv[sys.argv.index("--port") + 1])
    match = re.search(r":(\d+)", os.environ.get("ASPNETCORE_URLS", ""))
    if not match:
        sys.exit("no --port and no ASPNETCORE_URLS")
    return int(match.group(1))


class Handler(http.server.BaseHTTPRequestHandler):
    def log_message(self, *args):
        pass

    def send(self, status, body=b"", content_type="text/plain"):
        self.send_response(status)
        self.send_header("Content-Type", content_type)
        self.send_header("Content-Length", str(len(body)))
        self.end_headers()
        self.wfile.write(body)

    def do_GET(self):
        path = urllib.parse.urlparse(self.path).path
        if path == "/__events":
            with lock:
                return self.send(200, json.dumps(state).encode(), "application/json")
        with lock:
            state["requests"].append(self.path)
            state["agents"].append(self.headers.get("User-Agent", ""))
        if path == "/api/health":
            return self.send(200, b"Healthy")
        if path == "/__crash":
            self.send(200, b"bye")
            self.wfile.flush()
            os._exit(1)
        query = urllib.parse.parse_qs(urllib.parse.urlparse(self.path).query)
        if path == "/starsky/api/index":
            exists = query.get("f") == ["/Photos/a.jpg"]
            return self.send(200 if exists else 404, b"{}", "application/json")
        if path == "/starsky/api/download-photo":
            return self.send(200, b"not really a jpeg", "image/jpeg")
        if path.startswith("/starsky/api/") or path.startswith("/api/"):
            return self.send(404)
        self.send(200, PAGE, "text/html")

    def do_POST(self):
        length = int(self.headers.get("Content-Length", 0))
        body = self.rfile.read(length)
        if self.path == "/__event":
            with lock:
                state["events"].append(json.loads(body or b"{}"))
        self.send(204)


if __name__ == "__main__":
    pid_file = os.environ.get("FAKE_BACKEND_PID_FILE")
    if pid_file and "--port" not in sys.argv:
        with open(pid_file, "a") as f:
            f.write(f"{os.getpid()}\n")
    server = http.server.ThreadingHTTPServer(("127.0.0.1", port_from_args_or_env()), Handler)
    server.serve_forever()
