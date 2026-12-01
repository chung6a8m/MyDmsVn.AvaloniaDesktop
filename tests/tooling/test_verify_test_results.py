import subprocess
import sys
import tempfile
import unittest
from pathlib import Path

TOOL = Path(__file__).resolve().parents[2] / "tools/verify-test-results.py"


class ResultTests(unittest.TestCase):
    def check(self, xml):
        with tempfile.TemporaryDirectory() as tmp:
            path = Path(tmp) / "test.xml"
            if xml is not None:
                path.write_text(xml, encoding="utf-8")
            return subprocess.run([sys.executable, TOOL, path, "--require-nonzero", "--allow-skipped", "0"],
                                  text=True, capture_output=True)

    def report(self, result="Pass", errors=0):
        return (f'<assemblies><assembly total="1" passed="{int(result == "Pass")}" '
                f'failed="{int(result == "Fail")}" skipped="{int(result == "Skip")}" errors="{errors}">'
                f'<collection><test result="{result}" /></collection></assembly></assemblies>')

    def test_zero_or_missing_results_fail(self):
        for xml in (None, "<assemblies/>", '<assemblies><assembly total="0" passed="0" failed="0" '
                    'skipped="0" errors="0"/></assemblies>', self.report().replace('total="1"', 'total="3"')):
            self.assertNotEqual(self.check(xml).returncode, 0)

    def test_failed_or_skipped_results_fail(self):
        for xml in (self.report("Fail"), self.report("Skip"), self.report(errors=1)):
            self.assertNotEqual(self.check(xml).returncode, 0)

    def test_native_xunit_report_passes(self):
        result = self.check(self.report())
        self.assertEqual(result.returncode, 0, result.stderr)
