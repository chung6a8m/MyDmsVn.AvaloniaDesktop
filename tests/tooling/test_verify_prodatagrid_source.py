import hashlib
import json
import runpy
import shutil
import tempfile
import unittest
from pathlib import Path


ROOT = Path(__file__).resolve().parents[2]
SPIKE = ROOT / "spikes/ad-00b"
VERIFY = runpy.run_path(str(ROOT / "tools/verify-prodatagrid-source.py"))["verify"]


class SourceIntegrityTests(unittest.TestCase):
    def setUp(self):
        temporary = tempfile.TemporaryDirectory()
        self.addCleanup(temporary.cleanup)
        self.project = Path(temporary.name) / "ProDataGrid.Patched"
        shutil.copytree(SPIKE / self.project.name, self.project, ignore=shutil.ignore_patterns("obj", "bin"))
        shutil.copytree(SPIKE / "notices", self.project.parent / "notices")

    def test_expected_sources_and_notices(self):
        self.assertEqual(387, len(VERIFY(self.project)))

    def test_mutated_source(self):
        path = self.project / "DataGrid.cs"
        path.write_bytes(path.read_bytes() + b"\n")
        with self.assertRaisesRegex(ValueError, r"DataGrid\.cs"):
            VERIFY(self.project)

    def test_replacing_source_and_recomputing_its_manifest_fails(self):
        path = self.project / "Primitives/DataGridRowsPresenter.FlatVisualLayout.cs"
        path.write_bytes(path.read_bytes() + b"\n")
        receipt = self.project / "upstream.json"
        manifest = json.loads(receipt.read_bytes())
        files = manifest["files"]
        files[path.relative_to(self.project).as_posix()]["effectiveSha256"] = hashlib.sha256(path.read_bytes()).hexdigest()
        lines = (f"{entry['effectiveSha256']}  {name}\n" for name, entry in sorted(files.items()))
        manifest["effectiveSha256"] = hashlib.sha256("".join(lines).encode()).hexdigest()
        receipt.write_text(json.dumps(manifest))
        with self.assertRaisesRegex(ValueError, "effective aggregate"):
            VERIFY(self.project)

    def test_missing_theme(self):
        (self.project / "Themes/Flat.xaml").unlink()
        with self.assertRaisesRegex(ValueError, "missing.*Flat.xaml"):
            VERIFY(self.project)

    def test_unexpected_compilation_input(self):
        (self.project / "Extra.cs").write_bytes(b"")
        with self.assertRaisesRegex(ValueError, "unexpected.*Extra.cs"):
            VERIFY(self.project)
