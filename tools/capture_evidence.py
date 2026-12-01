"""Validate the public identity and capability metadata for a Development capture."""

import hashlib
import re
from datetime import datetime, timedelta
from urllib.parse import urlsplit

FLAGS = {"desktopApiEnabled", "web4Enabled", "web5Enabled", "web6Enabled",
         "masterWriteRequired", "catalogRowversion"}


def origin(url):
    parts = urlsplit(url)
    if (parts.scheme != "https" or not parts.hostname or parts.username is not None
            or parts.path not in ("", "/") or parts.query or parts.fragment
            or re.search(r"[\s\\?#@]", url)):
        raise ValueError("expected a credential-free HTTPS origin")
    host = parts.hostname
    authority = f"[{host}]" if ":" in host else host
    port = parts.port
    if port == 0:
        raise ValueError("invalid HTTPS port")
    return "https://" + authority + (f":{port}" if port not in (None, 443) else "")


def check_flags(flags):
    if (not isinstance(flags, dict) or not flags or set(flags) - FLAGS
            or not all(type(value) is bool for value in flags.values())):
        raise ValueError("expected nonsecret boolean capability flags")


def check_receipt(manifest, lock, digest):
    state = lock["openApi"]
    if set(manifest) != {"url", "environment", "backendCommit", "artifactSha256", "flags", "capturedAt", "sha256"}:
        raise ValueError("missing or unexpected capture metadata")
    path = "/openapi/v1-native.json"
    if state["documentPath"] != path or not isinstance(manifest["url"], str) or not manifest["url"].endswith(path):
        raise ValueError("incorrect OpenAPI endpoint")
    base = manifest["url"][:-len(path)]
    if origin(base) != base:
        raise ValueError("expected canonical HTTPS capture origin")
    check_flags(manifest["flags"])
    if (manifest["environment"] != "Development" or manifest["backendCommit"] != lock["source"]["commit"]
            or not re.fullmatch("[a-f0-9]{64}", manifest["artifactSha256"] or "")
            or manifest["artifactSha256"] != state["backendArtifact"]
            or manifest["sha256"] != digest or state["sha256"] != digest):
        raise ValueError("capture receipt differs from locked build identity/digest")
    timestamp = manifest["capturedAt"]
    if (not isinstance(timestamp, str) or timestamp != state["capturedAt"] or "T" not in timestamp
            or datetime.fromisoformat(timestamp).utcoffset() != timedelta(0)):
        raise ValueError("expected a locked UTC capture timestamp")


def check_probe(probe, manifest, lock, corpus, root):
    """Bind the SQL-free probe to the archived tree, loaded artifact and HTTP receipt."""
    fields = {
        "backendRepository": lock["source"]["repository"],
        "backendCommit": lock["source"]["commit"],
        "backendTree": corpus["tree"],
        "sdk": lock["toolchain"]["dotnetSdk"],
        "backendAssembly": "MyDmsVn.Server.AspNetCoreHost.dll",
        "backendAssemblySha256": manifest["artifactSha256"],
        "responseSha256": manifest["sha256"],
        "developmentUrl": manifest["url"],
        "developmentStatus": 200,
        "productionStatus": 404,
        "capturedAt": manifest["capturedAt"],
        "transport": "Kestrel loopback HTTPS",
        "sql": False,
    }
    if any(type(probe[key]) is not type(value) or probe[key] != value for key, value in fields.items()):
        raise ValueError("build provenance differs from the captured response or pinned source")
    for key in ("developmentUrl", "productionUrl"):
        url = probe[key]
        parts = urlsplit(url)
        if (parts.hostname != "localhost" or parts.port in (None, 443)
                or parts.path != "/openapi/v1-native.json" or origin(url[:-len(parts.path)]) + parts.path != url):
            raise ValueError("expected a loopback HTTPS probe URL")
    for key in ("sourceArchiveSha256", "harnessAssemblySha256", "backendHostLockSha256"):
        if not re.fullmatch("[a-f0-9]{64}", probe[key]):
            raise ValueError(f"invalid provenance digest: {key}")
    lock_bytes = (root / "tools/live-openapi/packages.lock.json").read_bytes()
    if hashlib.sha256(lock_bytes).hexdigest() != probe["harnessLockSha256"]:
        raise ValueError("harness package lock differs from capture provenance")
