#!/usr/bin/env python3
"""Validate the evaluated runtime project graph before package restore."""

import json
from pathlib import Path
import subprocess
import sys
import xml.etree.ElementTree as ET


ROOT = Path(__file__).resolve().parents[1]
DESKTOP = "MyDmsVn.AvaloniaDesktop"
CORE = "MyDmsVn.Client.Core"
ADAPTERS = {"MyDmsVn.Client.Api", "MyDmsVn.Client.LocalStorage", "MyDmsVn.Client.Platform"}
GRAPH = {DESKTOP: ADAPTERS | {CORE}, CORE: set(), **{name: {CORE} for name in ADAPTERS}}
DESKTOP_PACKAGES = {
    "Avalonia", "Avalonia.Desktop", "Avalonia.Themes.Fluent",
    "CommunityToolkit.Mvvm", "Dock.Avalonia", "Dock.Avalonia.Themes.Fluent",
    "Dock.Model.Mvvm", "Microsoft.Extensions.DependencyInjection", "ProDataGrid",
}


def project(name):
    return ROOT / "src" / name / f"{name}.csproj"


def require(ok, problem):
    if not ok:
        raise ValueError(problem)


def verify():
    sln = ET.parse(ROOT / "MyDmsVn.AvaloniaDesktop.slnx")
    solution_projects = {ROOT / item.attrib["Path"] for item in sln.iter("Project")}
    runtime_projects = {project(name) for name in GRAPH}
    require({p for p in solution_projects if p.is_relative_to(ROOT / "src")} == runtime_projects,
            "The solution must include the five runtime projects")
    require(set((ROOT / "src").rglob("*.csproj")) == runtime_projects,
            "The src project inventory differs from the runtime architecture")
    expected_packages = {
        DESKTOP: DESKTOP_PACKAGES,
        "MyDmsVn.Client.LocalStorage": {"Microsoft.Data.Sqlite"},
        "MyDmsVn.Client.Platform": {"PDFsharp-MigraDoc", "System.Security.Cryptography.Pkcs"},
    }
    for name, allowed in GRAPH.items():
        format_items = "ProjectReference,PackageReference,FrameworkReference,Reference"
        output = subprocess.check_output(
            ["dotnet", "msbuild", str(project(name)), "-nologo", "-p:Configuration=Release",
             "-getProperty:TargetFramework", f"-getItem:{format_items}"], cwd=ROOT,
            encoding="utf-8",
        )
        evaluation = json.loads(output)
        items = evaluation["Items"]
        actual = {Path(item["FullPath"]).resolve() for item in items["ProjectReference"]}
        require(actual == {project(ref).resolve() for ref in allowed}, f"{name}: incorrect project edges")
        require(evaluation["Properties"]["TargetFramework"] == "net10.0", f"{name}: expected net10.0")
        packages = {i["Identity"] for i in items["PackageReference"]}
        require(packages == expected_packages.get(name, set()),
                f"{name}: undeclared runtime package boundary")
        require(not items["Reference"], f"{name}: explicit assembly references are prohibited")
        require({i["Identity"] for i in items["FrameworkReference"]} == {"Microsoft.NETCore.App"},
                f"{name}: unexpected framework reference")
    print(f"PASS Release runtime boundaries: {len(GRAPH)} net10.0 projects, {sum(map(len, GRAPH.values()))} directed edges.")


if __name__ == "__main__":
    try:
        verify()
    except (OSError, ValueError, KeyError, subprocess.CalledProcessError) as error:
        print(f"FAIL runtime boundaries: {error}", file=sys.stderr)
        sys.exit(1)
