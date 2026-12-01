"""Exercise native lookup on the isolated Xvfb display of the Linux CI job."""
from collections import deque
import json
import os
from pathlib import Path
import re
import subprocess
import tempfile
import time

import pyatspi

ARTIFACTS = Path("artifacts/ad-00b").resolve()
REPORT = ARTIFACTS / "evidence/x11-input.json"


def await_value(read, description, timeout=12):
    deadline = time.monotonic() + timeout
    while time.monotonic() < deadline:
        result = read()
        if result:
            return result
        time.sleep(0.1)
    raise RuntimeError(f"Timed out waiting for {description}")


def find_accessible(matches):
    nodes = deque([pyatspi.Registry.getDesktop(0)])
    while nodes:
        node = nodes.popleft()
        if not node:
            continue
        name = node.name or ""
        if matches(name):
            return node
        # Skip the document's large grid and its virtual rows.
        if name != "Dòng bán hàng" and node.childCount < 100:
            nodes.extend(child for child in node if child)
    return None


def xdo(*args):
    subprocess.run(["xdotool", *args], check=True, timeout=5)


def set_clip(value):
    subprocess.run(["xclip", "-selection", "clipboard", "-in"], input=value.encode(),
                   stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL, check=True, timeout=3)


def copied_text(expected):
    xdo("key", "ctrl+a", "ctrl+c")

    def read():
        clip = subprocess.run(["xclip", "-selection", "clipboard", "-out"], capture_output=True, timeout=3)
        return expected if clip.returncode == 0 and clip.stdout.decode() == expected else None

    result = await_value(read, f"copied editor text {expected!r}")
    xdo("key", "End")
    return result


def scenario(receipt):
    def count(expected):
        node = find_accessible(lambda name: name.endswith(" dòng") and re.sub(r"\D", "", name) == str(expected))
        return node.name if node else None

    receipt["rowsBefore"] = await_value(lambda: count(10000), "initial document count")
    button = await_value(lambda: find_accessible(lambda name: name == "Tra sản phẩm"), "product lookup button")
    rect = button.queryComponent().getExtents(pyatspi.DESKTOP_COORDS)
    if min(rect.width, rect.height) <= 0:
        raise RuntimeError("Lookup button has no visible bounds")
    window_id = subprocess.check_output(["xdotool", "search", "--onlyvisible", "--name", "^AD-00B"], text=True).splitlines()[0]
    xdo("windowfocus", "--sync", window_id)
    xdo("mousemove", str(rect.x + rect.width // 2), str(rect.y + rect.height // 2), "click", "1")

    # The flyout focuses its filter. Copy back from the focused OS control after each edit.
    set_clip("initial clipboard")
    xdo("type", "TR")
    receipt["focusedFilter"] = copied_text("TR")
    set_clip("-03")
    xdo("key", "ctrl+v")
    receipt["afterPaste"] = copied_text("TR-03")
    xdo("key", "ctrl+z")
    receipt["afterUndo"] = copied_text("TR")
    set_clip("-03")
    xdo("key", "ctrl+v")
    receipt["filterBeforeSelection"] = copied_text("TR-03")
    # Allow the synthetic search to finish before moving focus to its first match.
    time.sleep(0.6)
    xdo("key", "Down", "Return")
    receipt["rowsAfter"] = await_value(lambda: count(10001), "selection to add one Sales row")


def main():
    display = os.environ.get("DISPLAY", "")
    match = re.fullmatch(r":(\d+)(?:\.\d+)?", display)
    if not match:
        raise RuntimeError("Run the probe in an isolated xvfb-run session")
    server_pid = Path(f"/tmp/.X{match[1]}-lock").read_text().strip()
    if Path(f"/proc/{server_pid}/exe").resolve().name != "Xvfb":
        raise RuntimeError("Refusing to use a user's desktop clipboard")
    receipt = {"scenario": "Lookup filter paste, undo, focus and add row", "display": "Xvfb/X11",
               "os": Path("/etc/os-release").read_text().splitlines(), "architecture": os.uname().machine}
    REPORT.parent.mkdir(parents=True, exist_ok=True)
    try:
        with tempfile.TemporaryDirectory() as cwd:
            app = subprocess.Popen([ARTIFACTS / "package/GridLookupDock.Spike"], cwd=cwd)
            try:
                scenario(receipt)
                receipt["outcome"] = "PASS"
            finally:
                app.terminate()
                app.wait(timeout=8)
    except Exception as error:
        receipt.update(outcome="FAIL", error=str(error))
        raise
    finally:
        REPORT.write_text(json.dumps(receipt, indent=2, ensure_ascii=False) + "\n", encoding="utf-8")


if __name__ == "__main__":
    main()
