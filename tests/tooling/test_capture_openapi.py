import hashlib
import io
import json
import runpy
import subprocess
import sys
import tempfile
import unittest
from pathlib import Path
from shutil import copytree
from unittest.mock import Mock, patch

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / "tools"))
capture = runpy.run_path(str(ROOT / "tools/capture-openapi.py"))


class CaptureTests(unittest.TestCase):
    def setUp(self):
        tmp = tempfile.TemporaryDirectory()
        self.addCleanup(tmp.cleanup)
        self.output = Path(tmp.name) / "output"
        self.evidence = Path(tmp.name) / "build.json"
        self.origin = "https://localhost:7243"
        self.build = {"origin": self.origin, "environment": "Development", "syntheticData": True,
                      "backendCommit": json.loads((ROOT / "backend-contract.lock.json").read_bytes())["source"]["commit"],
                      "artifactSha256": "c" * 64, "flags": {"desktopApiEnabled": True}}

    def capture(self, origin=None):
        self.evidence.write_text(json.dumps(self.build), encoding="utf-8")
        return capture["capture_openapi"](origin or self.origin, self.output, self.evidence)

    @patch("urllib.request.build_opener")
    def test_only_publishes_valid_document_and_allowlisted_evidence(self, build_opener):
        raw = b'{\r\n"openapi":"3.1.0","paths":{"/a":{"get":{}}}}'
        response = io.BytesIO(raw)
        response.status = 200
        build_opener.return_value.open.return_value = response
        self.build["extraPrivateConfiguration"] = "omit-this-value"
        self.capture()
        request = build_opener.return_value.open.call_args.args[0]
        self.assertEqual(request.full_url, self.origin + "/openapi/v1-native.json")
        self.assertEqual(request.get_method(), "GET")
        receipt = (self.output / "capture-manifest.json").read_bytes()
        self.assertNotIn(b"omit-this-value", receipt)
        self.assertEqual(json.loads(receipt)["sha256"], hashlib.sha256(raw).hexdigest())
        self.assertEqual((self.output / "v1-native.json").read_bytes(), raw)

    def test_git_checkout_preserves_raw_capture(self):
        path = Path("contracts/captures/openapi/v1-native.json")
        repo = self.evidence.parent
        (repo / ".gitattributes").write_bytes((ROOT / ".gitattributes").read_bytes())
        (repo / path).parent.mkdir(parents=True)
        raw = b'{\r\n"openapi":"3.1.0","paths":{"/test":{"get":{}}}}'
        (repo / path).write_bytes(raw)
        def git(*args):
            return subprocess.check_output(["git", "-C", str(repo), *args])
        git("init", "--quiet")
        git("add", "--", path.as_posix())
        self.assertEqual(git("cat-file", "blob", ":" + path.as_posix()), raw)
        (repo / path).unlink()
        git("checkout-index", "--", path.as_posix())
        self.assertEqual((repo / path).read_bytes(), raw)

    @patch("urllib.request.build_opener")
    def test_captured_gate_requires_complete_valid_receipt(self, build_opener):
        root = self.evidence.parent
        self.output = root / "contracts/captures/openapi"
        response = io.BytesIO(b'{"openapi":"3.1.0","paths":{"/a":{"get":{}}}}')
        response.status = 200
        build_opener.return_value.open.return_value = response
        good = self.capture()
        lock = json.loads((ROOT / "backend-contract.lock.json").read_bytes())
        corpus = root / lock["corpus"]["receiptPath"]
        corpus.parent.mkdir(parents=True)
        corpus.write_bytes((ROOT / lock["corpus"]["receiptPath"]).read_bytes())
        copytree(ROOT / "tools/live-openapi", root / "tools/live-openapi")
        probe = json.loads((ROOT / "contracts/captures/openapi/build-provenance.json").read_bytes())
        probe.update(developmentUrl=good["url"], capturedAt=good["capturedAt"],
                     backendAssemblySha256=good["artifactSha256"], responseSha256=good["sha256"])
        provenance = json.dumps(probe).encode("utf-8")
        (self.output / "build-provenance.json").write_bytes(provenance)
        lock["openApi"]["buildProvenanceSha256"] = hashlib.sha256(provenance).hexdigest()
        source = root / "Native.cs"
        source.write_text('new("GET", "/a", "C", "A", 0, "N", "A", false),', encoding="utf-8")
        for field, value in [(None, None), ("artifactSha256", None), ("capturedAt", None),
                             ("capturedAt", "2026-12-01T00:00:00"), ("flags", {}),
                             ("url", "http://example.test/openapi/v1-native.json"), ("url", None)]:
            with self.subTest(field=field, value=value):
                manifest = good.copy()
                if field is not None:
                    manifest[field] = value
                if field == "url" and value is None:
                    del manifest[field]
                lock["openApi"].update(status="CAPTURED", capturedAt=manifest["capturedAt"],
                                       backendArtifact=manifest["artifactSha256"], sha256=manifest["sha256"],
                                       localPath="contracts/captures/openapi/v1-native.json")
                manifest_bytes = json.dumps(manifest).encode("utf-8")
                lock["openApi"]["captureManifestSha256"] = hashlib.sha256(manifest_bytes).hexdigest()
                self.evidence.write_text(json.dumps(lock), encoding="utf-8")
                (self.output / "capture-manifest.json").write_bytes(manifest_bytes)
                status = subprocess.run([sys.executable, ROOT / "tools/verify-route-inventory.py", "--source",
                                         source, "--expected-count", "1", "--lock", self.evidence],
                                        capture_output=True, text=True)
                self.assertEqual(status.returncode, 0 if field is None else 2, status.stderr)
                if field is None:
                    candidate = root / "candidate.json"
                    candidate.write_text('{"openapi":"3.1.0","paths":{"/wrong":{"get":{}}}}', encoding="utf-8")
                    conflict = subprocess.run([sys.executable, ROOT / "tools/verify-route-inventory.py",
                                               "--source", source, "--expected-count", "1",
                                               "--openapi", candidate, "--lock", self.evidence],
                                              capture_output=True, text=True)
                    self.assertEqual(conflict.returncode, 2, conflict.stdout)
                    self.assertIn("not allowed with argument", conflict.stderr)

    def test_locked_probe_requires_matching_raw_bytes_and_production_denial(self):
        root = self.evidence.parent
        lock = json.loads((ROOT / "backend-contract.lock.json").read_bytes())
        capture_dir = root / "contracts/captures/openapi"
        copytree(ROOT / "contracts/captures/openapi", capture_dir)
        corpus = root / lock["corpus"]["receiptPath"]
        corpus.parent.mkdir(parents=True)
        corpus.write_bytes((ROOT / lock["corpus"]["receiptPath"]).read_bytes())
        copytree(ROOT / "tools/live-openapi", root / "tools/live-openapi")
        source = ROOT / "contracts/backend" / lock["routeInventory"]["sourcePath"]
        command = [sys.executable, ROOT / "tools/verify-route-inventory.py", "--source", source,
                   "--expected-count", "57", "--lock", self.evidence]

        def check(code, diagnostic=""):
            self.evidence.write_text(json.dumps(lock), encoding="utf-8")
            result = subprocess.run(command, capture_output=True, text=True)
            self.assertEqual(result.returncode, code, result.stderr)
            self.assertIn(diagnostic, result.stderr)

        check(0)
        manifest = capture_dir / "capture-manifest.json"
        manifest_bytes = manifest.read_bytes()
        changed = json.loads(manifest_bytes)
        changed["flags"]["desktopApiEnabled"] = not changed["flags"]["desktopApiEnabled"]
        manifest.write_text(json.dumps(changed), encoding="utf-8")
        check(2, "manifest digest differs")
        manifest.write_bytes(manifest_bytes)

        response = capture_dir / "v1-native.json"
        raw = response.read_bytes()
        response.write_bytes(raw + b" ")
        check(2, "locked build identity/digest")
        response.write_bytes(raw)

        provenance = capture_dir / "build-provenance.json"
        probe_bytes = provenance.read_bytes()
        provenance.unlink()
        digest = lock["openApi"].pop("buildProvenanceSha256")
        check(2, "build-provenance.json")
        lock["openApi"]["buildProvenanceSha256"] = digest
        probe = json.loads(probe_bytes)
        probe["productionStatus"] = 200
        provenance.write_text(json.dumps(probe), encoding="utf-8")
        check(2, "provenance digest differs")
        lock["openApi"]["buildProvenanceSha256"] = hashlib.sha256(provenance.read_bytes()).hexdigest()
        check(2, "provenance differs from the captured response")

    @patch("urllib.request.build_opener")
    def test_rejects_unsafe_origin_or_unattributed_build_before_network(self, build_opener):
        for origin in ["http://localhost", "https://user:pw@localhost", self.origin + "/path",
                       self.origin + "?token=private", "https://other.example"]:
            with self.assertRaises(ValueError):
                self.capture(origin)
        for key, wrong in [("environment", "Production"), ("syntheticData", False),
                           ("backendCommit", "0" * 40), ("artifactSha256", None),
                           ("flags", {"password": "private"})]:
            with patch.dict(self.build, {key: wrong}), self.assertRaises(ValueError):
                self.capture()
        build_opener.assert_not_called()
        self.assertFalse(self.output.exists())

    def test_redirect_cannot_send_request_to_another_origin(self):
        handler = capture["RejectRedirect"]()
        with self.assertRaises(ValueError):
            handler.redirect_request(Mock(), None, 302, "Found", {}, "https://other.example/")
