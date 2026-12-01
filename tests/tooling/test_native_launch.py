import importlib.util
import subprocess
import tempfile
import unittest
from pathlib import Path
from unittest.mock import patch

SCRIPT = Path(__file__).resolve().parents[2] / "spikes/ad-00b/native-launch.py"
spec = importlib.util.spec_from_file_location("native_launch", SCRIPT)
native = importlib.util.module_from_spec(spec)
spec.loader.exec_module(native)

SHA = "f" * 40
HASH = "a" * 64
PATCH = "12.2.0-mydmsvn.1"


def sample():
    return {
        "schemaVersion": 1, "scenario": "native-launch", "outcome": "PASS", "error": None,
        "runtimeIdentifier": "linux-x64", "processArchitecture": "X64", "os": "Linux", "runtime": ".NET 10",
        "editorCulture": "vi-VN", "window": {"width": 1280, "height": 800, "renderScaling": 1},
        "totalColumns": 40, "totalRows": 10000, "requestedMode": "Virtualized",
        "effectiveBackend": "VirtualSurface", "rowless": True, "fallback": False,
        "logicalRows": 23, "firstSlot": 0, "lastSlot": 22, "visibleColumns": list(range(11)),
        "firstLineId": "614093eb-75ba-4b08-9daf-f67f8e41da12", "lastLineId": "eef70bee-7ab2-4a70-a675-5904deb552ad",
        "viewport": {"width": 1260, "height": 703}, "cellsWidth": 1260,
        "surfaceCount": 1, "renderPlanCount": 11, "visualRows": 0, "displayedRowControls": 0,
        "recycledRows": 0, "ownedRows": 0, "ownedCells": 0, "populatedCells": 0,
        "compatibilityCells": 0, "visualCells": 0, "editor": None,
        "assembly": {"fullName": "Avalonia.Controls.DataGrid, Version=12.2.0.0, Culture=neutral, PublicKeyToken=c8d484a7012f9a8b",
                     "informationalVersion": PATCH + "+" + SHA, "sha256": HASH}
    }


class NativeReceiptTests(unittest.TestCase):
    def check(self, data, renderer="virtualized"):
        native.validate(data, "linux-x64", renderer, "vi-VN", SHA, PATCH, HASH)

    def test_surface_rowless_and_with_materialized_rows(self):
        receipt = sample()
        self.check(receipt)
        receipt.update(rowless=False, displayedRowControls=23, ownedRows=23, visualRows=23)
        self.check(receipt)

    def test_nested_requires_retained_cells(self):
        receipt = sample()
        receipt.update(requestedMode="Nested", effectiveBackend="Nested", rowless=False,
                       surfaceCount=0, renderPlanCount=0, displayedRowControls=23, ownedRows=23,
                       visualRows=23, visualCells=920, ownedCells=920, populatedCells=920)
        self.check(receipt, "nested")
        receipt["populatedCells"] = 0
        with self.assertRaises(ValueError):
            self.check(receipt, "nested")

    def test_ineligible_or_empty_display_is_rejected(self):
        for field, value in (("fallback", True), ("effectiveBackend", "Flat"), ("logicalRows", 0),
                             ("surfaceCount", 0), ("renderPlanCount", 0), ("visibleColumns", []),
                             ("visibleColumns", [0, 1, 40]), ("firstSlot", 23), ("ownedCells", 40),
                             ("displayedRowControls", 10000), ("ownedRows", 9999), ("firstLineId", None)):
            with self.subTest(field=field), self.assertRaises(ValueError):
                self.check(sample() | {field: value})

    def test_recycled_pool_is_part_of_the_idle_window_budget(self):
        receipt = sample()
        receipt.update(rowless=False, visualRows=23, displayedRowControls=23, recycledRows=9976, ownedRows=9999)
        with self.assertRaisesRegex(ValueError, "materialized rows"):
            self.check(receipt)

    def test_wrong_or_malformed_identity_and_fixture(self):
        for field, value in (("schemaVersion", True), ("outcome", "ERROR"), ("totalRows", 2),
                             ("totalColumns", 41), ("runtimeIdentifier", "win-x64"),
                             ("processArchitecture", "Arm64"), ("editorCulture", "en-US"),
                             ("cellsWidth", float("nan")), ("rowless", "true"), ("surfaceCount", True),
                             ("window", {"width": float("inf"), "height": 800, "renderScaling": 1})):
            with self.subTest(field=field), self.assertRaises(ValueError):
                self.check(sample() | {field: value})
        for field, value in (("sha256", "b" * 64), ("informationalVersion", PATCH + "+" + "0" * 40),
                             ("fullName", "Avalonia.Controls.DataGrid")):
            data = sample()
            data["assembly"][field] = value
            with self.subTest(field=field), self.assertRaises(ValueError):
                self.check(data)
        with self.assertRaises(ValueError):
            self.check({})

    def test_provenance_requires_clean_source_but_allows_ignored_outputs(self):
        with tempfile.TemporaryDirectory() as directory:
            root = Path(directory)
            def git(*args):
                subprocess.run(["git", *args], cwd=root, check=True, capture_output=True)
            git("init", "--quiet")
            (root / ".gitignore").write_text("artifacts/\n")
            (root / "Program.cs").write_text("// committed\n")
            git("add", ".")
            git("-c", "user.email=test@example.invalid", "-c", "user.name=Test", "commit", "-qm", "baseline")
            (root / "artifacts").mkdir()
            (root / "artifacts/receipt.json").write_text("{}")
            native.require_clean_source(root)
            with self.subTest(change="untracked"):
                (root / "Extra.cs").write_text("// compiled by SDK wildcard")
                with self.assertRaisesRegex(ValueError, "clean"):
                    native.require_clean_source(root)
                (root / "Extra.cs").unlink()
            (root / "Program.cs").write_text("// local edits")
            for change in ("unstaged", "staged"):
                with self.subTest(change=change), self.assertRaisesRegex(ValueError, "clean"):
                    native.require_clean_source(root)
                git("add", "Program.cs")

    def test_stale_success_removed_and_failures_keep_fresh_diagnostics(self):
        with tempfile.TemporaryDirectory() as directory:
            base = Path(directory)
            package = base / "package"
            package.mkdir()
            report = base / "evidence/observed.json"
            report.parent.mkdir()
            for failure in ("no-report", "timeout", "nonzero", "malformed"):
                with self.subTest(failure=failure):
                    report.write_text('{"outcome":"PASS"}')
                    def process(command, *, cwd, **kwargs):
                        self.assertEqual(command, [str(package / native.executable_name()), "--renderer", "virtualized",
                                                   "--editor-culture", "vi-VN", "--native-probe", str(report)])
                        self.assertFalse(report.exists())
                        self.assertFalse(Path(cwd).is_relative_to(package))
                        if failure == "timeout":
                            raise subprocess.TimeoutExpired(command, 90)
                        if failure == "nonzero":
                            report.write_text('{"outcome":"ERROR","error":"missing pinned diagnostic"}')
                        if failure == "malformed":
                            report.write_text("{truncated")
                        return subprocess.CompletedProcess(command, 2 if failure == "nonzero" else 0)
                    with patch.object(native.subprocess, "run", process), self.assertRaises(ValueError):
                        native.launch(package, report, "virtualized", "vi-VN")
                    if failure == "nonzero":
                        self.assertIn("missing pinned diagnostic", report.read_text())
