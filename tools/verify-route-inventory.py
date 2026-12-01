#!/usr/bin/env python3
import argparse
import hashlib
import json
import sys
from pathlib import Path

from capture_evidence import check_probe, check_receipt
from route_inventory import compare_routes, read_source, snapshot


def verify():
    parser = argparse.ArgumentParser(description="Verify source inventory and optionally compare live OpenAPI.")
    parser.add_argument("--source", type=Path, required=True)
    parser.add_argument("--expected-count", type=int, required=True)
    group = parser.add_mutually_exclusive_group()
    group.add_argument("--write-inventory", type=Path)
    group.add_argument("--inventory", type=Path)
    capture = parser.add_mutually_exclusive_group()
    capture.add_argument("--openapi", type=Path, help="Compare a candidate OpenAPI document.")
    capture.add_argument("--lock", type=Path, help="Check capture status, receipt and digest in the source lock.")
    args = parser.parse_args()
    routes = read_source(args.source)
    data = snapshot(routes)
    if args.inventory and data != json.loads(args.inventory.read_bytes()):
        raise ValueError("source inventory differs from committed snapshot")
    openapi = args.openapi
    if args.lock:
        lock = json.loads(args.lock.read_bytes())
        root = args.lock.resolve().parent
        evidence_dir = root / "contracts/captures/openapi"
        document = evidence_dir / "v1-native.json"
        receipt = evidence_dir / "capture-manifest.json"
        provenance = evidence_dir / "build-provenance.json"
        state = lock["openApi"]
        if state["status"] == "NOT_CAPTURED":
            if document.exists() or receipt.exists() or provenance.exists():
                raise ValueError("capture files conflict with NOT_CAPTURED")
            print("Live OpenAPI NOT_CAPTURED; checking source inventory only.")
        elif state["status"] == "CAPTURED":
            manifest_bytes = receipt.read_bytes()
            digest = hashlib.sha256(document.read_bytes()).hexdigest()
            manifest = json.loads(manifest_bytes)
            check_receipt(manifest, lock, digest)
            if hashlib.sha256(manifest_bytes).hexdigest() != state.get("captureManifestSha256"):
                raise ValueError("capture manifest digest differs from lock")
            raw = provenance.read_bytes()
            if hashlib.sha256(raw).hexdigest() != state.get("buildProvenanceSha256"):
                raise ValueError("build provenance digest differs from lock")
            corpus = json.loads((root / lock["corpus"]["receiptPath"]).read_bytes())
            check_probe(json.loads(raw), manifest, lock, corpus, root)
            if state["localPath"] != document.relative_to(root).as_posix():
                raise ValueError("incorrect locked capture path")
            openapi = document
        else:
            raise ValueError("unknown OpenAPI status")
    if openapi:
        diff = compare_routes(args.source, openapi)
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
