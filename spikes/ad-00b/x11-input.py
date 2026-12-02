"""Exercise inline and toolbar lookup on the isolated Xvfb display of Linux CI."""
from collections import deque
from datetime import datetime, timezone
import hashlib
import json
import os
from pathlib import Path
import re
import subprocess
import tempfile
import time

import pyatspi
from gi.repository import GLib

ARTIFACTS = Path("artifacts/ad-00b").resolve()
REPORT = ARTIFACTS / "evidence/x11-input.json"
SNAPSHOTS = REPORT.parent / "x11-snapshots" / datetime.now(timezone.utc).strftime("%Y%m%dT%H%M%S%fZ")
_snapshot_sequence = 0


def await_value(read, description, timeout=12):
    deadline = time.monotonic() + timeout
    while time.monotonic() < deadline:
        result = read()
        if result:
            return result
        time.sleep(0.1)
    raise RuntimeError(f"Timed out waiting for {description}")


def find_accessible(matches):
    context = GLib.MainContext.default()
    while context.pending():
        context.iteration(False)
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


def read_clip():
    clip = subprocess.run(["xclip", "-selection", "clipboard", "-out"], capture_output=True, timeout=3)
    return clip.stdout.decode() if clip.returncode == 0 else None


def set_clip(value):
    subprocess.run(["xclip", "-selection", "clipboard", "-in"], input=value.encode(),
                   stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL, check=True, timeout=3)
    await_value(lambda: read_clip() == value, "external clipboard owner to publish text")


def editor_text(expected):
    editor = find_accessible(lambda name: name == "Tìm sản phẩm")
    if editor is not None:
        text = editor.queryText()
        await_value(lambda: text.getText(0, -1) == expected, f"accessible editor text {expected!r}")
        return text.getText(0, -1)

    # Some X11 popup hosts expose their content only to the keyboard. Allow the async
    # paste to consume its X selection before requesting a new selection from Copy.
    time.sleep(0.6)
    xdo("key", "ctrl+a", "ctrl+c")
    value = read_clip()
    try:
        def copied():
            nonlocal value
            value = read_clip()
            return value == expected
        await_value(copied, f"copied editor text {expected!r}")
    except RuntimeError as error:
        raise RuntimeError(f"Expected {expected!r}, last copied value {value!r}") from error
    xdo("key", "End")
    return value


def snapshot(label):
    global _snapshot_sequence
    _snapshot_sequence += 1
    stem = SNAPSHOTS / f"{_snapshot_sequence:03d}-{label}"
    stem.with_suffix(".request").touch(exist_ok=False)
    response = stem.with_suffix(".json")
    await_value(response.is_file, f"snapshot {label}")
    data = json.loads(response.read_text(encoding="utf-8"))
    if "error" in data:
        raise RuntimeError(f"Snapshot {label} failed: {data['error']}")
    data["evidencePath"] = response.relative_to(REPORT.parent).as_posix()
    return data


def focused_grid(data):
    candidates = [(window, grid) for window in data["windows"] for grid in window["grids"]
                  if window["isActive"]]
    if len(candidates) != 1:
        raise RuntimeError(f"Expected one grid in the active native window, observed {len(candidates)}")
    return candidates[0][1]


def inline_text(receipt, label, expected, *, ready=False, highlighted=None, starting=False):
    def read():
        data = snapshot(label)
        try:
            grid = focused_grid(data)
        except RuntimeError:
            if starting:
                return None
            raise
        edit, editor = grid["inlineLookup"], grid["editor"]
        if edit is None or editor is None or not editor["focused"]:
            if starting:
                return None
            raise RuntimeError(f"Inline editor lost focus at {label}")
        if edit["pendingText"] != expected or editor["text"] != expected:
            return None
        if ready and (edit["isLoading"] or not edit["isPopupOpen"] or not edit["items"]):
            return None
        if highlighted is not None and (edit["highlighted"] or {}).get("productId") != highlighted:
            return None
        receipt[label] = {"text": editor["text"], "snapshot": data["evidencePath"]}
        return grid
    return await_value(read, f"focused inline text {expected!r}")


def visible_button(name):
    button = await_value(lambda: find_accessible(lambda candidate: candidate == name), f"button {name}")
    rect = button.queryComponent().getExtents(pyatspi.DESKTOP_COORDS)
    if min(rect.width, rect.height) <= 0:
        raise RuntimeError(f"Button {name} has no visible bounds")
    return rect


def click_button(name):
    rect = visible_button(name)
    xdo("mousemove", str(rect.x + rect.width // 2), str(rect.y + rect.height // 2), "click", "1")


def scenario(receipt):
    def count(expected):
        node = find_accessible(lambda name: name.endswith(" dòng") and re.sub(r"\D", "", name) == str(expected))
        return node.name if node else None

    receipt["rowsBefore"] = await_value(lambda: count(100), "initial document count")
    window_id = subprocess.check_output(["xdotool", "search", "--onlyvisible", "--name", "^AD-00B"], text=True).splitlines()[0]
    xdo("windowfocus", "--sync", window_id)
    initial = snapshot("initial")
    for key, filename in [("assembly", "Avalonia.Controls.DataGrid.dll"), ("clientAssembly", "GridLookupDock.Spike.dll")]:
        expected = hashlib.sha256((ARTIFACTS / "package" / filename).read_bytes()).hexdigest()
        if initial[key]["sha256"] != expected:
            raise RuntimeError(f"Loaded {filename} does not match the published package")
    if not initial["clientAssembly"]["informationalVersion"].endswith("+" + receipt["testedSha"]):
        raise RuntimeError("Loaded client revision does not match the tested source")
    receipt["assembly"] = initial["assembly"]
    receipt["clientAssembly"] = initial["clientAssembly"]

    inline = receipt["inline"] = {}
    click_button("Thêm dòng")
    inline["rowsAfterAdd"] = await_value(lambda: count(101), "one blank draft row")
    draft = inline_text(inline, "blank", "", starting=True)["selectedLine"]
    if draft["productId"] != 0:
        raise RuntimeError("New draft must have no committed product")
    inline["lineId"] = draft["lineId"]
    xdo("type", "TR")
    inline_text(inline, "typed", "TR")
    set_clip("-03")
    xdo("key", "ctrl+v")
    inline_text(inline, "afterPaste", "TR-03")
    xdo("key", "ctrl+z")
    inline_text(inline, "afterUndo", "TR")
    set_clip("-03")
    xdo("key", "ctrl+v")
    pending = inline_text(inline, "beforeSelection", "TR-03", ready=True)
    if pending["selectedLine"]["productId"] != 0:
        raise RuntimeError("Typing or searching implicitly committed the draft product")
    if not any(option["productId"] == 319 for option in pending["inlineLookup"]["items"]):
        raise RuntimeError("Expected catalog result TR-03 was not observed")
    xdo("key", "Down")
    navigated = inline_text(inline, "highlighted", "TR-03", ready=True, highlighted=319)
    if navigated["selectedLine"]["productId"] != 0:
        raise RuntimeError("Moving the highlight implicitly committed the draft product")
    xdo("key", "Return")

    def committed():
        data = snapshot("inline-committed")
        grid = focused_grid(data)
        line = grid["selectedLine"]
        if grid["inlineLookup"] is not None or line["productId"] == 0:
            return None
        actual = (line["lineId"], line["saleLineId"], line["productId"], line["productCode"],
                  line["productName"], line["unit"], line["qty"]["value"], line["unitPrice"]["value"], line["gift"])
        expected = (draft["lineId"], draft["saleLineId"], 319, "TR-03", "Trà xanh", "Túi", 1, 0, False)
        if actual != expected:
            raise RuntimeError(f"Inline commit changed the wrong row or values: {actual!r}")
        inline["afterCommit"] = data["evidencePath"]
        return line
    await_value(committed, "inline commit on the same LineId")
    inline["rowsAfterCommit"] = await_value(lambda: count(101), "inline selection to retain the draft count")
    inline["outcome"] = "PASS"

    # Retain the original AD-00B toolbar path as a separate legacy regression.
    toolbar = receipt["toolbar"] = {}
    click_button("Tra sản phẩm")

    # The flyout focuses its filter. Copy back from the focused OS control after each edit.
    set_clip("initial clipboard")
    xdo("type", "TR")
    toolbar["focusedFilter"] = editor_text("TR")
    set_clip("-03")
    xdo("key", "ctrl+v")
    toolbar["afterPaste"] = editor_text("TR-03")
    xdo("key", "ctrl+z")
    toolbar["afterUndo"] = editor_text("TR")
    set_clip("-03")
    xdo("key", "ctrl+v")
    toolbar["filterBeforeSelection"] = editor_text("TR-03")
    # Allow the synthetic search to finish before moving focus to its first match.
    time.sleep(0.6)
    xdo("key", "Down", "Return")
    toolbar["rowsAfter"] = await_value(lambda: count(102), "toolbar selection to add one Sales row")
    toolbar["outcome"] = "PASS"


def main():
    display = os.environ.get("DISPLAY", "")
    match = re.fullmatch(r":(\d+)(?:\.\d+)?", display)
    if not match:
        raise RuntimeError("Run the probe in an isolated xvfb-run session")
    server_pid = Path(f"/tmp/.X{match[1]}-lock").read_text().strip()
    if Path(f"/proc/{server_pid}/exe").resolve().name != "Xvfb":
        raise RuntimeError("Refusing to use a user's desktop clipboard")
    receipt = {"scenario": "Inline and toolbar lookup paste, undo, focus and selection", "display": "Xvfb/X11",
               "os": Path("/etc/os-release").read_text().splitlines(), "architecture": os.uname().machine,
               "testedSha": subprocess.check_output(["git", "rev-parse", "HEAD"], text=True).strip(),
               "argv": ["--renderer", "nested", "--fixture", "sales", "--rows", "100", "--editor-culture", "vi-VN"]}
    REPORT.parent.mkdir(parents=True, exist_ok=True)
    SNAPSHOTS.mkdir(parents=True, exist_ok=False)
    try:
        pyatspi.Registry.getDesktop(0)  # Start the accessibility bus before the application connects.
        with tempfile.TemporaryDirectory() as cwd:
            env = dict(os.environ, AD00D_SNAPSHOT_DIR=str(SNAPSHOTS))
            app = subprocess.Popen([ARTIFACTS / "package/GridLookupDock.Spike", *receipt["argv"]], cwd=cwd, env=env)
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
