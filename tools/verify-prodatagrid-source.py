#!/usr/bin/env python3
"""Verify the imported grid sources, themes and license texts without a network or Git checkout."""

import hashlib
import json
import sys
from pathlib import Path


PROJECT = Path(__file__).resolve().parents[1] / "spikes/ad-00b/ProDataGrid.Patched"
UPSTREAM_DIGEST = "d51ef612f4a10079bc98e67823b413359d123b54691e6dfe43e142b1863fb1fe"
PATCHED_DIGEST = "2ed64c6f19b0350b8cab95263b074d026f46964d454acdfa7639c6e583f9dcf1"
COMMIT = "8ea600f0659664a1ec572716a261f6c349a02de4"
UPSTREAM_NOTICES = {
    "ProDataGrid-licence.txt": "0de3a448efbcf87a007485a777b6d70922e785bf2726138e5675a0180a7aca47",
    "ProDataGrid-licence-avalonia.txt": "213814d306090074d234d760239ff0f67eb9b8d20eefb4d5631bb39dbe0b769b",
}


def digest(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def aggregate(files, field):
    lines = (f"{entry[field]}  {name}\n" for name, entry in sorted(files.items()))
    return hashlib.sha256("".join(lines).encode("utf-8")).hexdigest()


def verify(project):
    manifest = json.loads((project / "upstream.json").read_bytes())
    files = manifest["files"]
    if manifest["commit"] != COMMIT or aggregate(files, "upstreamSha256") != UPSTREAM_DIGEST:
        raise ValueError("Source inventory does not match the pinned upstream commit")
    if manifest["upstreamSha256"] != UPSTREAM_DIGEST:
        raise ValueError("Incorrect upstream aggregate")
    actual = set()
    for path in project.rglob("*"):
        relative = path.relative_to(project)
        if relative.parts[0] in {"bin", "obj"}:
            continue
        if path.is_symlink():
            raise ValueError(f"Unexpected symlink: {relative}")
        if path.suffix.lower() in {".cs", ".xaml", ".axaml", ".paml"} and path.is_file():
            actual.add(relative.as_posix())
    if actual != files.keys():
        raise ValueError(f"Source inventory mismatch: missing={sorted(files.keys() - actual)}, "
                         f"unexpected={sorted(actual - files.keys())}")
    for name, entry in files.items():
        if digest(project / name) != entry["effectiveSha256"]:
            raise ValueError(f"Changed source bytes: {name}")
    changed = {name for name, entry in files.items() if entry["effectiveSha256"] != entry["upstreamSha256"]}
    if changed != {patch["path"] for patch in manifest["patches"]}:
        raise ValueError("Patched source paths disagree with declared patches")
    if aggregate(files, "effectiveSha256") != PATCHED_DIGEST or manifest["effectiveSha256"] != PATCHED_DIGEST:
        raise ValueError("Incorrect effective aggregate")
    if manifest["notices"] != UPSTREAM_NOTICES:
        raise ValueError("Incorrect upstream license inventory")
    for name, expected in UPSTREAM_NOTICES.items():
        if digest(project.parent / "notices" / name) != expected:
            raise ValueError(f"Changed license bytes: {name}")
    return set(files)


if __name__ == "__main__":
    try:
        verified = verify(PROJECT)
    except (OSError, KeyError, TypeError, ValueError) as error:
        sys.exit(f"ProDataGrid source verification failed: {error}")
    print(f"PASS ProDataGrid source: {len(verified)} files from {COMMIT} with declared patches and notices.")
