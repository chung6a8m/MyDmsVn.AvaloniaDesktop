#!/usr/bin/env python3
"""Validate repository documentation and Git foundation, without network access.

This is not a .NET build, runtime acceptance test or upstream hash verification.
It checks local files and source-lock metadata; AD-00A owns corpus verification.
"""

from __future__ import annotations

import codecs
import json
import re
import runpy
import subprocess
import sys
from pathlib import Path
from urllib.parse import unquote, urlsplit


ROOT = Path(__file__).resolve().parents[1]
REQUIRED = (
    "README.md", "AGENTS.md", ".gitignore", ".gitattributes", ".editorconfig",
    "global.json", "NuGet.config", "backend-contract.lock.json",
    ".github/pull_request_template.md", ".github/workflows/repository-foundation.yml",
    "docs/decisions/README.md", "docs/decisions/OWN-AD-01.md",
    "docs/architecture/overview.md", "docs/architecture/technology-stack.md",
    "docs/architecture/offline-and-recovery.md", "docs/contracts/backend-integration.md",
    "docs/roadmap/README.md", "docs/roadmap/implementation-roadmap.md",
    "docs/development/codex-workflow.md", "docs/development/build-and-release.md",
    "docs/testing/test-policy.md", "docs/testing/acceptance-matrix.md",
    "docs/superpowers/plans/2026-12-01-ad-00-foundation.md",
)
WINDOWS_TEXT = {".cs", ".axaml", ".xaml", ".csproj", ".props", ".targets",
                ".sln", ".slnx", ".resx", ".ps1", ".cmd", ".bat", ".md"}
PORTABLE_TEXT = {".json", ".yml", ".yaml", ".toml", ".py", ".sh", ".config"}
DOTFILES = {".gitignore", ".gitattributes", ".editorconfig"}
STATES = {"NOT_STARTED", "IN_PROGRESS", "BLOCKED", "DONE"}
HEX40 = re.compile(r"[0-9a-f]{40}\Z")
HEX64 = re.compile(r"[0-9a-f]{64}\Z")


def git(*args: str) -> str:
    return subprocess.run(
        ["git", *args], cwd=ROOT, check=True, capture_output=True,
        text=True, encoding="utf-8",
    ).stdout


def verify() -> list[str]:
    errors: list[str] = []

    def require(condition: bool, message: str) -> None:
        if not condition:
            errors.append(message)

    paths = sorted(set(filter(None, git(
        "ls-files", "-z", "--cached", "--others", "--exclude-standard"
    ).split("\0"))))
    path_set = set(paths)
    for relative in REQUIRED:
        require(relative in path_set and (ROOT / relative).is_file(),
                f"Required repository file is missing: {relative}")

    grid_project = ROOT / "spikes/ad-00b/ProDataGrid.Patched"
    verified_grid_files = set()
    try:
        verify_grid = runpy.run_path(str(ROOT / "tools/verify-prodatagrid-source.py"))["verify"]
        verified_grid_files = {(grid_project / name).relative_to(ROOT).as_posix()
                               for name in verify_grid(grid_project)}
    except (OSError, KeyError, TypeError, ValueError) as error:
        errors.append(f"ProDataGrid source verification failed: {error}")

    markdown: dict[str, str] = {}
    json_files: dict[str, object] = {}
    text_count = 0
    for relative in paths:
        path = ROOT / relative
        if not path.is_file():
            errors.append(f"Indexed file is missing from working tree: {relative}")
            continue
        if relative.startswith("contracts/backend/") or relative == "contracts/captures/openapi/v1-native.json":
            # The contract gate verifies frozen blobs and the unmodified HTTP response.
            continue
        if relative in verified_grid_files:
            continue
        portable = (relative.startswith(".github/") or path.suffix in PORTABLE_TEXT
                    or path.name in DOTFILES)
        windows = path.suffix in WINDOWS_TEXT and not portable
        if not (portable or windows):
            continue
        raw = path.read_bytes()
        text_count += 1
        try:
            content = raw.decode("utf-8-sig")
        except UnicodeDecodeError:
            errors.append(f"Text is not valid UTF-8: {relative}")
            continue
        if windows:
            require(raw.startswith(codecs.BOM_UTF8), f"Missing UTF-8 BOM: {relative}")
            remainder = raw.replace(b"\r\n", b"")
            require(b"\n" not in remainder and b"\r" not in remainder,
                    f"Working-tree text must use CRLF: {relative}")
        else:
            require(not raw.startswith(codecs.BOM_UTF8), f"Portable file has BOM: {relative}")
            require(b"\r" not in raw, f"Portable file must use LF: {relative}")
        require(raw.endswith(b"\n"), f"Missing final newline: {relative}")
        require(all(line.rstrip(" \t") == line for line in content.splitlines()),
                f"Trailing whitespace: {relative}")
        if path.suffix == ".md":
            markdown[relative] = content
        if path.suffix == ".json":
            try:
                json_files[relative] = json.loads(content)
            except json.JSONDecodeError as exc:
                errors.append(f"Invalid JSON in {relative}: {exc}")

    link_count = 0
    for relative, content in markdown.items():
        # Only ordinary inline links outside fenced code; no network/anchor claims.
        outside_code: list[str] = []
        fence: str | None = None
        for line in content.splitlines():
            match = re.match(r"^\s*(`{3,}|~{3,})", line)
            if match:
                delimiter = match.group(1)[0]
                if fence is None:
                    fence = delimiter
                elif fence == delimiter:
                    fence = None
                continue
            if fence is None:
                outside_code.append(line)
        for target in re.findall(r"\[[^\]\n]+\]\(([^\s)]+)\)", "\n".join(outside_code)):
            parsed = urlsplit(target.strip("<>"))
            if parsed.scheme or parsed.netloc or not parsed.path:
                continue
            link_count += 1
            destination = ((ROOT / relative).parent / unquote(parsed.path)).resolve()
            require(destination.is_relative_to(ROOT), f"Link escapes repository in {relative}: {target}")
            require(destination.exists(), f"Broken local link in {relative}: {target}")

    try:
        lock = json_files["backend-contract.lock.json"]
        sdk = json_files["global.json"]["sdk"]
        require(lock["schemaVersion"] == 2, "Unknown backend source-lock schema")
        commit = lock["source"]["commit"]
        repository = lock["source"]["repository"]
        require(bool(HEX40.fullmatch(commit)), "Backend source pin must be a full commit SHA")
        require(sdk["version"] == lock["toolchain"]["dotnetSdk"], "SDK pins disagree")
        require(sdk["rollForward"] == "disable" and sdk["allowPrerelease"] is False,
                "SDK must remain exactly pinned and stable")
        refs = lock["referenceFiles"]
        ref_paths: set[str] = set()
        for ref in refs:
            relative = ref["path"]
            require(relative not in ref_paths, f"Duplicate source reference: {relative}")
            ref_paths.add(relative)
            require(bool(HEX40.fullmatch(ref["gitBlobSha"])), f"Invalid Git blob SHA: {relative}")
            require(bool(HEX64.fullmatch(ref["sha256"])), f"Invalid SHA-256: {relative}")
            require(isinstance(ref["byteLength"], int) and ref["byteLength"] > 0,
                    f"Invalid source byte length: {relative}")
            require(ref["url"] == f"https://github.com/{repository}/blob/{commit}/{relative}",
                    f"Source reference URL does not match pin/path: {relative}")
        require(lock["routeInventory"]["sourcePath"] in ref_paths,
                "Route inventory source is missing from reference metadata")
        require(lock["routeInventory"]["expectedMethodPathPairs"] > 0,
                "Expected route inventory must be nonempty")
        corpus = lock["corpus"]
        require(corpus["status"] == "IMPORTED" and corpus["fileCount"] > 0,
                "AD-00A requires a nonempty imported corpus")
        require(corpus["receiptPath"] == "contracts/backend/import-manifest.json"
                and corpus["receiptPath"] in path_set and bool(HEX64.fullmatch(corpus["receiptSha256"])),
                "Imported corpus is missing its receipt or digest")
        if lock["openApi"]["status"] == "NOT_CAPTURED":
            for key in ("capturedAt", "backendArtifact", "localPath", "sha256"):
                require(lock["openApi"][key] is None,
                        f"NOT_CAPTURED OpenAPI cannot claim {key}")
    except (KeyError, TypeError, ValueError) as exc:
        errors.append(f"Source-lock/toolchain metadata is missing or malformed: {exc}")

    rows: dict[str, tuple[list[str], str]] = {}
    for line in markdown.get("docs/roadmap/README.md", "").splitlines():
        if not re.match(r"^\|\s*AD-\d{2}[A-Z]?\s*\|", line):
            continue
        cells = [cell.strip() for cell in line.strip().strip("|").split("|")]
        if len(cells) != 5:
            errors.append(f"Roadmap row must have five columns: {line}")
            continue
        identifier, _, dependency_cell, state, evidence = cells
        require(identifier not in rows, f"Duplicate roadmap increment: {identifier}")
        require(state in STATES, f"Unknown roadmap status for {identifier}: {state}")
        require(state != "DONE" or evidence not in {"", "—", "-"},
                f"DONE requires evidence: {identifier}")
        rows[identifier] = (re.findall(r"AD-\d{2}[A-Z]?", dependency_cell), state)
    require(bool(rows), "Roadmap increment table is empty")
    blueprint_ids = re.findall(
        r"^## (AD-\d{2}[A-Z]?)\b", markdown.get("docs/roadmap/implementation-roadmap.md", ""), re.MULTILINE
    )
    require(len(blueprint_ids) == len(set(blueprint_ids)), "Duplicate blueprint increment heading")
    require(set(blueprint_ids) == set(rows), "Roadmap and blueprint increment IDs disagree")
    for identifier, (dependencies, _) in rows.items():
        for dependency in dependencies:
            require(dependency in rows, f"Unknown dependency {dependency} for {identifier}")

    visited: set[str] = set()
    active: set[str] = set()

    def visit(identifier: str) -> None:
        if identifier in active:
            errors.append(f"Roadmap dependency cycle at {identifier}")
            return
        if identifier in visited or identifier not in rows:
            return
        active.add(identifier)
        for dependency in rows[identifier][0]:
            visit(dependency)
        active.remove(identifier)
        visited.add(identifier)

    for identifier in rows:
        visit(identifier)

    ignored_examples = ["src/Example/bin/output.dll", "src/Example/obj/project.assets.json",
                        "artifacts/smoke.zip", ".worktrees/temporary/file.txt",
                        "data/drafts.sqlite", "data/drafts.sqlite-wal", ".env", "signing/key.pfx"]
    kept_examples = ["src/Example/packages.lock.json", "src/Example/Example.cs"]
    result = subprocess.run(
        ["git", "check-ignore", "--no-index", "-z", "--stdin"], cwd=ROOT,
        input=("\0".join(ignored_examples + kept_examples) + "\0").encode("utf-8"),
        capture_output=True,
    )
    require(result.returncode in {0, 1}, "git check-ignore failed")
    ignored = set(result.stdout.decode("utf-8").split("\0"))
    for relative in ignored_examples:
        require(relative in ignored, f"Expected local/build data is not ignored: {relative}")
    for relative in kept_examples:
        require(relative not in ignored, f"Source/lockfile is unexpectedly ignored: {relative}")
    attributes = git("check-attr", "text", "--", "contracts/backend/example.json")
    require(attributes.rstrip().endswith(": unset"), "Frozen backend bytes must have Git text unset")

    if not errors:
        print(f"PASS repository foundation: {len(paths)} files, {text_count} text files, "
              f"{link_count} local links, {len(rows)} roadmap increments.")
        print("Source reference metadata is well-formed; no network, corpus, .NET or native verification was performed.")
    return errors


if __name__ == "__main__":
    try:
        problems = verify()
    except (OSError, subprocess.CalledProcessError) as exc:
        print(f"Repository verification could not run: {exc}", file=sys.stderr)
        raise SystemExit(1) from exc
    for problem in problems:
        print(f"ERROR: {problem}", file=sys.stderr)
    raise SystemExit(1 if problems else 0)
