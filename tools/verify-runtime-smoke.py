#!/usr/bin/env python3
"""Archive and open one self-contained AD-01A build from a temporary directory."""

import argparse
import hashlib
import json
import os
from pathlib import Path
import platform
import re
import shutil
import stat
import subprocess
import tarfile
import tempfile
import time


ROOT = Path(__file__).resolve().parents[1]
APP = "MyDmsVn.AvaloniaDesktop"
RUNTIME_LIBRARIES = {
    "win-x64": "coreclr.dll",
    "linux-x64": "libcoreclr.so",
    "osx-arm64": "libcoreclr.dylib",
}
RUNTIME_NAME = "Microsoft.NETCore.App"


def file_hash(path):
    with path.open("rb") as stream:
        return hashlib.file_digest(stream, "sha256").hexdigest()


def included_runtime(package):
    config = json.loads((package / f"{APP}.runtimeconfig.json").read_bytes())
    options = config.get("runtimeOptions", {})
    frameworks = options.get("includedFrameworks", [])
    runtime = [entry.get("version") for entry in frameworks if entry.get("name") == RUNTIME_NAME]
    if ("framework" in options or "frameworks" in options or len(runtime) != 1
            or not isinstance(runtime[0], str) or not re.fullmatch(r"10\.0\.\d+", runtime[0])):
        raise ValueError("Expected a self-contained .NET 10 build")
    return RUNTIME_NAME, runtime[0]


def validate(receipt, rid, commit, digest, runtime_name, version):
    if runtime_name != RUNTIME_NAME:
        raise ValueError("Unsupported included runtime")
    expected = {
        "schemaVersion": 1,
        "opened": True,
        "closed": True,
        "cancelled": True,
        "exitCode": 0,
        "clientCommit": commit,
        "clientSha256": digest,
        "rid": rid,
        "framework": f".NET {version}",
    }
    if not isinstance(receipt, dict) or receipt.keys() != expected.keys():
        raise ValueError("Unexpected native smoke receipt fields")
    for name, value in expected.items():
        if type(receipt[name]) is not type(value) or receipt[name] != value:
            raise ValueError(f"Unexpected native smoke receipt field: {name}")


def unique_fields(pairs):
    data = {}
    for key, value in pairs:
        if key in data:
            raise ValueError("Duplicate native smoke receipt field")
        data[key] = value
    return data


def package_files(package):
    for path in sorted(package.rglob("*")):
        info = path.lstat()
        if (not (stat.S_ISDIR(info.st_mode) or stat.S_ISREG(info.st_mode))
                or getattr(info, "st_file_attributes", 0) & stat.FILE_ATTRIBUTE_REPARSE_POINT):
            raise ValueError("Publish output contains a link or unsupported file")
        if stat.S_ISREG(info.st_mode):
            yield path.relative_to(package).as_posix()


def portable_tar_metadata(entry):
    entry.uid = entry.gid = 0
    entry.uname = entry.gname = ""
    return entry


def run_smoke(package, archive, report, rid, commit):
    source_files = list(package_files(package))
    exe = APP + (".exe" if rid == "win-x64" else "")
    required = {exe, f"{APP}.dll", RUNTIME_LIBRARIES[rid]}
    if not required.issubset(source_files):
        raise ValueError("Publish output is missing the executable, client DLL or native runtime")
    runtime = included_runtime(package)
    with tempfile.TemporaryDirectory(prefix="mydmsvn-ad01a-") as folder:
        work = Path(folder).resolve()
        if work.is_relative_to(ROOT):
            raise ValueError("The smoke working directory must be outside the checkout")
        staged = work / "app"
        shutil.copytree(package, staged)
        hashes = {name: file_hash(staged / name) for name in source_files}
        with tarfile.open(archive, "w:gz", compresslevel=3) as bundle:
            bundle.add(staged, arcname=".", recursive=True, filter=portable_tar_metadata)

        receipt = work / "receipt.json"
        # The app derives smoke paths from the receipt directory. Do not select a machine-wide .NET root.
        env = {key: value for key, value in os.environ.items() if not key.startswith("DOTNET_ROOT")}
        env["AVALONIA_TELEMETRY_OPTOUT"] = "1"
        started = time.monotonic()
        process = subprocess.run(
            [str(staged / exe), "--smoke", str(receipt)], cwd=work, env=env,
            timeout=60, stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL,
        )
        elapsed = time.monotonic() - started
        if process.returncode:
            raise ValueError(f"Packaged native smoke exited {process.returncode}")
        if not receipt.is_file() or not 0 < receipt.stat().st_size <= 4096:
            raise ValueError("Packaged native smoke did not write a bounded receipt")
        raw = receipt.read_bytes()
        data = json.loads(raw, object_pairs_hook=unique_fields)
        validate(data, rid, commit, hashes[f"{APP}.dll"], *runtime)
        if ({name: file_hash(staged / name) for name in package_files(staged)} != hashes):
            raise ValueError("Packaged native smoke changed the installed files")
        raw_path = report.with_suffix(".receipt.json")
        raw_path.write_bytes(raw)

    backend = json.loads((ROOT / "backend-contract.lock.json").read_bytes())["source"]["commit"]
    sdk = subprocess.check_output(["dotnet", "--version"], cwd=ROOT, text=True).strip()
    lock = ROOT / "src" / APP / "packages.lock.json"
    report.write_text(json.dumps({
        "schemaVersion": 1,
        "outcome": "PASS",
        "scenario": "self-contained-window-startup-shutdown",
        "clientCommit": commit,
        "backendContractCommit": backend,
        "rid": rid,
        "os": platform.platform(),
        "architecture": platform.machine(),
        "desktopSession": {
            "win-x64": "Windows runner desktop",
            "linux-x64": "X11 via DISPLAY",
            "osx-arm64": "macOS runner desktop",
        }[rid],
        "sdk": sdk,
        "runtime": data["framework"],
        "launch": {"argv": [exe, "--smoke", "<temp>/receipt.json"], "seconds": round(elapsed, 3), "exitCode": 0},
        "receipt": raw_path.name,
        "receiptSha256": file_hash(raw_path),
        "lockSha256": file_hash(lock),
        "archive": archive.name,
        "archiveSha256": file_hash(archive),
        "filesSha256": hashes,
    }, indent=2) + "\n", encoding="utf-8", newline="\n")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--package", required=True, type=Path)
    parser.add_argument("--archive", required=True, type=Path)
    parser.add_argument("--report", required=True, type=Path)
    parser.add_argument("--rid", required=True, choices=RUNTIME_LIBRARIES)
    parser.add_argument("--commit", required=True, help="full SHA used to build the package")
    args = parser.parse_args()
    package, archive, report = map(Path.resolve, (args.package, args.archive, args.report))
    paths = {archive, report, report.with_suffix(".receipt.json")}
    if (len(paths) != 3 or any(path.is_relative_to(package) for path in paths)
            or report.suffix != ".json" or not archive.name.endswith(".tar.gz")):
        parser.error("Use separate .tar.gz and .json outputs outside the publish directory")
    if not re.fullmatch(r"[a-f0-9]{40}", args.commit):
        parser.error("--commit must be a full lower-case Git SHA")
    commit = subprocess.check_output(["git", "rev-parse", "HEAD"], cwd=ROOT, text=True).strip()
    if args.commit != commit:
        parser.error("--commit differs from the checked-out source")
    if args.rid == "linux-x64" and not os.environ.get("DISPLAY"):
        parser.error("Linux native smoke requires an active X11 display or xvfb-run")
    for path in paths:
        path.parent.mkdir(parents=True, exist_ok=True)
        path.unlink(missing_ok=True)
    try:
        run_smoke(package, archive, report, args.rid, commit)
    except subprocess.TimeoutExpired:
        parser.exit(2, "Native smoke timed out waiting for the window to close.\n")
    except (OSError, ValueError, KeyError, TypeError, AttributeError, subprocess.CalledProcessError, tarfile.TarError) as error:
        parser.exit(2, f"Invalid runtime smoke: {error}\n")
    print(f"PASS {args.rid}: {report}")


if __name__ == "__main__":
    main()
