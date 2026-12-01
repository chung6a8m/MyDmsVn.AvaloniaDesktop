#!/usr/bin/env python3
"""Gate native xUnit XML using assembly counters and the actual test entries."""

import argparse
import sys
import xml.etree.ElementTree as ET
from collections import Counter
from pathlib import Path


def main():
    cli = argparse.ArgumentParser(description=__doc__)
    cli.add_argument("report", type=Path)
    cli.add_argument("--require-nonzero", action="store_true", help="Require tests (always enforced)")
    cli.add_argument("--allow-skipped", type=int, default=0)
    args = cli.parse_args()
    root = ET.parse(args.report).getroot()
    if root.tag != "assemblies":
        raise ValueError("expected native xUnit assemblies")
    totals = Counter()
    for assembly in root.findall("assembly"):
        results = Counter(t.attrib["result"] for t in assembly.findall("collection/test"))
        for outcome, attribute in (("Pass", "passed"), ("Fail", "failed"), ("Skip", "skipped")):
            if results[outcome] != int(assembly.attrib[attribute]):
                raise ValueError(f"assembly {attribute} counter disagrees with test records")
        if (sum(results.values()) != int(assembly.attrib["total"])
                or results.keys() - {"Pass", "Fail", "Skip"}):
            raise ValueError("unexpected test result or inconsistent total")
        if int(assembly.attrib["errors"]) or assembly.findall("errors/error") or int(assembly.get("not-run", 0)):
            raise ValueError("assembly has errors or unexecuted tests")
        totals.update(results)
    print(f"total={totals.total()} passed={totals['Pass']} failed={totals['Fail']} skipped={totals['Skip']}")
    if not totals.total() or totals["Fail"] or totals["Skip"] > args.allow_skipped:
        raise ValueError("required tests did not pass")


if __name__ == "__main__":
    try:
        main()
    except (ET.ParseError, KeyError, ValueError, OSError) as exc:
        print(f"Invalid test evidence: {exc}", file=sys.stderr)
        sys.exit(2)
