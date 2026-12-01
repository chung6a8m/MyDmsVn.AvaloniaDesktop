import hashlib
import json
import os
from pathlib import Path
import runpy
import subprocess
import tempfile
import unittest
from unittest import mock


TOOL = Path(__file__).resolve().parents[2] / "tools/import-backend-contract.py"
SAMPLE = "docs/contracts/web2-v1/sample.json"
RAW = b'\xef\xbb\xbf{"value":true}\r\n'


class ImportContractTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.workspace = tempfile.TemporaryDirectory()
        cls.addClassCleanup(cls.workspace.cleanup)
        root = Path(cls.workspace.name)
        repo = root / "source"
        repo.mkdir()

        def git(*args):
            return subprocess.check_output(["git", "-C", str(repo), *args], stderr=subprocess.PIPE)

        git("init", "-q")
        git("config", "core.autocrlf", "false")
        files = [
            "docs/runbooks/master-write-recovery.md",
            "src/MyDmsVn.Server.AspNetCoreHost/Composition/NativeRouteContract.cs",
            "src/MyDmsVn.Server.AspNetCoreHost/Composition/NativeApiRegistration.cs",
            "src/MyDmsVn.Server.AspNetCoreHost/CoreApiBoundary.cs",
            "src/MyDmsVn.Server.AspNetCoreHost/Features/Auth/AuthController.cs",
            "src/MyDmsVn.Contracts/MasterWriteProtocol.cs",
            "src/MyDmsVn.Contracts/SecurityWriteProtocol.cs",
            "tests/MyDmsVn.Server.AspNetCoreHost.Tests/MasterWriteFingerprintTests.cs",
            "tests/MyDmsVn.Server.AspNetCoreHost.Tests/MasterWriteSecurityContractTests.cs",
        ]
        for profile in ["web2-v1", "web3-v1", "web4-v1", "web5-resolution-v1",
                        "web6-resend-eligibility-v1"]:
            files.append(f"docs/contracts/{profile}/README.md")
        for name in files:
            path = repo / name
            path.parent.mkdir(parents=True, exist_ok=True)
            path.write_bytes(b"reference\n")
        (repo / SAMPLE).write_bytes(RAW)
        attr = repo / "docs/contracts/web3-v1/.gitattributes"
        attr.write_bytes(b"* text eol=lf\n")
        (repo / "outside.txt").write_bytes(b"excluded")
        (repo / "docs/contracts/web2-v1/manifest.json").write_text(
            json.dumps({"fixtures": [{"file": "sample.json", "sha256": hashlib.sha256(RAW).hexdigest()}]}),
            encoding="utf-8",
        )
        git("add", ".")
        git("-c", "user.name=Test", "-c", "user.email=test@example.invalid",
            "-c", "commit.gpgsign=false", "commit", "-qm", "fixture")
        cls.commit = git("rev-parse", "HEAD").decode().strip()
        cls.bundle = root / "source.bundle"
        git("bundle", "create", str(cls.bundle), "HEAD")
        cls.alternate = root / "alternate.bundle"
        git("update-ref", "refs/contracts/test-pin", cls.commit)
        git("bundle", "create", str(cls.alternate), "refs/contracts/test-pin")
        # A new pinned commit with a legitimate Git blob but a stale upstream digest.
        changed = repo / SAMPLE
        changed.write_bytes(b"different contents")
        git("add", str(changed))
        git("-c", "user.name=Test", "-c", "user.email=test@example.invalid",
            "-c", "commit.gpgsign=false", "commit", "-qm", "stale manifest")
        cls.stale_commit = git("rev-parse", "HEAD").decode().strip()
        cls.stale = root / "stale.bundle"
        git("bundle", "create", str(cls.stale), "HEAD")

    def setUp(self):
        directory = tempfile.TemporaryDirectory()
        self.addCleanup(directory.cleanup)
        self.root = Path(directory.name)
        self.output = self.root / "backend"
        self.lock = self.root / "lock.json"
        self.pin = {
            "source": {"repository": "test/contracts", "commit": self.commit},
            "referenceFiles": [],
            "corpus": {"status": "NOT_IMPORTED"},
        }
        self.save_lock()
        self.assertTrue(TOOL.is_file(), "offline importer is missing")
        self.api = runpy.run_path(str(TOOL))

    def save_lock(self):
        self.lock.write_text(json.dumps(self.pin), encoding="utf-8")

    def do_import(self):
        return self.api["import_contracts"](self.bundle, self.lock, self.output)

    def verify(self):
        return self.api["verify_contracts"](self.lock, self.output)

    def test_rejects_wrong_commit_without_replacing_output(self):
        self.output.mkdir()
        (self.output / "sentinel").write_bytes(b"prior output")
        self.pin["source"]["commit"] = "0" * 40
        self.save_lock()
        self.assertTrue(self.do_import().errors)
        self.assertEqual({"sentinel"}, {p.name for p in self.output.iterdir()})
        self.assertEqual(b"prior output", (self.output / "sentinel").read_bytes())

    def test_preserves_bom_crlf_and_sha256(self):
        report = self.do_import()
        self.assertEqual([], report.errors)
        self.assertGreater(report.file_count, 0)
        self.assertEqual(RAW, (self.output / SAMPLE).read_bytes())
        manifest = json.loads((self.output / "import-manifest.json").read_bytes())
        records = {r["sourcePath"]: r for r in manifest["files"]}
        self.assertEqual(hashlib.sha256(RAW).hexdigest(), records[SAMPLE]["sha256"])
        self.assertEqual(self.commit, records[SAMPLE]["commit"])
        self.assertFalse((self.output / "outside.txt").exists())
        self.assertFalse(list(self.output.rglob(".gitattributes")))
        self.assertEqual([], self.verify().errors)

    def test_rejects_manifest_path_escape(self):
        self.assertEqual([], self.do_import().errors)
        path = self.output / "import-manifest.json"
        manifest = json.loads(path.read_bytes())
        manifest["files"][0]["importedPath"] = "../outside.txt"
        path.write_text(json.dumps(manifest), encoding="utf-8")
        self.assertTrue(self.verify().errors)

    def test_detects_missing_or_mutated_blob(self):
        self.assertEqual([], self.do_import().errors)
        path = self.output / SAMPLE
        path.write_bytes(RAW[:-1] + b"!")
        self.assertTrue(self.verify().errors)
        path.unlink()
        self.assertTrue(self.verify().errors)

    def test_rejects_disagreement_with_bootstrap_reference_digest(self):
        self.pin["referenceFiles"] = [
            {"path": SAMPLE, "sha256": "0" * 64, "gitBlobSha": "0" * 40, "byteLength": len(RAW)}
        ]
        self.save_lock()
        self.assertTrue(self.do_import().errors)
        self.assertFalse(self.output.exists())

    def test_rebuilt_bundle_reproduces_reviewed_receipt(self):
        self.assertEqual([], self.do_import().errors)
        receipt = (self.output / "import-manifest.json").read_bytes()
        self.pin["corpus"] = {
            "status": "IMPORTED", "receiptSha256": hashlib.sha256(receipt).hexdigest(),
            "bundleSha256": hashlib.sha256(self.bundle.read_bytes()).hexdigest(),
            "fileCount": len(json.loads(receipt)["files"]),
        }
        self.save_lock()
        self.assertNotEqual(self.bundle.read_bytes(), self.alternate.read_bytes())
        self.bundle = self.alternate
        self.output = self.root / "reproduced"
        self.assertEqual([], self.do_import().errors)
        self.assertEqual(receipt, (self.output / "import-manifest.json").read_bytes())

    def test_rejects_stale_upstream_fixture_hash(self):
        self.pin["source"]["commit"] = self.stale_commit
        self.save_lock()
        self.bundle = self.stale
        self.assertTrue(self.do_import().errors)
        self.assertFalse(self.output.exists())

    def test_rejects_directory_link_in_corpus_on_python_311(self):
        self.assertEqual([], self.do_import().errors)
        outside = self.root / "outside"
        outside.mkdir()
        link = self.output / "alias"
        if os.name == "nt":
            import _winapi
            _winapi.CreateJunction(str(outside), str(link))
        else:
            link.symlink_to(outside, target_is_directory=True)
        try:
            # Python 3.11's pathlib has no is_junction method.
            with mock.patch.object(Path, "is_junction", return_value=False, create=True):
                self.assertTrue(self.verify().errors)
        finally:
            if os.name == "nt":
                link.rmdir()
            else:
                link.unlink()
