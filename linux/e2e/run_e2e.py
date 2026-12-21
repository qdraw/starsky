#!/usr/bin/env python3
"""End-to-end test of the Linux desktop app, one scenario per group of features.

Needs a display (xvfb), a window manager, the AT-SPI bus and xdotool; see
.github/workflows/desktop-linux-e2e.yml.

Usage: run_e2e.py <path to starsky-desktop> <out dir> [scenario ...]

Every scenario starts the app with an empty HOME, so scenarios do not influence each other and a
failure in one does not hide the others.
"""
import json
import os
import signal
import subprocess
import sys
import time
import urllib.parse
import urllib.request
from pathlib import Path

import pyatspi

HERE = Path(__file__).resolve().parent
SKIP_ROLES = {"document web", "document frame"}  # never descend into the web content
REMOTE_PORT = 38765
EXE = None
OUT = None


class Failure(Exception):
    pass


def screenshot(name):
    subprocess.run(["import", "-window", "root", str(OUT / f"{name}.png")], check=False)


def wait_for(description, condition, timeout=20.0):
    deadline = time.time() + timeout
    while time.time() < deadline:
        result = condition()
        if result:
            return result
        time.sleep(0.25)
    raise Failure(f"timed out waiting for {description}")


def check(description, condition):
    if not condition:
        raise Failure(description)


# ---- AT-SPI and input ------------------------------------------------------------------------

def app_node():
    desktop = pyatspi.Registry.getDesktop(0)
    for i in range(desktop.childCount):
        try:
            node = desktop.getChildAtIndex(i)
            if node and "starsky" in (node.name or "").lower():
                return node
        except Exception:
            continue
    return None


def walk(node, depth=0):
    if node is None or depth > 14:
        return
    yield node
    try:
        if node.getRoleName() in SKIP_ROLES:
            return
        for i in range(node.childCount):
            yield from walk(node.getChildAtIndex(i), depth + 1)
    except Exception:
        return


def find_all(role=None, name=None, root=None):
    found = []
    for node in walk(root or app_node()):
        try:
            if role and node.getRoleName() != role:
                continue
            if name and name.lower() not in (node.name or "").lower():
                continue
            found.append(node)
        except Exception:
            continue
    return found


def find(role=None, name=None, root=None, timeout=20.0):
    return wait_for(f"{role or 'any'} '{name or ''}'", lambda: (find_all(role, name, root) or [None])[0], timeout)


def extents(node):
    e = node.queryComponent().getExtents(pyatspi.DESKTOP_COORDS)
    return e.x, e.y, e.width, e.height


def click(node):
    x, y, w, h = extents(node)
    xdotool("mousemove", str(x + w // 2), str(y + h // 2), "click", "1")


def xdotool(*args):
    subprocess.run(["xdotool", *args], check=True)


def key(combo):
    xdotool("key", "--clearmodifiers", combo)
    time.sleep(0.4)


def main_windows():
    return [w for w in find_all("frame", "Starsky") if (w.name or "") == "Starsky"]


def focus_page():
    """Click in the web content so key presses reach the page."""
    x, y, w, h = extents(main_windows()[-1])
    xdotool("mousemove", str(x + w // 2), str(y + h // 2 + 40), "click", "1")
    time.sleep(0.3)


def activate(node):
    """Trigger the node's default AT-SPI action; mouse clicks at AT-SPI coordinates proved unreliable
    for the header bar popover under Xvfb (the popover never showed up)."""
    try:
        if node.queryAction().doAction(0):
            return
    except Exception:
        pass
    click(node)


def dump_tree(root, label):
    lines = [f"--- AT-SPI tree: {label}"]
    for node in walk(root):
        try:
            lines.append(f"{node.getRoleName()!r} {node.name!r} {node.getState().getStates()}")
        except Exception:
            continue
    print("\n".join(lines[:200]), flush=True)


def open_menu_item(name):
    """Open the hamburger menu and activate `name`; retries because the popover can close again."""
    for _ in range(5):
        toggle = find("toggle button", root=main_windows()[-1])
        if not toggle.getState().contains(pyatspi.STATE_CHECKED):
            activate(toggle)
        try:
            item = find("menu item", name, timeout=4)
        except Failure:
            continue
        activate(item)
        return
    screenshot("menu-failure")
    dump_tree(app_node(), f"menu item '{name}' not found")
    raise Failure(f"timed out waiting for menu item '{name}'")


# ---- app session -----------------------------------------------------------------------------

def fetch_state(port):
    with urllib.request.urlopen(f"http://127.0.0.1:{port}/__events", timeout=5) as r:
        return json.load(r)


def safe_state(port):
    try:
        return fetch_state(port)
    except Exception:
        return {"events": [], "requests": [], "agents": []}


class Session:
    def __init__(self, name, backend=None, settings=None, with_remote=False):
        self.dir = OUT / name
        self.home = self.dir / "home"
        self.pid_file = self.dir / "backend.pids"
        self.opened_file = self.dir / "opened-urls.txt"
        self.backend = backend or str(HERE / "fake_backend.py")
        self.remote = None
        self.app = None
        self.home.mkdir(parents=True, exist_ok=True)
        if settings is not None:
            (self.home / ".config" / "starsky").mkdir(parents=True, exist_ok=True)
            (self.home / ".config" / "starsky" / "settings.json").write_text(json.dumps(settings))
        self._register_url_handler()
        if with_remote:
            self.remote = subprocess.Popen([sys.executable, str(HERE / "fake_backend.py"), "--port", str(REMOTE_PORT)])
            wait_for("remote fake server", self._remote_up)

    def _remote_up(self):
        try:
            fetch_state(REMOTE_PORT)
            return True
        except Exception:
            return False

    def _register_url_handler(self):
        apps = self.home / ".local" / "share" / "applications"
        apps.mkdir(parents=True, exist_ok=True)
        (apps / "starsky-e2e-opener.desktop").write_text(
            "[Desktop Entry]\nType=Application\nName=E2E opener\n"
            f"Exec={HERE / 'open_stub.sh'} %u\nMimeType=x-scheme-handler/http;x-scheme-handler/https;\nNoDisplay=true\n")
        config = self.home / ".config"
        config.mkdir(parents=True, exist_ok=True)
        (config / "mimeapps.list").write_text(
            "[Default Applications]\nx-scheme-handler/http=starsky-e2e-opener.desktop\n"
            "x-scheme-handler/https=starsky-e2e-opener.desktop\n")
        subprocess.run(["update-desktop-database", str(apps)], check=False)

    def start(self):
        env = {
            **os.environ,
            "HOME": str(self.home),
            "XDG_CONFIG_HOME": "", "XDG_DATA_HOME": "", "XDG_STATE_HOME": "", "XDG_CACHE_HOME": "",
            "STARSKY_BACKEND": self.backend,
            "FAKE_BACKEND_PID_FILE": str(self.pid_file),
            "STARSKY_E2E_OPENED": str(self.opened_file),
            "LANG": "en_US.UTF-8", "LC_ALL": "en_US.UTF-8",
            "GSK_RENDERER": "cairo", "WEBKIT_DISABLE_COMPOSITING_MODE": "1",
            "WEBKIT_DISABLE_SANDBOX_THIS_IS_DANGEROUS": "1",
        }
        self.app = subprocess.Popen([EXE], env=env)
        return self

    def stop(self):
        for p in (self.app, self.remote):
            if p and p.poll() is None:
                p.send_signal(signal.SIGTERM)
        for p in (self.app, self.remote):
            if p:
                try:
                    p.wait(10)
                except subprocess.TimeoutExpired:
                    p.kill()

    def quit(self):
        key("ctrl+q")
        wait_for("app exited", lambda: self.app.poll() is not None, 30)

    def settings(self):
        path = self.home / ".config" / "starsky" / "settings.json"
        return json.loads(path.read_text()) if path.exists() else {}

    def backend_port(self):
        """Port of the running fake backend the app started (it picks a free one itself)."""
        pids = self.pid_file.read_text().split() if self.pid_file.exists() else []
        ports = set()
        out = subprocess.run(["ss", "-ltnp"], capture_output=True, text=True).stdout
        for line in out.splitlines():
            if any(f"pid={pid}," in line for pid in pids):
                ports.add(int(line.split()[3].rsplit(":", 1)[1]))
        return ports.pop() if len(ports) == 1 else None

    def wait_for_page(self, route_start="/"):
        wait_for("the Local backend", self.backend_port, 60)
        port = self.backend_port()
        # /api/health is polled by the app itself and also starts with "/", so skip the API and the test hooks
        wait_for("the page was requested", lambda: any(
            r.startswith(route_start) and not r.startswith(("/api/", "/__")) for r in safe_state(port)["requests"]), 60)
        find("frame", "Starsky", timeout=60)
        return port

    def opened(self):
        return self.opened_file.read_text().split() if self.opened_file.exists() else []

    def log_text(self):
        logs = list((self.home / ".local" / "state" / "starsky" / "logs").glob("starsky-*.log"))
        return "".join(p.read_text() for p in logs)


def key_events(port, key_name, shift=None):
    return [e for e in safe_state(port)["events"]
            if e.get("key", "").lower() == key_name and e.get("ctrl") and (shift is None or bool(e.get("shift")) == shift)]


def page_loads(port):
    return len([r for r in safe_state(port)["requests"] if not r.startswith("/api/") and not r.startswith("/__")])


# ---- scenarios -------------------------------------------------------------------------------

def scenario_shortcuts_and_menu(s):
    """Ctrl+E, Ctrl+Shift+K, F5, Ctrl+Shift+R, Ctrl+N, and the hamburger menu entries."""
    port = s.wait_for_page()
    check("expected one window at start", len(main_windows()) == 1)
    wait_for("Starsky user agent", lambda: any("starsky/" in a for a in safe_state(port)["agents"]))

    key("ctrl+e")
    wait_for("Ctrl+E reached the web app", lambda: key_events(port, "e", shift=False))
    key("ctrl+shift+k")
    wait_for("Ctrl+Shift+K reached the web app", lambda: key_events(port, "k", shift=True))

    loads = page_loads(port)
    key("F5")
    wait_for("F5 reloaded", lambda: page_loads(port) > loads)
    loads = page_loads(port)
    key("ctrl+shift+r")
    wait_for("Ctrl+Shift+R reloaded", lambda: page_loads(port) > loads)

    key("ctrl+n")
    wait_for("Ctrl+N opened a second window", lambda: len(main_windows()) == 2)
    xdotool("key", "alt+F4")
    wait_for("second window closed", lambda: len(main_windows()) == 1)

    open_menu_item("Open in Browser")
    wait_for("Open in Browser handed the page to the system", lambda: any(u.startswith(f"http://localhost:{port}") for u in s.opened()))
    open_menu_item("Documentation")
    wait_for("Documentation opened", lambda: "https://docs.qdraw.nl/" in s.opened())
    open_menu_item("Release Overview")
    wait_for("Release Overview opened", lambda: "https://github.com/qdraw/starsky/releases" in s.opened())

    open_menu_item("About Starsky")
    find("frame", "About")
    screenshot("shortcuts-about")
    xdotool("key", "Escape")

    before = len(find_all("frame"))
    open_menu_item("Developer Tools")
    wait_for("the inspector opened", lambda: len(find_all("frame")) > before or find_all(None, "Inspector"))
    screenshot("shortcuts-developer-tools")


def scenario_navigation_policy(s):
    """External links leave the app, target=_blank opens an app window, internal links stay."""
    port = s.wait_for_page()
    focus_page()
    xdotool("key", "1")
    wait_for("the external link went to the system", lambda: "https://example.org/outside" in s.opened())
    check("the window stayed on the app", len(main_windows()) == 1)
    xdotool("key", "2")
    wait_for("target=_blank opened an app window", lambda: len(main_windows()) == 2)
    check("target=_blank did not go to the system", not any("/Blank" in u for u in s.opened()))
    wait_for("the new window loaded its route", lambda: any("f=/Blank" in urllib.parse.unquote(r) for r in safe_state(port)["requests"]))


def scenario_persistence(s):
    """Routes, window count and window size come back after a restart."""
    port = s.wait_for_page()
    focus_page()
    xdotool("key", "3")
    wait_for("internal navigation", lambda: any("f=/Photos/a.jpg" in urllib.parse.unquote(r) for r in safe_state(port)["requests"]))
    key("ctrl+n")
    wait_for("second window", lambda: len(main_windows()) == 2)
    focus_page()
    xdotool("key", "4")
    wait_for("second route", lambda: any("f=/Second" in urllib.parse.unquote(r) for r in safe_state(port)["requests"]))
    # the size is saved together with the route, so resize first and navigate again
    xdotool("getactivewindow", "windowsize", "900", "650")
    time.sleep(1)
    xdotool("key", "4")
    wait_for("both routes saved", lambda: len(s.settings().get("Windows", [])) == 2)
    s.quit()
    saved = s.settings()["Windows"]
    check(f"routes saved: {saved}", [w["Route"] for w in saved][0].endswith("f=/Photos/a.jpg"))

    s.start()
    port = s.wait_for_page()
    wait_for("two windows restored", lambda: len(main_windows()) == 2, 60)
    requests = [urllib.parse.unquote(r) for r in safe_state(port)["requests"]]
    check("first route restored", any("f=/Photos/a.jpg" in r for r in requests))
    check("second route restored", any("f=/Second" in r for r in requests))
    widths = sorted(extents(w)[2] for w in main_windows())
    check(f"window size restored (widths {widths})", any(abs(w - 900) < 60 for w in widths))


def scenario_connection_settings(s):
    """Remote mode, URL validation, language, back to Local."""
    s.wait_for_page()
    open_menu_item("Connection Settings")
    dialog = find("frame", "Connection Settings")
    check("Local is the default", s.settings().get("Mode", 0) == 0)
    click(find(None, "Remote (existing server)", dialog))
    wait_for("Remote mode saved", lambda: s.settings().get("Mode") == 1)

    def save_url(url):
        click(find("text", root=dialog))
        xdotool("key", "ctrl+a")
        xdotool("type", "--delay", "20", url)
        click(find("push button", "Save URL", dialog))

    save_url("not a url")
    find(None, "Invalid URL", dialog)
    save_url("ftp://example.org")
    find(None, "http or https", dialog)
    save_url("http://127.0.0.1:1")
    time.sleep(3)  # the check of an unreachable server has to finish before we look at the result
    check("an invalid URL is not saved", not s.settings().get("RemoteBaseUrl"))

    save_url(f"http://127.0.0.1:{REMOTE_PORT}")
    wait_for("remote URL saved", lambda: s.settings().get("RemoteBaseUrl") == f"http://127.0.0.1:{REMOTE_PORT}")
    wait_for("the window reopened on the remote server", lambda: any(
        r.startswith("/?f=") for r in safe_state(REMOTE_PORT)["requests"]))
    screenshot("connection-remote")

    click(find(None, "System default", dialog))
    click(find(None, "Nederlands"))
    wait_for("language saved", lambda: s.settings().get("Language") == "nl")

    click(find(None, "Local (bundled backend)", dialog))
    wait_for("Local mode saved", lambda: s.settings().get("Mode") == 0)
    wait_for("the Local backend started again", s.backend_port, 60)


def scenario_remote_edit_file(s):
    """Remote mode: Ctrl+E downloads the file, the file watcher and the daily log notice it."""
    s.wait_for_page()
    open_menu_item("Connection Settings")
    dialog = find("frame", "Connection Settings")
    click(find(None, "Remote (existing server)", dialog))
    click(find("text", root=dialog))
    xdotool("key", "ctrl+a")
    xdotool("type", "--delay", "20", f"http://127.0.0.1:{REMOTE_PORT}")
    click(find("push button", "Save URL", dialog))
    wait_for("remote URL saved", lambda: s.settings().get("RemoteBaseUrl"))
    xdotool("key", "alt+F4")
    wait_for("settings closed", lambda: not find_all("frame", "Connection Settings"))

    # a folder is not a file: the first attempt has to fail with a message
    key("ctrl+e")
    find(None, "Download failed", timeout=30)
    xdotool("key", "Escape")

    focus_page()
    xdotool("key", "3")
    wait_for("the photo route", lambda: any("f=/Photos/a.jpg" in urllib.parse.unquote(r) for r in safe_state(REMOTE_PORT)["requests"]))
    key("ctrl+e")
    photo = s.home / ".cache" / "starsky" / "tempFolder" / "Photos" / "a.jpg"
    wait_for("the photo was downloaded", photo.exists, 30)
    check("download content", photo.read_bytes() == b"not really a jpeg")
    photo.write_bytes(b"edited")
    wait_for("the file watcher logged the change", lambda: "File changed in workspace" in s.log_text(), 30)
    check("daily log file", list((s.home / ".local" / "state" / "starsky" / "logs").glob("starsky-*.log")))


def scenario_backend_restart(s):
    """A crashed backend is restarted once, a second crash shows an error."""
    port = s.wait_for_page()
    crash(port)
    wait_for("the backend restarted", lambda: len(s.pid_file.read_text().split()) == 2 and s.backend_port(), 60)
    port = s.backend_port()
    wait_for("the window reloaded", lambda: page_loads(port) >= 1, 30)
    crash(port)
    find(None, "stopped unexpectedly", timeout=60)
    screenshot("backend-stopped")


def crash(port):
    try:
        urllib.request.urlopen(f"http://127.0.0.1:{port}/__crash", timeout=5).read()
    except Exception:
        pass


def scenario_backend_missing(s):
    """No backend found: the connection settings open with an explanation."""
    dialog = find("frame", "Connection Settings", timeout=60)
    find(None, "backend not found", dialog)
    screenshot("backend-missing")


def scenario_dutch(s):
    """A saved language setting translates the menu."""
    s.wait_for_page()
    click(find("toggle button", root=main_windows()[-1]))
    find("menu item", "Nieuw venster")
    find("menu item", "Verbindingsinstellingen")
    screenshot("dutch-menu")


SCENARIOS = {
    "shortcuts_and_menu": (scenario_shortcuts_and_menu, {}),
    "navigation_policy": (scenario_navigation_policy, {}),
    "persistence": (scenario_persistence, {}),
    "connection_settings": (scenario_connection_settings, {"with_remote": True}),
    "remote_edit_file": (scenario_remote_edit_file, {"with_remote": True}),
    "backend_restart": (scenario_backend_restart, {}),
    "backend_missing": (scenario_backend_missing, {"backend": "/nonexistent/starsky"}),
    "dutch": (scenario_dutch, {"settings": {"Language": "nl"}}),
}


def main():
    global EXE, OUT
    EXE, OUT = sys.argv[1], Path(sys.argv[2]).resolve()
    OUT.mkdir(parents=True, exist_ok=True)
    names = sys.argv[3:] or list(SCENARIOS)
    failed = []
    for name in names:
        function, options = SCENARIOS[name]
        print(f"--- {name}")
        session = Session(name, **options)
        try:
            session.start()
            function(session)
            print(f"PASS {name}")
        except Exception as error:  # a scenario must never take the others down
            print(f"FAIL {name}: {error!r}")
            screenshot(f"{name}-failure")
            failed.append(name)
        finally:
            session.stop()
            time.sleep(1)
    if failed:
        print("FAILED:", ", ".join(failed))
        raise SystemExit(1)
    print("ALL PASSED")


if __name__ == "__main__":
    main()
