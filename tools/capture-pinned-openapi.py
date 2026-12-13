#!/usr/bin/env python3
"""Build the pinned backend in an isolated directory and capture its OpenAPI over TLS."""

import argparse
import hashlib
import json
import platform
import re
import shutil
import subprocess
import sys
import tarfile
import tempfile
from pathlib import Path

from capture_evidence import check_probe, check_receipt
from route_inventory import compare_routes, read_source

ROOT = Path(__file__).resolve().parents[1]
HARNESS = ROOT / "tools/live-openapi"
BUILD_FLAGS = ["-p:Vps04Server=true", "-p:Vps06bMediator=true"]


def run(*cmd, cwd=ROOT, **kwargs):
    return subprocess.run(cmd, cwd=cwd, check=True, **kwargs)


def git(repo, *args):
    return run("git", "--no-replace-objects", "-C", repo, *args, stdout=subprocess.PIPE).stdout


def digest(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def write_json(path, value):
    path.write_text(json.dumps(value, indent=2) + "\n", encoding="utf-8", newline="\n")


def capture(output, backend_git):
    lock = json.loads((ROOT / "backend-contract.lock.json").read_bytes())
    pin = lock["source"]["commit"]
    repository = lock["source"]["repository"]
    if not re.fullmatch("[0-9a-f]{40}", pin) or not re.fullmatch(r"[\w.-]+/[\w.-]+", repository):
        raise ValueError("expected exact backend commit and repository in lock")
    if output.exists() or output.is_symlink():
        raise ValueError("capture destination exists; use a fresh directory")
    receipt = json.loads((ROOT / lock["corpus"]["receiptPath"]).read_bytes())
    sdk = run("dotnet", "--version", capture_output=True, text=True).stdout.strip()
    if sdk != lock["toolchain"]["dotnetSdk"]:
        raise ValueError("capture requires the locked SDK")

    artifacts = ROOT / "artifacts"
    artifacts.mkdir(exist_ok=True)
    with tempfile.TemporaryDirectory(prefix="ad00-openapi-", dir=artifacts) as tmp:
        work = Path(tmp)
        repo = backend_git or work / "backend.git"
        if backend_git is None:
            repo.mkdir()
            git(repo, "init", "--bare", "--quiet")
            git(repo, "fetch", "--no-tags", f"https://github.com/{repository}.git", pin)
        tree = git(repo, "rev-parse", f"{pin}^{{tree}}").decode().strip()
        if git(repo, "cat-file", "-t", pin).strip() != b"commit" or tree != receipt["tree"]:
            raise ValueError("backend Git tree differs from the imported corpus")
        archive = work / "source.tar"
        git(repo, "archive", "--format=tar", f"--output={archive}", pin)
        source = work / "source"
        source.mkdir()
        with tarfile.open(archive) as packed:
            packed.extractall(source, filter="data")
        project = source / "Ad00aOpenApi"
        shutil.copytree(HARNESS, project, ignore=shutil.ignore_patterns("bin", "obj"))
        host = source / "src/MyDmsVn.Server.AspNetCoreHost"
        host_sdk = run("dotnet", "--version", cwd=host, capture_output=True, text=True).stdout.strip()
        if host_sdk != sdk:
            raise ValueError(f"backend Host requires SDK {host_sdk}; expected {sdk}")
        run("dotnet", "restore", project / "Capture.csproj", "--locked-mode", "--configfile", ROOT / "NuGet.config",
            "-p:NuGetAudit=true", "-p:NuGetAuditMode=all", "-warnaserror", *BUILD_FLAGS, cwd=host)
        run("dotnet", "build", project / "Capture.csproj", "-c", "Release", "--no-restore", "--nologo",
            *BUILD_FLAGS, cwd=host)
        probe_output = work / "response"
        probe_output.mkdir()
        run("dotnet", project / "bin/Release/net10.0/MyDmsVn.Server.AspNetCoreHost.Tests.dll",
            probe_output, cwd=probe_output)
        raw = probe_output / "v1-native.json"
        response_sha = digest(raw)
        route_source = ROOT / "contracts/backend" / lock["routeInventory"]["sourcePath"]
        count = lock["routeInventory"]["expectedMethodPathPairs"]
        diff = compare_routes(route_source, raw)
        if len(read_source(route_source)) != count or diff.missing or diff.extra or diff.duplicates:
            raise ValueError(f"OpenAPI route mismatch: {diff}")
        print(f"{count} method/path pairs; missing=0; extra=0; duplicates=0")

        probe = json.loads((probe_output / "probe.json").read_bytes())
        manifest = {"url": probe["developmentUrl"], "environment": "Development", "backendCommit": pin,
                    "artifactSha256": probe["backendAssemblySha256"], "flags": probe.pop("flags"),
                    "capturedAt": probe["capturedAt"], "sha256": response_sha}
        provenance = {
            "backendRepository": repository, "backendCommit": pin, "backendTree": tree,
            "sourceArchiveSha256": digest(archive), "sdk": sdk, "platform": platform.platform(),
            "architecture": platform.machine(), "harnessLockSha256": digest(project / "packages.lock.json"),
            "backendHostLockSha256": digest(source / "src/MyDmsVn.Server.AspNetCoreHost/packages.vps06b.lock.json"),
            "responseSha256": response_sha, "transport": "Kestrel loopback HTTPS", "sql": False,
            **probe,
        }
        state = lock["openApi"]
        state.update(capturedAt=manifest["capturedAt"], sha256=response_sha, backendArtifact=manifest["artifactSha256"])
        check_receipt(manifest, lock, response_sha)
        check_probe(provenance, manifest, lock, receipt, ROOT)

        output.parent.mkdir(parents=True, exist_ok=True)
        with tempfile.TemporaryDirectory(dir=output.parent) as staging:
            staged = Path(staging) / "capture"
            staged.mkdir()
            shutil.copyfile(raw, staged / raw.name)
            write_json(staged / "capture-manifest.json", manifest)
            write_json(staged / "build-provenance.json", provenance)
            staged.rename(output)
    print(f"Captured SHA-256 {response_sha}")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--output", type=Path, required=True, help="New directory for raw response and receipts.")
    parser.add_argument("--backend-git", type=Path, help="Reuse an object database containing the full locked commit.")
    args = parser.parse_args()
    try:
        capture(args.output.resolve(), args.backend_git.resolve() if args.backend_git else None)
    except (OSError, ValueError, KeyError, subprocess.CalledProcessError, tarfile.TarError) as exc:
        print(f"Pinned OpenAPI capture failed: {exc}", file=sys.stderr)
        sys.exit(2)
