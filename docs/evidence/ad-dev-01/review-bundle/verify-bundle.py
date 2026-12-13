"""Verify the exported AD-DEV-01 review bundle without a laptop or SQL connection."""

import hashlib
import json
from pathlib import Path

ROOT = Path(__file__).resolve().parent


def read(name):
    return json.loads((ROOT / name).read_bytes())


def require(condition, description):
    if not condition:
        raise ValueError(description)


index = read("manifest.json")
original = index["originalSha256"]
expected_files = {
    "router-commands.json", "provider-receipts.json", "host-lifecycle.json", "client-state.json",
    "verify-stop-resume.ps1", "client-state-lifecycle.py", "verify-retained-oracle.ps1", "verify-bundle.py",
}
require(set(index["files"]) == expected_files, "Bundle inventory mismatch")
original_helpers = {"verify-stop-resume.ps1", "client-state-lifecycle.py", "verify-retained-oracle.ps1"}
require({name for name, entry in index["files"].items() if "originalCrlf" in entry} == original_helpers,
        "Original helper mapping inventory mismatch")
for name, entry in index["files"].items():
    raw = (ROOT / name).read_bytes()
    if entry["hashFormat"] == "LF":
        raw = raw.replace(b"\r\n", b"\n")
    require(hashlib.sha256(raw).hexdigest() == entry["sha256"], f"Bundle digest mismatch: {name}")
    if name in original_helpers:
        mode = entry["originalCrlf"]
        require(entry["hashFormat"] == "LF" and b"\r" not in raw and raw.endswith(b"\n")
                and mode in {"all-lines", "last-line"}, f"Invalid original helper mapping: {name}")
        restored = raw.replace(b"\n", b"\r\n") if mode == "all-lines" else raw[:-1] + b"\r\n"
        require(hashlib.sha256(restored).hexdigest() == original["ad-dev01-backend-pin-parity/" + name],
                f"Reconstructed original helper digest mismatch: {name}")

published = read("../native-audit-verification.json")
live = "ad-dev01-native-audit-live-r2/"
stop_resume = "ad-dev01-native-audit-stop-resume/"
require(index["clientSource"] == published["clientSource"]
        and index["backendSource"] == published["backendSource"]
        and index["backendTools"] == published["backendTools"], "Tested source binding mismatch")
require(original[live + "laptop-verification.json"] == published["sidecarsSha256"]["live"]
        and original[stop_resume + "laptop-verification.json"] == published["sidecarsSha256"]["stopResume"]
        and original[live + "live/laptop-verification.json"] == published["liveSql"]["providerSmokeSha256"]
        and original[live + "live/publication/fixture.json"] == published["liveSql"]["fixtureReceiptSha256"]
        and original[live + "live/publication/publication.json"] == published["hostPublication"]["receiptSha256"],
        "Original receipt digests do not match the laptop record")
for name, checksum in published["localLifecycleHelperSha256"].items():
    require(original["ad-dev01-backend-pin-parity/" + name] == checksum,
            f"Original lifecycle helper digest mismatch: {name}")

router = read("router-commands.json")
for trace in router.values():
    require(trace["status"] == "PASS" and trace["clientSource"] == index["clientSource"]
            and all(command["exitCode"] == 0 for command in trace["commands"]), "Router status or exit code mismatch")
provider = read("provider-receipts.json")
host = provider["hostPublication"]
require((host["profile"], host["configuration"], host["rid"], host["selfContained"], host["projectGuard"]) ==
        ("LaptopWinX64", "Release", "win-x64", False, True), "Host publication profile mismatch")
scenario = provider["scenarios"]
require((scenario["passed"], scenario["failed"], scenario["notRun"]) == (12, 0, 0)
        and scenario["scenarios"] == [{"name": name, "status": "PASS"} for name in published["liveSql"]["scenarios"]],
        "Provider scenario counts or outcomes mismatch")
oracle = provider["postRunOracle"]
require(oracle["originalFixtureSha256"] == published["liveSql"]["fixtureReceiptSha256"]
        and oracle["publicationSha256"] == published["hostPublication"]["receiptSha256"]
        and oracle["toolsSha"] == index["backendTools"]["sha"]
        and (oracle["schemaTarget"], oracle["role"], oracle["selectedSaleCount"], oracle["exitCode"],
             oracle["observation"]) == (13, "SELECT-only", 1, 0, {"status": "OBSERVED", "matchingRows": 1}), "Post-run Oracle result mismatch")

host_runs = read("host-lifecycle.json")
lifecycle = host_runs["lifecycle"]
fixture = provider["fixture"]
launches = host_runs["providerLaunches"] + host_runs["lifecycleLaunches"]
require(lifecycle == published["stopResume"] and lifecycle["status"] == "PASS"
        and all(lifecycle[key] for key in ("sameDb", "sameEpoch", "sameOrigin", "finalHostStopped",
                                          "sameSqlServiceProcess")), "Stop/Resume observations mismatch")
require(len(host_runs["providerLaunches"]) == len(host_runs["lifecycleLaunches"]) == 2
        and {r["rawReceiptSha256"] for r in host_runs["lifecycleLaunches"]} == set(lifecycle["launchReceiptsSha256"]),
        "Readiness receipt count or bindings mismatch")
for ready in launches:
    require((ready["status"], ready["audit"], ready["hostProcess"]) == ("READY", "WindowsProtected", "created")
            and ready["fixtureSha256"] == published["liveSql"]["fixtureReceiptSha256"]
            and ready["publicationSha256"] == fixture["publicationSha256"]
            and (ready["fixture"], ready["origin"]) == (fixture["fixture"], fixture["origin"])
            and all(ready["sql"][key] == fixture["sql"][key] for key in ("db", "dbCreated", "epoch", "fixture")),
            "Host readiness identity mismatch")
require(len({r["process"] for r in host_runs["lifecycleLaunches"]}) == 2, "Expected two owned Host launches")

state = read("client-state.json")
before, after = (state[name]["state"] for name in ("before", "after"))
require(before["mode"] == "seed" and after["mode"] == "read"
        and (before | {"mode": "read"}) == after, "Client scoped state changed")
require(before["draft"]["scope"]["origin"] == before["pending"]["origin"] == fixture["origin"]
        and before["pending"]["epoch"] == fixture["sql"]["epoch"] and before["httpRequests"] == 0
        and all(before[key] for key in ("wrongActorDraftAbsent", "wrongProfileDraftAbsent",
                                       "sameOriginMasterWriteBlocked")), "Client scope or fence mismatch")
for name in ("before", "after"):
    evidence = state[name]["stateEvidence"]
    require(evidence == lifecycle[name + "Client"] and evidence["status"] == "PASS"
            and evidence["stateReceiptSha256"] == original[stop_resume + f"{name}.json.state.json"]
            and evidence["clientSmokeSha256"] == original[stop_resume + f"{name}.json"]
            and state[name]["smoke"]["clientCommit"] == index["clientSource"]["sha"],
            "Client receipt digest or source mismatch")
require(lifecycle["beforeClient"]["sqliteSha256"] == lifecycle["afterClient"]["sqliteSha256"],
        "The draft or pending SQLite digest changed")
print("PASS review bundle manifest, three original helper digests, 12 provider scenarios, read-only Oracle, four Host launches, Client scope and SQLite hashes.")
