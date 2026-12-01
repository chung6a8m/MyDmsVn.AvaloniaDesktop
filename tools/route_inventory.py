"""Read the pinned C# route table and OpenAPI operations without executing upstream code."""

import json
import re
from collections import Counter
from dataclasses import asdict, dataclass
from pathlib import Path

METHODS = {"get", "put", "post", "delete", "options", "head", "patch", "trace"}
ENTRY = re.compile(r'\s*new\("([A-Z]+)", "(/[^"]+)", "[^"]+", "[^"]+", (\d+), "[^"]+", "[^"]+", (?:true|false)\),\s*')
INT_PARAMETER = re.compile(r"\{(\w+):int\}")


@dataclass(frozen=True)
class Route:
    method: str
    path: str
    order: int

    def pair(self):
        return self.method, INT_PARAMETER.sub(r"{\1}", self.path)


def read_source(path: Path) -> list[Route]:
    routes = []
    for line in path.read_text(encoding="utf-8-sig").splitlines():
        if line.lstrip().startswith("new("):
            match = ENTRY.fullmatch(line)
            if not match or match[1].lower() not in METHODS:
                raise ValueError("unrecognized native route entry")
            routes.append(Route(match[1], match[2], int(match[3])))
    if not routes:
        raise ValueError("empty native route table")
    return routes


def unique_object(items):
    result = {}
    for key, value in items:
        if key in result:
            raise ValueError(f"duplicate JSON key: {key}")
        result[key] = value
    return result


def openapi_pairs(raw: bytes):
    document = json.loads(raw, object_pairs_hook=unique_object)
    if not isinstance(document, dict) or not str(document.get("openapi", "")).startswith("3."):
        raise ValueError("expected OpenAPI 3 document")
    paths = document.get("paths")
    if not isinstance(paths, dict) or not paths:
        raise ValueError("expected nonempty OpenAPI paths")
    for path, item in paths.items():
        if path.startswith("x-"):
            continue
        if not path.startswith("/") or not isinstance(item, dict):
            raise ValueError("invalid OpenAPI path item")
        for key, operation in item.items():
            if key in METHODS:
                if not isinstance(operation, dict):
                    raise ValueError("invalid OpenAPI operation")
                yield key.upper(), path


@dataclass(frozen=True)
class RouteDiff:
    missing: list
    extra: list
    duplicates: list


def compare_routes(source: Path, openapi: Path) -> RouteDiff:
    source_pairs = Counter(route.pair() for route in read_source(source))
    observed = Counter(openapi_pairs(openapi.read_bytes()))
    return RouteDiff(sorted(source_pairs.keys() - observed.keys()), sorted(observed.keys() - source_pairs.keys()),
                     sorted(pair for pair, count in source_pairs.items() if count > 1))


def snapshot(routes):
    return {"kind": "pinned-source-inventory", "methodPathPairs": len(routes),
            "routes": [asdict(route) for route in routes]}
