"""Launch the published spike from outside its installation and check its UI receipt."""
import json
import os
from pathlib import Path
import subprocess
import sys
import tempfile


def main():
    artifacts = Path("artifacts/ad-00b").resolve()
    package = artifacts / "package"
    executable = package / ("GridLookupDock.Spike.exe" if os.name == "nt" else "GridLookupDock.Spike")
    report = artifacts / "evidence/native-launch.json"
    report.parent.mkdir(parents=True, exist_ok=True)
    report.unlink(missing_ok=True)
    with tempfile.TemporaryDirectory() as work:
        subprocess.run([executable, "--native-probe", report], cwd=work, timeout=90, check=True)
    result = json.loads(report.read_bytes())
    print(json.dumps(result, ensure_ascii=True, indent=2))
    expected_rid = os.environ.get("RID")
    if expected_rid and result["runtimeIdentifier"] != expected_rid:
        sys.exit(f"Expected {expected_rid}, launched {result['runtimeIdentifier']}")
    if result["totalRows"] != 10000 or result["totalColumns"] != 40 or not 0 < result["realizedRows"] < 10000:
        sys.exit("Native window did not realize the expected Sales document")


if __name__ == "__main__":
    main()
