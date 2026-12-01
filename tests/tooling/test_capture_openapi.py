import hashlib
import io
import json
import runpy
import sys
import tempfile
import unittest
from pathlib import Path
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
        raw = b'{"openapi":"3.1.0","paths":{"/a":{"get":{}}}}\r\n'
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
