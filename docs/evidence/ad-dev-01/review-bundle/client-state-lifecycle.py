"""Local evidence helper for two FDD Client smokes around owned Host Stop/Resume."""
import hashlib
import json
import os
from pathlib import Path
import re
import runpy
import shutil
import subprocess
import sys
import uuid

root = Path.cwd()
work, publication, package, stage = (Path(sys.argv[1]).resolve(), Path(sys.argv[2]).resolve(),
                                    Path(sys.argv[3]).resolve(), sys.argv[4])
read_json = lambda path: json.loads(path.read_bytes())

fixture = read_json(publication / "fixture.json")
origin = fixture["httpsOrigin"]
if not re.fullmatch(r"https://localhost:[1-9][0-9]{0,4}", origin):
    raise ValueError("Expected owned localhost fixture")
epoch = str(uuid.UUID(fixture["sql"]["epoch"]))
project = work / "probe-source"
hook = project / "StartupHook.cs"

if stage == "before":
    shutil.copytree(root / "build/packaging/StateProbe", project, ignore=shutil.ignore_patterns("bin", "obj"))
    source = hook.read_text(encoding="utf-8-sig")
    source = source.replace('"https://package-fixture.example.test"', json.dumps(origin))
    source = source.replace('"804fd101-8a2c-4c71-b676-550f4afdd970"', json.dumps(epoch))
    hook.write_text(source, encoding="utf-8-sig", newline="\r\n")
    subprocess.run(["dotnet", "build", str(project / "StateProbe.csproj"), "-c", "Release",
                    "--artifacts-path", str(work / "probe-build"), "-o", str(work / "probe"),
                    "--configfile", str(root / "NuGet.config"), "-p:RestoreLockedMode=true",
                    f"-p:PackageRoot={package}"], check=True, timeout=120)
    mode = "seed"
elif stage == "after":
    mode = "read"
else:
    raise ValueError("Unexpected Client state stage")

probe = work / "probe/StateProbe.dll"
receipt = work / f"{stage}.json"
env = {key: value for key, value in os.environ.items() if not key.upper().startswith("DOTNET_ROOT")
       and key.upper() != "DOTNET_STARTUP_HOOKS"}
env.update(DOTNET_STARTUP_HOOKS=str(probe), MYDMSVN_PACKAGE_STATE_PROBE=mode, AVALONIA_TELEMETRY_OPTOUT="1")
subprocess.run([str(package / "MyDmsVn.AvaloniaDesktop.exe"), "--smoke", str(receipt)],
               cwd=work, env=env, check=True, timeout=60)
sys.path.insert(0, str(root / "tools"))
smoke = runpy.run_path(str(root / "tools/verify-runtime-smoke.py"))
package_receipt = read_json(package.parent / "laptop-verification.json")
if package_receipt["status"] != "PASS":
    raise ValueError("FDD Client publication receipt did not pass")
expected_files = {item["path"]: item["sha256"] for item in package_receipt["publication"]["files"]}
if {item: smoke["file_hash"](package / item) for item in smoke["package_files"](package)} != expected_files:
    raise ValueError("Client publication changed")
smoke["validate"](read_json(receipt), "win-x64", package_receipt["clientSource"]["sha"],
                  expected_files["MyDmsVn.AvaloniaDesktop.dll"], *smoke["shared_runtime"](package, "win-x64"),
                  deployment_mode="framework-dependent")
state_receipt = receipt.with_suffix(".json.state.json")
state = read_json(state_receipt)
if (state["mode"] != mode or state["draft"]["scope"]["origin"] != origin or
        state["pending"]["origin"] != origin or state["pending"]["deploymentEpoch"] != epoch or
        state["httpRequests"] != 0 or not state["sameOriginMasterWriteBlocked"] or
        not state["wrongActorDraftAbsent"] or not state["wrongProfileDraftAbsent"]):
    raise ValueError("Client state or routing boundary mismatch")
db_root = work / "smoke-data"
hashes = {file: smoke["file_hash"](db_root / file) for file in
          ("drafts/drafts.sqlite3", "pending/pending-operations.sqlite3")}
summary = {
    "status": "PASS", "stage": stage, "sqliteSha256": hashes,
    "clientSmokeSha256": smoke["file_hash"](receipt), "stateReceiptSha256": smoke["file_hash"](state_receipt),
    "hookSourceSha256": smoke["file_hash"](hook), "hookAssemblySha256": smoke["file_hash"](probe),
    "clientSourceSha": package_receipt["clientSource"]["sha"], "httpRequests": state["httpRequests"],
}
if stage == "after":
    old = read_json(work / "before.json.state.json")
    original = read_json(work / "before-evidence.json")
    if (old | {"mode": mode}) != state or original["sqliteSha256"] != hashes:
        raise ValueError("Client draft or pending state changed between seed and read")
(work / f"{stage}-evidence.json").write_text(json.dumps(summary, indent=2) + "\n", encoding="utf-8")
