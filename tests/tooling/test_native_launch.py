import gzip
import importlib.util
import io
import os
import tarfile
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
PATCH = "12.2.0-mydmsvn.2"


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
        "extent": {"width": 4800, "height": 320000}, "offset": {"x": 0, "y": 0},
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

    def test_initial_scroll_extent_and_offsets_are_required(self):
        for field in ("extent", "offset"):
            data = sample()
            del data[field]
            with self.subTest(missing=field), self.assertRaises(ValueError):
                self.check(data)
        for field, key, value in (("extent", "width", 0), ("extent", "width", 1260),
                                  ("extent", "height", 702), ("extent", "height", "Infinity"),
                                  ("extent", "width", float("nan")), ("offset", "x", "NaN"),
                                  ("offset", "x", True), ("offset", "x", float("inf")),
                                  ("offset", "y", -1), ("offset", "x", 2), ("offset", "y", 999999)):
            data = sample()
            data[field][key] = value
            with self.subTest(field=field, key=key, value=value), self.assertRaises(ValueError):
                self.check(data)

    def test_reported_prefix_and_logical_rows_cover_the_observed_dock_viewport(self):
        # Dimensions observed on the rendered Dock document. Mutations leave the rest of the receipt intact.
        data = sample() | {"viewport": {"width": 1278, "height": 612}, "cellsWidth": 1278,
                           "logicalRows": 20, "lastSlot": 19}
        self.check(data)
        for mutation in ({"visibleColumns": list(range(39)), "renderPlanCount": 40},
                         {"visibleColumns": [0], "renderPlanCount": 1},
                         {"visibleColumns": [0], "renderPlanCount": 1, "cellsWidth": 120},
                         {"logicalRows": 1, "lastSlot": 0, "lastLineId": data["firstLineId"]}):
            with self.subTest(mutation=mutation), self.assertRaises(ValueError):
                self.check(data | mutation)

    def test_coverage_uses_fixture_geometry_at_a_different_viewport_and_rounded_edge(self):
        # First three fixed columns total 350 DIP. The next header can touch the rounded boundary.
        for width, visible in ((347, 3), (350, 3), (350.25, 3), (350.25, 4), (500.25, 5)):
            data = sample() | {"viewport": {"width": width, "height": 320}, "cellsWidth": width,
                               "visibleColumns": list(range(visible)), "renderPlanCount": visible,
                               "logicalRows": 10, "lastSlot": 9}
            with self.subTest(width=width, visible=visible):
                self.check(data)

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
            base = Path(directory).resolve()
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

class PackageArchiveTests(unittest.TestCase):
    def setUp(self):
        temporary = tempfile.TemporaryDirectory()
        self.addCleanup(temporary.cleanup)
        root = Path(temporary.name)
        self.package = root / "package"
        self.archive = root / "package.tar.gz"
        self.notices = "third-party-notices/runtime/LICENSE"
        self.runtime = "libcoreclr.so"
        self.required = ["GridLookupDock.Spike", "Avalonia.Controls.DataGrid.dll", "third-party-notices/INDEX.txt"]
        for name in [*self.required, self.notices, self.runtime]:
            path = self.package / name
            path.parent.mkdir(parents=True, exist_ok=True)
            path.write_bytes(name.encode("utf-8"))
        (self.package / self.required[0]).chmod(0o755)

    def make_archive(self, *, omit=None, corrupted=None, extra=None, kind=tarfile.REGTYPE, mode_override=None):
        with tarfile.open(self.archive, "w:gz") as tar:
            for path in sorted(self.package.rglob("*")):
                name = path.relative_to(self.package).as_posix()
                if name == omit:
                    continue
                entry = tar.gettarinfo(str(path), "./" + name)
                if mode_override is not None and name == mode_override[0]:
                    entry.mode = mode_override[1]
                data = path.read_bytes() if path.is_file() else b""
                if name == corrupted:
                    data = b"changed"
                    entry.size = len(data)
                tar.addfile(entry, io.BytesIO(data))
            if extra is not None:
                entry = tarfile.TarInfo(extra)
                entry.type = kind
                if kind in (tarfile.SYMTYPE, tarfile.LNKTYPE):
                    entry.linkname = self.runtime
                tar.addfile(entry)

    def verify(self):
        return native.archive_hashes(self.package, self.archive, self.required)

    def test_every_published_file_has_a_matching_archived_digest(self):
        self.make_archive()
        hashes = self.verify()
        self.assertEqual({p.relative_to(self.package).as_posix(): native.file_hash(p)
                          for p in self.package.rglob("*") if p.is_file()}, hashes)

    def test_missing_runtime_or_notice_and_changed_dependency_fail(self):
        for kwargs in ({"omit": self.runtime}, {"omit": self.notices}, {"corrupted": self.runtime}):
            self.make_archive(**kwargs)
            with self.subTest(kwargs=kwargs), self.assertRaises(ValueError):
                self.verify()

    def test_extra_duplicate_alias_traversal_or_special_entries_fail(self):
        for name, kind in (("extra", tarfile.REGTYPE), (self.runtime, tarfile.REGTYPE),
                           ("./../escape", tarfile.REGTYPE), ("/absolute", tarfile.REGTYPE),
                           ("C:/outside", tarfile.REGTYPE), ("bad\\path", tarfile.REGTYPE),
                           ("link", tarfile.SYMTYPE), ("hardlink", tarfile.LNKTYPE),
                           ("pipe", tarfile.FIFOTYPE), ("wrong-dir", tarfile.DIRTYPE)):
            self.make_archive(extra=name, kind=kind)
            with self.subTest(name=name, kind=kind), self.assertRaises(ValueError):
                self.verify()

    def test_link_or_fifo_cannot_replace_a_required_regular_dependency(self):
        for kind in (tarfile.SYMTYPE, tarfile.LNKTYPE, tarfile.FIFOTYPE):
            self.make_archive(omit=self.runtime, extra=self.runtime, kind=kind)
            with self.subTest(kind=kind), self.assertRaises(ValueError):
                self.verify()

    def test_missing_or_corrupt_gzip_footer_cannot_qualify(self):
        self.make_archive()
        original = self.archive.read_bytes()
        for mutation in (original[:-8], original[:-8] + bytes(8)):
            self.archive.write_bytes(mutation)
            with self.subTest(footer=mutation[-8:]), self.assertRaises((EOFError, gzip.BadGzipFile, ValueError)):
                self.verify()

    def test_platform_executable_bits_are_preserved(self):
        self.make_archive(mode_override=(self.required[0], 0o644))
        if os.name == "nt":
            self.verify()  # Windows executability is independent of POSIX mode bits.
        else:
            with self.assertRaisesRegex(ValueError, "Archive permissions differ"):
                self.verify()

    def test_archive_cannot_make_a_readable_dependency_unreadable_on_posix(self):
        dll = "Avalonia.Controls.DataGrid.dll"
        (self.package / dll).chmod(0o644)
        self.make_archive(mode_override=(dll, 0))
        if os.name == "nt":
            self.verify()
        else:
            with self.assertRaisesRegex(ValueError, "Archive permissions differ"):
                self.verify()
