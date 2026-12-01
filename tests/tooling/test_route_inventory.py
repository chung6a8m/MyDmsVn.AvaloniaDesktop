import json
import subprocess
import sys
import tempfile
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
TOOL = ROOT / "tools/verify-route-inventory.py"


class RouteInventoryTests(unittest.TestCase):
    def compare(self, pairs, paths, count, raw=False):
        with tempfile.TemporaryDirectory() as directory:
            source = Path(directory) / "Native.cs"
            source.write_text("\n".join(
                f'new("{method}", "{path}", "C", "A", 0, "N", "A", false),'
                for method, path in pairs), encoding="utf-8")
            spec = Path(directory) / "openapi.json"
            spec.write_text(paths if raw else json.dumps({"openapi": "3.1.0", "paths": paths}),
                            encoding="utf-8")
            return subprocess.run([sys.executable, TOOL, "--source", source, "--openapi", spec,
                                   "--expected-count", str(count)], capture_output=True, text=True)

    def test_counts_method_path_pairs_not_paths(self):
        result = self.compare([("GET", "/a"), ("POST", "/a")], {"/a": {"get": {}, "post": {}}}, 2)
        self.assertEqual(result.returncode, 0, result.stderr)

    def test_normalizes_int_constraint_only(self):
        for constraint, expected in [("int", 0), ("long", 2)]:
            with self.subTest(constraint=constraint):
                result = self.compare([("GET", "/a/{id:" + constraint + "}")], {"/a/{id}": {"get": {}}}, 1)
                self.assertEqual(result.returncode, expected, result.stderr)

    def test_missing_or_duplicate_pair_fails(self):
        for pairs in [[("GET", "/a")], [("GET", "/a"), ("GET", "/a")]]:
            result = self.compare(pairs, {"/b": {"get": {}}}, 1)
            self.assertEqual(result.returncode, 2)
            self.assertIn("missing", result.stdout)
        duplicate = '{"openapi":"3.1.0","paths":{"/a":{"get":{},"get":{}}}}'
        self.assertEqual(self.compare([("GET", "/a")], duplicate, 1, raw=True).returncode, 2)

    def test_excludes_openapi_metadata_keys(self):
        result = self.compare([("GET", "/a")], {"/a": {"get": {}, "summary": "a", "parameters": []}}, 1)
        self.assertEqual(result.returncode, 0, result.stderr)
