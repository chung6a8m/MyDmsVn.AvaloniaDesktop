"""Import pinned Git blobs from a local, self-contained bundle or verify the frozen copy."""

import argparse
from dataclasses import dataclass
import hashlib
import io
import json
import os
from pathlib import Path
import re
import stat
import subprocess
import tempfile


ROOT = Path(__file__).resolve().parents[1]
PREFIX = "contracts/backend/"
MANIFEST = "import-manifest.json"
PROFILES = ("web2-v1", "web3-v1", "web4-v1", "web5-resolution-v1", "web6-resend-eligibility-v1")
DIRECTORIES = tuple(f"docs/contracts/{p}/" for p in PROFILES)
HOST = "src/MyDmsVn.Server.AspNetCoreHost/"
REQUIRED = {
    "docs/runbooks/master-write-recovery.md",
    HOST + "Composition/NativeRouteContract.cs",
    HOST + "Composition/NativeApiRegistration.cs",
    HOST + "CoreApiBoundary.cs",
    HOST + "Features/Auth/AuthController.cs",
    "src/MyDmsVn.Contracts/MasterWriteProtocol.cs",
    "src/MyDmsVn.Contracts/SecurityWriteProtocol.cs",
    "tests/MyDmsVn.Server.AspNetCoreHost.Tests/MasterWriteFingerprintTests.cs",
    "tests/MyDmsVn.Server.AspNetCoreHost.Tests/MasterWriteSecurityContractTests.cs",
}
INPUT_ERRORS = (ValueError, OSError, KeyError, TypeError, AttributeError)


@dataclass
class ImportReport:
    file_count: int
    errors: list[str]
    input_bundle_sha256: str | None = None


def require(condition, message):
    if not condition:
        raise ValueError(message)


def git(repo, *args, data=None):
    result = subprocess.run(["git", "-C", str(repo), *args], input=data, capture_output=True)
    if result.returncode:
        raise ValueError(result.stderr.decode("utf-8", "replace").strip() or f"git {args[0]} failed")
    return result.stdout


def sha256(data):
    return hashlib.sha256(data).hexdigest()


def blob_id(data):
    return hashlib.sha1(f"blob {len(data)}\0".encode() + data).hexdigest()


def allowed(name):
    return name in REQUIRED or name.startswith(DIRECTORIES)


def checked_path(name):
    # Reject path aliases and traversal on both POSIX and Windows before touching disk.
    for part in name.split("/"):
        require(re.fullmatch(r"[A-Za-z0-9_.-]+", part) and not part.endswith(".")
                and part.lower() != ".git" and not re.fullmatch(
                    r"(?i:con|prn|aux|nul|com[1-9]|lpt[1-9])(?:\..*)?", part),
                f"unsafe path: {name}")
    return name


def destination(name):
    checked_path(name)
    require(allowed(name), f"outside import allowlist: {name}")
    if name.lower().endswith("/.gitattributes"):
        return "provenance/attributes/" + name + ".upstream"
    return name


def read_lock(path):
    lock = json.loads(path.read_bytes())
    require(re.fullmatch("[a-f0-9]{40}", lock["source"]["commit"]), "lock needs a full commit SHA")
    require(lock["source"]["repository"], "missing repository identity")
    require(lock["corpus"]["status"] in ("IMPORTED", "NOT_IMPORTED"), "invalid corpus status")
    return lock


def check_upstream(records, directory):
    for profile in DIRECTORIES:
        require(any(s.startswith(profile) for s in records), f"missing profile: {profile}")
        name = profile + "manifest.json"
        if name not in records:
            continue
        upstream = json.loads((directory / destination(name)).read_bytes())
        for group in ("files", "fixtures", "controls", "artifacts"):
            rows = upstream.get(group, [])
            if group == "controls" and isinstance(rows, dict):
                rows = [rows]
            for row in rows:
                path = row.get("path", row.get("file"))
                checked_path(path)
                fixture = records[profile + path]
                if "sha256" in row:
                    require(fixture["sha256"] == row["sha256"], f"upstream hash mismatch: {path}")
                if "bytes" in row:
                    require(fixture["byteLength"] == row["bytes"], f"upstream length mismatch: {path}")


def read_blobs(repo, ids):
    """One cat-file process, with byte counts delimiting arbitrary binary blobs."""
    unique = sorted(set(ids))
    stream = io.BytesIO(git(repo, "cat-file", "--batch", data="".join(i + "\n" for i in unique).encode()))
    result = {}
    for oid in unique:
        header = stream.readline().decode("ascii").split()
        require(len(header) == 3 and header[:2] == [oid, "blob"], f"expected blob {oid}")
        data = stream.read(int(header[2]))
        require(stream.read(1) == b"\n" and blob_id(data) == oid, f"invalid blob {oid}")
        result[oid] = data
    return result


def check_reference(reference, data):
    require((blob_id(data), sha256(data), len(data)) ==
            (reference["gitBlobSha"], reference["sha256"], reference["byteLength"]),
            f"bootstrap reference mismatch: {reference['path']}")


def build_corpus(repo, bundle, bundle_hash, lock, directory):
    source = lock["source"]
    commit = source["commit"]
    git(repo, "init", "--bare", "--quiet")
    git(repo, "bundle", "verify", str(bundle))
    heads = git(repo, "bundle", "unbundle", str(bundle)).decode().splitlines()
    require(any(h.split()[0] == commit for h in heads), "bundle does not advertise the locked SHA")
    git(repo, "fsck", "--strict", "--no-dangling", commit)
    require(git(repo, "cat-file", "-t", commit).strip() == b"commit", "pin is not a commit")
    tree = git(repo, "rev-parse", commit + "^{tree}").decode().strip()

    selected = {}
    licenses = []
    references = {r["path"]: r for r in lock["referenceFiles"]}
    for item in git(repo, "ls-tree", "-rz", "--full-tree", commit).split(b"\0"):
        if not item:
            continue
        header, path = item.decode().split("\t", 1)
        mode, kind, oid = header.split()
        if re.search(r"licen[cs]e|notices?|copying", Path(path).name, re.I):
            licenses.append({"sourcePath": path, "gitBlobSha": oid})
        if allowed(path) or path in references:
            checked_path(path)
            require(kind == "blob" and mode in ("100644", "100755"), f"not a regular file: {path}")
            selected[path] = oid
    require(REQUIRED <= selected.keys(), f"missing required sources: {sorted(REQUIRED - selected.keys())}")
    blobs = read_blobs(repo, selected.values())
    for name, reference in references.items():
        check_reference(reference, blobs[selected[name]])
    files = []
    seen = set()
    for name, oid in sorted(selected.items()):
        if not allowed(name):
            continue
        relative = destination(name)
        require(relative.casefold() not in seen, f"case-insensitive path collision: {name}")
        seen.add(relative.casefold())
        path = directory / relative
        path.parent.mkdir(parents=True, exist_ok=True)
        data = blobs[oid]
        path.write_bytes(data)
        files.append({"repository": source["repository"], "commit": commit, "sourcePath": name,
                      "gitBlobSha": oid, "sha256": sha256(data), "byteLength": len(data),
                      "importedPath": PREFIX + relative})
    return {
        "schemaVersion": 1, "importerVersion": 1, "repository": source["repository"], "commit": commit,
        "tree": tree, "bundleSha256": bundle_hash, "licenseFilesInTree": licenses,
        "files": files,
    }


def linked(path):
    try:
        info = path.lstat()
    except FileNotFoundError:
        return False
    return stat.S_ISLNK(info.st_mode) or bool(
        getattr(info, "st_file_attributes", 0) & stat.FILE_ATTRIBUTE_REPARSE_POINT)


def local_files(directory):
    require(directory.is_dir() and not linked(directory), "missing or linked output directory")
    files = set()
    for base, dirs, names in os.walk(directory):
        for name in dirs + names:
            p = Path(base, name)
            require(not linked(p), f"linked corpus path: {p}")
        for name in names:
            p = Path(base, name)
            require(p.is_file(), f"irregular corpus path: {p}")
            files.add(p.relative_to(directory).as_posix())
    return files


def verify(lock, directory):
    actual = local_files(directory)
    raw = (directory / MANIFEST).read_bytes()
    manifest = json.loads(raw)
    if lock["corpus"]["status"] == "IMPORTED":
        require(sha256(raw) == lock["corpus"]["receiptSha256"], "receipt digest differs from lock")
        require(manifest["bundleSha256"] == lock["corpus"]["bundleSha256"] and
                len(manifest["files"]) == lock["corpus"]["fileCount"], "receipt metadata differs from lock")
    source = lock["source"]
    require(manifest["schemaVersion"] == 1 and manifest["importerVersion"] == 1, "unknown receipt version")
    require(manifest["commit"] == source["commit"] and manifest["repository"] == source["repository"],
            "receipt source differs from lock")
    require(re.fullmatch("[a-f0-9]{40}", manifest["tree"])
            and re.fullmatch("[a-f0-9]{64}", manifest["bundleSha256"]), "invalid import provenance")

    records = {}
    expected = {MANIFEST}
    for row in manifest["files"]:
        name = row["sourcePath"]
        relative = destination(name)
        require(row["importedPath"] == PREFIX + relative and relative not in expected, f"invalid mapping: {name}")
        require(row["commit"] == source["commit"] and row["repository"] == source["repository"],
                f"invalid source: {name}")
        data = (directory / relative).read_bytes()
        require((row["sha256"], row["gitBlobSha"], row["byteLength"]) ==
                (sha256(data), blob_id(data), len(data)), f"changed blob: {name}")
        expected.add(relative)
        records[name] = row
    require(REQUIRED <= records.keys(), "missing required source")
    require(expected == actual, f"unexpected corpus contents: {sorted(expected ^ actual)}")
    for ref in lock["referenceFiles"]:
        if allowed(ref["path"]):
            check_reference(ref, (directory / destination(ref["path"])).read_bytes())
    check_upstream(records, directory)
    return len(records)


def check_attributes(output, paths):
    if output.absolute() != ROOT / "contracts/backend":
        return
    inputs = [PREFIX + p for p in sorted(paths)]
    data = ("\0".join(inputs) + "\0").encode()
    attributes = git(ROOT, "check-attr", "-z", "--stdin", "text", data=data).decode().split("\0")
    require(attributes == [field for p in inputs for field in (p, "text", "unset")] + [""],
            "all corpus files must have Git text unset")


def verify_contracts(lock: Path, output: Path) -> ImportReport:
    try:
        count = verify(read_lock(lock), output)
        check_attributes(output, local_files(output))
        return ImportReport(count, [])
    except INPUT_ERRORS as exc:
        return ImportReport(0, [str(exc)])


def import_contracts(bundle: Path, lock: Path, output: Path) -> ImportReport:
    try:
        require(bundle.is_file() and not linked(bundle), "expected a local Git bundle")
        source_lock = read_lock(lock)
        output.parent.mkdir(parents=True, exist_ok=True)
        with tempfile.TemporaryDirectory(dir=output.parent) as tmp:
            repo = Path(tmp, "objects")
            stage = Path(tmp, "staged")
            repo.mkdir()
            stage.mkdir()
            snapshot = Path(tmp, "input.bundle")
            bundle_bytes = bundle.read_bytes()
            bundle_hash = sha256(bundle_bytes)
            snapshot.write_bytes(bundle_bytes)
            manifest = build_corpus(repo, snapshot.resolve(), bundle_hash, source_lock, stage)
            if source_lock["corpus"]["status"] == "IMPORTED":
                # Rebuild the historical receipt, even if Git repacked these same objects.
                # verify() must match the exact reviewed receipt digest before publication.
                manifest["bundleSha256"] = source_lock["corpus"]["bundleSha256"]
            (stage / MANIFEST).write_bytes((json.dumps(manifest, indent=2) + "\n").encode())
            count = verify(source_lock, stage)
            check_attributes(output, local_files(stage))
            if output.exists() or linked(output):
                # Immutable baseline. Never remove user data to replace a non-empty directory.
                verify(source_lock, output)
                require((output / MANIFEST).read_bytes() == (stage / MANIFEST).read_bytes(),
                        "existing receipt differs; use a fresh output directory")
            else:
                stage.rename(output)
        return ImportReport(count, [], bundle_hash)
    except INPUT_ERRORS as exc:
        return ImportReport(0, [str(exc)])


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    mode = parser.add_mutually_exclusive_group(required=True)
    mode.add_argument("--bundle", type=Path)
    mode.add_argument("--verify", action="store_true")
    parser.add_argument("--lock", type=Path, required=True)
    parser.add_argument("--output", type=Path, required=True)
    args = parser.parse_args()
    report = (verify_contracts(args.lock, args.output) if args.verify
              else import_contracts(args.bundle, args.lock, args.output))
    if report.errors:
        print("REJECTED", *report.errors)
        return 2
    print(f"{'VERIFIED' if args.verify else 'IMPORTED'} {report.file_count} files")
    if report.input_bundle_sha256:
        print(f"Input bundle SHA-256 {report.input_bundle_sha256}")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
