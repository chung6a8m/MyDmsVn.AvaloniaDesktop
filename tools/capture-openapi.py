#!/usr/bin/env python3
"""Capture a prepared synthetic Development build's OpenAPI document over verified HTTPS."""

import argparse
import hashlib
import json
import re
import sys
import tempfile
import urllib.request
from datetime import datetime, timezone
from pathlib import Path
from urllib.parse import urlsplit

from route_inventory import openapi_pairs

LOCK = Path(__file__).resolve().parents[1] / "backend-contract.lock.json"
FLAGS = {"desktopApiEnabled", "web4Enabled", "web5Enabled", "web6Enabled",
         "masterWriteRequired", "catalogRowversion"}


class RejectRedirect(urllib.request.HTTPRedirectHandler):
    def redirect_request(self, req, fp, code, msg, headers, newurl):
        raise ValueError("capture endpoint redirected")


def origin(url):
    parts = urlsplit(url)
    if (parts.scheme != "https" or not parts.hostname or parts.username is not None
            or parts.path not in ("", "/") or parts.query or parts.fragment
            or re.search(r"[\s\\?#@]", url)):
        raise ValueError("expected a credential-free HTTPS origin")
    host = parts.hostname
    authority = f"[{host}]" if ":" in host else host
    port = parts.port
    return "https://" + authority + (f":{port}" if port not in (None, 443) else "")


def capture_openapi(base_url: str, output: Path, evidence: Path) -> dict:
    base = origin(base_url)
    lock = json.loads(LOCK.read_bytes())
    build = json.loads(evidence.read_bytes())
    if (build["environment"] != "Development" or build["syntheticData"] is not True
            or origin(build["origin"]) != base or build["backendCommit"] != lock["source"]["commit"]
            or not re.fullmatch("[a-f0-9]{64}", build.get("artifactSha256") or "")):
        raise ValueError("build evidence must identify the running synthetic Development origin, pin and artifact")
    flags = build["flags"]
    if (not isinstance(flags, dict) or not flags or set(flags) - FLAGS
            or not all(type(value) is bool for value in flags.values())):
        raise ValueError("expected nonsecret boolean capability flags")
    if output.exists():
        raise ValueError("capture destination exists; use a fresh directory")
    url = base + lock["openApi"]["documentPath"]
    request = urllib.request.Request(url, headers={"Accept": "application/json"})
    with urllib.request.build_opener(RejectRedirect()).open(request, timeout=30) as response:
        if response.status != 200:
            raise ValueError("expected HTTP 200")
        raw = response.read()
    if not list(openapi_pairs(raw)):
        raise ValueError("empty OpenAPI operation inventory")
    receipt = {"url": url, "environment": "Development", "backendCommit": build["backendCommit"],
               "artifactSha256": build["artifactSha256"], "flags": flags,
               "capturedAt": datetime.now(timezone.utc).isoformat(), "sha256": hashlib.sha256(raw).hexdigest()}
    output.parent.mkdir(parents=True, exist_ok=True)
    with tempfile.TemporaryDirectory(dir=output.parent) as tmp:
        stage = Path(tmp) / "capture"
        stage.mkdir()
        (stage / "v1-native.json").write_bytes(raw)
        (stage / "capture-manifest.json").write_text(json.dumps(receipt, indent=2) + "\n",
                                                    encoding="utf-8", newline="\n")
        stage.rename(output)
    return receipt


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--base-url", required=True)
    parser.add_argument("--backend-evidence", type=Path, required=True)
    parser.add_argument("--output", type=Path, required=True)
    args = parser.parse_args()
    try:
        print("Captured SHA-256", capture_openapi(args.base_url, args.output, args.backend_evidence)["sha256"])
    except (KeyError, ValueError, TypeError, OSError) as exc:
        print(f"Capture failed: {exc}", file=sys.stderr)
        sys.exit(2)
