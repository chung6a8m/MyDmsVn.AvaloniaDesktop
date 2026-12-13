#!/usr/bin/env python3
"""Build and qualify an unsigned, manual-install AD-07A package candidate."""

import argparse
from contextlib import closing
from datetime import datetime, timezone
import gzip
import json
import os
from pathlib import Path, PurePosixPath
import platform
import re
import runpy
import shutil
import sqlite3
import subprocess
import tarfile
import tempfile
import time


ROOT = Path(__file__).resolve().parents[2]
SMOKE = runpy.run_path(str(ROOT / "tools/verify-runtime-smoke.py"))
APP = SMOKE["APP"]
RUNTIMES = SMOKE["RUNTIME_LIBRARIES"]
PROBE_PROJECT = Path(__file__).with_name("StateProbe") / "StateProbe.csproj"
FIXTURE_ORIGIN = "https://package-fixture.example.test"
FIXTURE_DRAFT = {
    "scope": {"origin": FIXTURE_ORIGIN, "profile": "AD-07A fixture", "actorUserId": 11},
    "documentKey": "sample-sales",
    "rawContent": "  Phiếu bán chưa xong…\r\nSố lượng: -1,\t",
    "serverId": "42",
    "serverVersion": "AQAAAAAAAAA=",
}
FIXTURE_PENDING = {
    "origin": FIXTURE_ORIGIN, "protocol": "web5-resolution-v1",
    "deploymentEpoch": "804fd101-8a2c-4c71-b676-550f4afdd970",
    "actorUserId": 11, "operationId": "59e7b7e0-e0ee-443c-8b28-24370201f408",
    "fingerprint": "a" * 64, "kind": "Sales.Create", "method": "POST",
    "routeScope": "/api/v1/sales-receipts", "targetId": None,
}

MEMBERSHIP_PENDING = {**FIXTURE_PENDING, "protocol": "master-write-v1", "kind": "Security.User.SetMembership",
                      "routeScope": "/api/v1/security/mutations", "targetId": 42}
MEMBERSHIP_ROLE_ID = 37
MEMBERSHIP_MODES = {
    "membership-seed": (True, MEMBERSHIP_ROLE_ID),
    "membership-prior-read": (False, None),
    "membership-read": (True, MEMBERSHIP_ROLE_ID),
    "membership-legacy-seed": (False, None),
    "membership-legacy-read": (True, None),
}


def tree_hashes(folder, *, omit_symbols=False):
    return {name: SMOKE["file_hash"](folder / name) for name in SMOKE["package_files"](folder)
            if not omit_symbols or Path(name).suffix.lower() != ".pdb"}


def archive_package(source, archive, hashes):
    def metadata(entry):
        entry = SMOKE["portable_tar_metadata"](entry)
        entry.mtime = 0
        entry.mode = 0o755 if entry.mode & 0o100 else 0o644
        return entry

    with archive.open("xb") as output, gzip.GzipFile(
            filename="", fileobj=output, mode="wb", compresslevel=3, mtime=0) as compressed:
        with tarfile.open(mode="w|", fileobj=compressed) as bundle:
            for name in hashes:
                bundle.add(source / name, arcname=name, recursive=False, filter=metadata)


def install_package(archive, destination, hashes):
    """Install into an isolated, new version folder only after validating the extraction."""
    if destination.exists():
        raise FileExistsError("The version folder already exists")
    with tempfile.TemporaryDirectory(prefix=".extract-", dir=destination.parent) as folder:
        staged = Path(folder) / "app"
        staged.mkdir()
        seen = set()
        with gzip.open(archive, "rb") as compressed:
            with tarfile.open(fileobj=compressed, mode="r|") as bundle:
                for entry in bundle:
                    name = PurePosixPath(entry.name).as_posix()
                    if not entry.isfile() or name != entry.name or name not in hashes or name in seen:
                        raise ValueError("Unexpected archive member")
                    bundle.extract(entry, staged, filter="data")
                    seen.add(name)
            while compressed.read(1024 * 1024):
                pass  # Check the compressed stream footer as well as its members.
        if seen != hashes.keys() or tree_hashes(staged) != hashes:
            raise ValueError("Extracted package differs from the published content")
        staged.rename(destination)


def package_details(package, rid):
    hashes = tree_hashes(package, omit_symbols=True)
    exe = APP + (".exe" if rid == "win-x64" else "")
    required = {exe, f"{APP}.dll", RUNTIMES[rid], "third-party-notices/INDEX.txt",
                "ThirdPartyLicenses/NotoSans-OFL.txt"}
    if not required.issubset(hashes):
        raise ValueError("Package is missing the app, runtime or notices")
    if any(Path(name).suffix.lower() in {".db", ".sqlite", ".sqlite3", ".pfx", ".key"}
           for name in hashes):
        raise ValueError("Unexpected database, key or debug-symbol file in the package")
    deps = json.loads((package / f"{APP}.deps.json").read_bytes())
    target = deps["runtimeTarget"]["name"]
    if target != f".NETCoreApp,Version=v10.0/{rid}":
        raise ValueError("Package runtime target disagrees with the requested RID")
    versions = [key.removeprefix(f"{APP}/") for key in deps["targets"][target] if key.startswith(f"{APP}/")]
    if len(versions) != 1 or not re.fullmatch(r"\d+\.\d+\.\d+(?:-[a-zA-Z0-9.-]+)?", versions[0]):
        raise ValueError("Expected a versioned application in the runtime dependency manifest")
    return versions[0], exe, SMOKE["included_runtime"](package), hashes


def validate_state_receipt(state, mode):
    flags = ("wrongActorDraftAbsent", "wrongProfileDraftAbsent", "sameOriginMasterWriteBlocked")
    fields = {"schemaVersion", "mode", "draft", "pending", "httpRequests", *flags}
    membership = MEMBERSHIP_MODES.get(mode)
    if membership is not None:
        fields.update(("membershipRoleFieldAvailable", "relatedSecurityRoleId"))
    if (not isinstance(state, dict) or state.keys() != fields
            or type(state["schemaVersion"]) is not int or state["schemaVersion"] != 1
            or state["mode"] != mode or type(state["httpRequests"]) is not int or state["httpRequests"] != 0
            or any(state[flag] is not True for flag in flags)):
        raise ValueError("Invalid package state receipt or HTTP request observed")
    expected = MEMBERSHIP_PENDING if membership is not None else FIXTURE_PENDING
    if membership is not None:
        role_field, role_id = membership
        if state["membershipRoleFieldAvailable"] is not role_field or state["relatedSecurityRoleId"] != role_id:
            raise ValueError("The installed version observed incorrect membership role metadata")
    if state["draft"] != FIXTURE_DRAFT or state["pending"] != expected:
        raise ValueError("The installed version observed different draft or pending state")


def build_state_probe(package, work):
    build = work / "probe-build"
    output = work / "probe"
    subprocess.run(
        ["dotnet", "build", str(PROBE_PROJECT), "-c", "Release", "--artifacts-path", str(build),
         "-o", str(output), "--configfile", str(ROOT / "NuGet.config"),
         "-p:RestoreLockedMode=true", f"-p:PackageRoot={package}"],
        cwd=ROOT, check=True, timeout=120,
    )
    return output / "StateProbe.dll"


def launch(installed, work, rid, commit, details, stage, probe, *, mode="read"):
    _, exe, runtime, hashes = details
    receipt = work / f"{stage}.json"
    state_receipt = work / f"{stage}.json.state.json"
    env = {key: value for key, value in os.environ.items() if not key.upper().startswith("DOTNET_ROOT")
           and key.upper() != "DOTNET_STARTUP_HOOKS"}
    env.update(AVALONIA_TELEMETRY_OPTOUT="1", DOTNET_STARTUP_HOOKS=str(probe),
               MYDMSVN_PACKAGE_STATE_PROBE=mode)
    started = time.monotonic()
    result = subprocess.run([str(installed / exe), "--smoke", str(receipt)],
                            cwd=work, env=env, timeout=60,
                            stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)
    if (result.returncode or any(not path.is_file() or not 0 < path.stat().st_size <= 4096
                                 for path in (receipt, state_receipt))):
        raise ValueError(f"Native smoke failed during {stage} (exit {result.returncode})")
    data = json.loads(receipt.read_bytes(), object_pairs_hook=SMOKE["unique_fields"])
    SMOKE["validate"](data, rid, commit, hashes[f"{APP}.dll"], *runtime)
    state = json.loads(state_receipt.read_bytes(), object_pairs_hook=SMOKE["unique_fields"])
    validate_state_receipt(state, mode)
    if tree_hashes(installed) != hashes:
        raise ValueError("Native smoke changed the installed files")
    return {"stage": stage, "seconds": round(time.monotonic() - started, 3), "receipt": data,
            "state": state, "stateReceiptSha256": SMOKE["file_hash"](state_receipt)}


def state_hashes(work):
    root = work / "smoke-data"
    paths = ("drafts/drafts.sqlite3", "pending/pending-operations.sqlite3")
    return {path: SMOKE["file_hash"](root / path) for path in paths}


def layout_identity(layout):
    data = json.loads(layout.read_bytes())
    return data["version"], tuple(data["tabs"]), data["activeTab"]


def write_json(path, contents):
    path.write_text(json.dumps(contents, indent=2) + "\n", encoding="utf-8", newline="\n")


def check_membership_journal(work, role_id):
    path = work / "smoke-data/pending/pending-operations.sqlite3"
    with closing(sqlite3.connect(path.as_uri() + "?mode=ro", uri=True)) as db:
        columns = {row[1] for row in db.execute("PRAGMA table_info(pending_operations)")}
        has_role = "related_security_role_id" in columns
        if db.execute("PRAGMA user_version").fetchone() != (2,) or has_role != (role_id is not None):
            raise ValueError("Unexpected pending journal format or membership column")
        role_column = "related_security_role_id" if has_role else "NULL"
        rows = db.execute(f"SELECT operation_id, {role_column} FROM pending_operations").fetchall()
        if rows != [(MEMBERSHIP_PENDING["operationId"], role_id)]:
            raise ValueError("SQLite did not preserve the exact membership role")


def verify_membership_rollback(package, prior_commit, work, new, candidate, commit, rid, probe):
    details = package_details(package, rid)
    _, _, _, hashes = details
    archive = work / "membership-previous.tar.gz"
    old = work / "versions/membership-previous"
    archive_package(package, archive, hashes)
    install_package(archive, old, hashes)

    def exercise(name, role_id, steps):
        folder = work / name
        folder.mkdir()
        receipts = []
        before = None
        for stage, installed, identity, package_info, mode in steps:
            receipts.append(launch(installed, folder, rid, identity, package_info, stage, probe, mode=mode))
            check_membership_journal(folder, role_id)
            observed = state_hashes(folder)
            if before is None:
                before = observed
            if before != observed:
                raise ValueError("Membership rollback or re-upgrade modified persisted state")
        return {"databaseSha256": before, "launches": receipts}

    expanded = exercise("membership-expanded", MEMBERSHIP_ROLE_ID, [
        ("membership-candidate-seed", new, commit, candidate, "membership-seed"),
        ("membership-previous-reopen", old, prior_commit, details, "membership-prior-read"),
        ("membership-candidate-reopen", new, commit, candidate, "membership-read"),
    ])
    legacy = exercise("membership-legacy", None, [
        ("membership-legacy-seed", old, prior_commit, details, "membership-legacy-seed"),
        ("membership-legacy-candidate-reopen", new, commit, candidate, "membership-legacy-read"),
    ])
    return {"previousCommit": prior_commit, "previousArchiveSha256": SMOKE["file_hash"](archive),
            "expanded": expanded, "legacy": legacy}


def verify_candidate(package, previous, output, rid, commit, previous_commit, *, membership_previous=None):
    candidate = package_details(package, rid)
    baseline = package_details(previous, rid)
    version, _, runtime, hashes = candidate
    prior_version, _, _, prior_hashes = baseline
    if "third-party-notices/INVENTORY.json" not in hashes:
        raise ValueError("The candidate is missing the resolved dependency inventory")
    if version == prior_version:
        raise ValueError(f"Baseline and candidate both report version {version} in their dependency manifests")
    if commit == previous_commit:
        raise ValueError("The baseline and candidate must have separate source identities")
    name = f"{APP}-{version}-{rid}-{commit[:12]}.tar.gz"
    with tempfile.TemporaryDirectory(prefix="mydmsvn-ad07a-") as folder:
        work = Path(folder).resolve()
        if work.is_relative_to(ROOT):
            raise ValueError("Native validation requires a temporary directory outside the checkout")
        temporary_free = shutil.disk_usage(work).free
        # The same hook must load into both runtimes. Compile against the older
        # contract assembly, since an app may bind to a newer assembly version.
        probe = build_state_probe(previous, work)
        archive = work / name
        old_archive = work / "previous.tar.gz"
        archive_package(package, archive, hashes)
        archive_package(previous, old_archive, prior_hashes)
        archive_hash = SMOKE["file_hash"](archive)
        previous_hash = SMOKE["file_hash"](old_archive)
        versions = work / "versions"
        versions.mkdir()
        old = versions / prior_version
        new = versions / version
        install_package(old_archive, old, prior_hashes)
        runs = [launch(old, work, rid, previous_commit, baseline, "previous-install", probe, mode="seed")]
        original_state_hashes = state_hashes(work)

        # The old executable creates the layout. Select a nondefault tab so a reset is detectable.
        layout = work / "smoke-data/settings/workspace-layout.json"
        data = json.loads(layout.read_bytes())
        data["activeTab"] = "settings"
        write_json(layout, data)
        runs.append(launch(old, work, rid, previous_commit, baseline, "previous-layout", probe))
        identity = layout_identity(layout)
        if identity[0] != 1 or identity[2] != "settings":
            raise ValueError("The old binary did not round-trip the nondefault layout")
        layout_hash = SMOKE["file_hash"](layout)

        interrupted = work / "interrupted.tar.gz"
        with archive.open("rb") as stream:
            interrupted.write_bytes(stream.read(64 * 1024))
        try:
            install_package(interrupted, new, hashes)
        except (EOFError, tarfile.ReadError):
            pass
        else:
            raise ValueError("An incomplete archive unexpectedly installed")
        if new.exists() or SMOKE["file_hash"](layout) != layout_hash or state_hashes(work) != original_state_hashes:
            raise ValueError("Interrupted install activated a version or modified user data")
        runs.append(launch(old, work, rid, previous_commit, baseline, "previous-after-interruption", probe))

        install_package(archive, new, hashes)
        runs.append(launch(new, work, rid, commit, candidate, "candidate-upgrade", probe))
        if layout_identity(layout) != identity or state_hashes(work) != original_state_hashes:
            raise ValueError("Upgrade changed the previous layout selection, draft or pending database")
        membership = (verify_membership_rollback(*membership_previous, work, new, candidate, commit, rid, probe)
                      if membership_previous is not None else None)
        # Uninstall only the candidate version folder allocated to this smoke test.
        before_removal = tree_hashes(work / "smoke-data")
        shutil.rmtree(new)
        if new.exists() or tree_hashes(work / "smoke-data") != before_removal:
            raise ValueError("Removing the candidate changed user data")
        runs.append(launch(old, work, rid, previous_commit, baseline, "previous-after-removal", probe))
        if layout_identity(layout) != identity or state_hashes(work) != original_state_hashes:
            raise ValueError("Isolated rollback changed the previous layout selection, draft or pending database")

        lock_files = sorted((ROOT / "src").glob("*/packages.lock.json"))
        backend = json.loads((ROOT / "backend-contract.lock.json").read_bytes())["source"]["commit"]
        sdk = subprocess.check_output(["dotnet", "--version"], cwd=ROOT, text=True).strip()
        report = {
            "schemaVersion": 1,
            "verifiedAtUtc": datetime.now(timezone.utc).isoformat(),
            "scenario": "manual-side-by-side-package-upgrade",
            "outcome": "PASS",
            "signature": "unsigned",
            "version": version,
            "clientCommit": commit,
            "backendContractCommit": backend,
            "rid": rid,
            "os": platform.platform(),
            "architecture": platform.machine(),
            "desktopSession": "X11 via DISPLAY" if rid == "linux-x64" else platform.system(),
            "sdk": sdk,
            "python": platform.python_version(),
            "runtime": {"name": runtime[0], "version": runtime[1]},
            "temporaryFreeBytesBeforePackaging": temporary_free,
            "archive": name,
            "archiveSha256": archive_hash,
            "archiveBytes": archive.stat().st_size,
            "installedBytes": sum((package / path).stat().st_size for path in hashes),
            "lockFilesSha256": {p.relative_to(ROOT).as_posix(): SMOKE["file_hash"](p) for p in lock_files},
            "filesSha256": hashes,
            "previous": {"version": prior_version, "clientCommit": previous_commit,
                         "archiveSha256": previous_hash, "archiveBytes": old_archive.stat().st_size},
            "layout": {"schemaVersion": identity[0], "beforeUpgradeSha256": layout_hash,
                       "preservedThroughUpgradeAndRollback": True},
            "packageStateProbe": {"assemblySha256": SMOKE["file_hash"](probe),
                                  "retainedDatabaseSha256": original_state_hashes},
            "interruption": "truncated archive with separate staging and unchanged previous version",
            "nativeLaunches": runs,
        }
        if membership is not None:
            report["membershipRollback"] = membership
        output.parent.mkdir(parents=True, exist_ok=True)
        with tempfile.TemporaryDirectory(prefix=".candidate-", dir=output.parent) as folder:
            staged = Path(folder) / "result"
            staged.mkdir()
            shutil.copyfile(archive, staged / name)
            if SMOKE["file_hash"](staged / name) != archive_hash:
                raise ValueError("The final archive copy failed checksum validation")
            (staged / f"{name}.sha256").write_text(f"{archive_hash}  {name}\n", encoding="ascii", newline="\n")
            write_json(staged / "candidate.json", report)
            receipts = staged / "receipts"
            receipts.mkdir()
            for run in runs:
                for suffix in (".json", ".json.state.json"):
                    receipt = run["stage"] + suffix
                    shutil.copyfile(work / receipt, receipts / receipt)
            if membership is not None:
                for kind in ("expanded", "legacy"):
                    for run in membership[kind]["launches"]:
                        for suffix in (".json", ".json.state.json"):
                            receipt = run["stage"] + suffix
                            shutil.copyfile(work / f"membership-{kind}" / receipt, receipts / receipt)
            staged.rename(output)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--package", required=True, type=Path)
    parser.add_argument("--previous-package", required=True, type=Path)
    parser.add_argument("--output", required=True, type=Path, help="new directory for verified output")
    parser.add_argument("--rid", required=True, choices=RUNTIMES)
    parser.add_argument("--commit", required=True)
    parser.add_argument("--previous-commit", required=True)
    parser.add_argument("--membership-previous-package", type=Path)
    parser.add_argument("--membership-previous-commit")
    args = parser.parse_args()
    package, previous, output = map(Path.resolve, (args.package, args.previous_package, args.output))
    if package == previous or output.is_relative_to(package) or output.is_relative_to(previous) or output.exists():
        parser.error("Use separate publish directories and a fresh output directory")
    if not all(re.fullmatch(r"[a-f0-9]{40}", c) for c in (args.commit, args.previous_commit)):
        parser.error("Provide full lower-case Git SHAs")
    membership_previous = None
    if (args.membership_previous_package is None) != (args.membership_previous_commit is None):
        parser.error("Provide both the membership rollback package and its exact commit")
    if args.membership_previous_package is not None:
        member_package = args.membership_previous_package.resolve()
        member_commit = args.membership_previous_commit
        if (member_package in (package, previous) or output.is_relative_to(member_package)
                or not re.fullmatch(r"[a-f0-9]{40}", member_commit) or member_commit == args.commit):
            parser.error("Provide a separate membership rollback package and full prior commit")
        membership_previous = member_package, member_commit
    if args.rid == "linux-x64" and not os.environ.get("DISPLAY"):
        parser.error("Run with an active X11 display or xvfb-run")
    source = subprocess.check_output(["git", "rev-parse", "HEAD"], cwd=ROOT, text=True).strip()
    dirty = subprocess.check_output(["git", "status", "--porcelain"], cwd=ROOT, text=True)
    if source != args.commit or dirty:
        parser.error("Candidate verification requires a clean checkout at the source SHA")
    try:
        verify_candidate(package, previous, output, args.rid, args.commit, args.previous_commit,
                         membership_previous=membership_previous)
    except (OSError, EOFError, ValueError, KeyError, tarfile.TarError, subprocess.SubprocessError) as error:
        parser.exit(2, f"Candidate verification failed: {error}\n")
    print(f"PASS {args.rid}: {output / 'candidate.json'}")


if __name__ == "__main__":
    main()
