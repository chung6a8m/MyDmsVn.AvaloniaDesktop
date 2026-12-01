#!/usr/bin/env python3
import argparse
import hashlib
import json
import sys
from pathlib import Path

from route_inventory import compare_routes, read_source, snapshot


def verify():
    parser = argparse.ArgumentParser(description="Verify source inventory and optionally compare live OpenAPI.")
    parser.add_argument("--source", type=Path, required=True)
    parser.add_argument("--expected-count", type=int, required=True)
    group = parser.add_mutually_exclusive_group()
    group.add_argument("--write-inventory", type=Path)
    group.add_argument("--inventory", type=Path)
    parser.add_argument("--openapi", type=Path)
    parser.add_argument("--lock", type=Path, help="Check capture status, receipt and digest in the source lock.")
    args = parser.parse_args()
    routes = read_source(args.source)
    data = snapshot(routes)
    if args.inventory and data != json.loads(args.inventory.read_bytes()):
        raise ValueError("source inventory differs from committed snapshot")
    if args.lock:
        lock = json.loads(args.lock.read_bytes())
        root = args.lock.resolve().parent
        evidence_dir = root / "contracts/captures/openapi"
        document = evidence_dir / "v1-native.json"
        receipt = evidence_dir / "capture-manifest.json"
        state = lock["openApi"]
        if state["status"] == "NOT_CAPTURED":
            if document.exists() or receipt.exists():
                raise ValueError("capture files conflict with NOT_CAPTURED")
            print("Live OpenAPI NOT_CAPTURED; checking source inventory only.")
        elif state["status"] == "CAPTURED":
            manifest = json.loads(receipt.read_bytes())
            digest = hashlib.sha256(document.read_bytes()).hexdigest()
            expected = {"sha256": digest, "backendCommit": lock["source"]["commit"],
                        "environment": "Development", "artifactSha256": state["backendArtifact"],
                        "capturedAt": state["capturedAt"]}
            if (any(manifest[k] != v for k, v in expected.items()) or state["sha256"] != digest
                    or state["localPath"] != document.relative_to(root).as_posix()):
                raise ValueError("capture receipt differs from locked identity/digest")
            args.openapi = document
        else:
            raise ValueError("unknown OpenAPI status")
    if args.openapi:
        diff = compare_routes(args.source, args.openapi)
        print(f"{len(routes)} method/path pairs; missing={len(diff.missing)}; extra={len(diff.extra)}; "
              f"duplicates={len(diff.duplicates)}")
        if diff.missing or diff.extra or diff.duplicates:
            raise ValueError(str(diff))
    if len(routes) != args.expected_count or len({r.pair() for r in routes}) != len(routes):
        raise ValueError("unexpected source pair count or duplicate method/path")
    if args.write_inventory:
        args.write_inventory.parent.mkdir(parents=True, exist_ok=True)
        args.write_inventory.write_text(json.dumps(data, indent=2) + "\n", encoding="utf-8", newline="\n")
    print(f"Verified {len(routes)} unique source method/path pairs.")


if __name__ == "__main__":
    try:
        verify()
    except (ValueError, KeyError, OSError, TypeError) as exc:
        print(f"Route verification failed: {exc}", file=sys.stderr)
        sys.exit(2)
