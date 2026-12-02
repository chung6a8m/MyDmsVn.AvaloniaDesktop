"""Validate the evidence admitted from the AD-01A smoke process."""

import importlib.util
import json
from pathlib import Path
import tempfile
import unittest


SOURCE = Path(__file__).resolve().parents[2] / "tools" / "verify-runtime-smoke.py"
SPEC = importlib.util.spec_from_file_location("runtime_smoke", SOURCE)


class RuntimeSmokeTests(unittest.TestCase):
    def setUp(self):
        self.smoke = importlib.util.module_from_spec(SPEC)
        SPEC.loader.exec_module(self.smoke)
        self.receipt = {
            "schemaVersion": 1,
            "opened": True,
            "closed": True,
            "cancelled": True,
            "exitCode": 0,
            "clientCommit": "a" * 40,
            "clientSha256": "b" * 64,
            "rid": "win-x64",
            "framework": ".NET 10.0.15",
        }

    def test_accepts_only_matching_launched_client_and_runtime(self):
        self.smoke.validate(self.receipt, "win-x64", "a" * 40, "b" * 64, "Microsoft.NETCore.App", "10.0.15")
        for field, value in (
            ("opened", 1),
            ("closed", False),
            ("cancelled", False),
            ("exitCode", False),
            ("clientCommit", "c" * 40),
            ("clientSha256", "e" * 64),
            ("rid", "linux-x64"),
            ("framework", ".NET 10.0.14"),
        ):
            with self.subTest(field=field), self.assertRaises(ValueError):
                self.smoke.validate(
                    {**self.receipt, field: value}, "win-x64", "a" * 40, "b" * 64,
                    "Microsoft.NETCore.App", "10.0.15"
                )

    def test_rejects_arbitrary_fields_before_copying_raw_receipt(self):
        with self.assertRaises(ValueError):
            self.smoke.validate(
                {**self.receipt, "error": "arbitrary process data"}, "win-x64",
                "a" * 40, "b" * 64, "Microsoft.NETCore.App", "10.0.15"
            )

    def test_requires_included_runtime_for_self_contained_smoke(self):
        with tempfile.TemporaryDirectory() as work:
            package = Path(work)
            path = package / "MyDmsVn.AvaloniaDesktop.runtimeconfig.json"
            path.write_text(json.dumps({"runtimeOptions": {"framework": {
                "name": "Microsoft.NETCore.App", "version": "10.0.15"
            }}}), encoding="utf-8")
            with self.assertRaises(ValueError):
                self.smoke.included_runtime(package)
            path.write_text(json.dumps({"runtimeOptions": {"includedFrameworks": [{
                "name": "Microsoft.NETCore.App", "version": "10.0.15"
            }]}}), encoding="utf-8")
            self.assertEqual(("Microsoft.NETCore.App", "10.0.15"), self.smoke.included_runtime(package))
