"""Shared output checks for the Windows x64 framework-dependent profile."""

import json
from pathlib import PurePosixPath
import re


RUNTIME_NAME = "Microsoft.NETCore.App"
LAPTOP_TARGET = ".NETCoreApp,Version=v10.0/win-x64"
SHARED_RUNTIME_FILES = {
    "coreclr.dll", "hostfxr.dll", "hostpolicy.dll", "system.private.corelib.dll",
    "clretwrc.dll", "clrgc.dll", "clrgcexp.dll", "clrjit.dll", "createdump.exe",
    "mscordaccore.dll", "mscordbi.dll", "mscorrc.dll",
    "libcoreclr.so", "libhostfxr.so", "libhostpolicy.so",
    "libcoreclr.dylib", "libhostfxr.dylib", "libhostpolicy.dylib",
}


def validate_laptop_publication(package, app, deps, relative_files):
    """Return the required shared runtime version after checking the publish inventory."""
    targets = deps.get("targets", {})
    if deps.get("runtimeTarget", {}).get("name") != LAPTOP_TARGET or LAPTOP_TARGET not in targets:
        raise ValueError("Expected the Windows x64 .NET 10 dependency target")

    config = json.loads((package / f"{app}.runtimeconfig.json").read_bytes())
    options = config.get("runtimeOptions", {})
    frameworks = options.get("frameworks", [options["framework"]] if "framework" in options else [])
    if ("includedFrameworks" in options or ("framework" in options and "frameworks" in options)
            or not isinstance(frameworks, list) or len(frameworks) != 1
            or not isinstance(frameworks[0], dict) or frameworks[0].get("name") != RUNTIME_NAME
            or not isinstance(frameworks[0].get("version"), str)
            or not re.fullmatch(r"10\.0\.\d+", frameworks[0]["version"])
            or options.get("tfm", "net10.0") != "net10.0"):
        raise ValueError("Expected a framework-dependent .NET 10 build")
    if any(value.get("type") == "runtimepack" or name.lower().startswith("runtimepack.")
           for name, value in deps.get("libraries", {}).items()):
        raise ValueError("Framework-dependent output must not contain a runtime pack")

    # RID-specific publish flattens runtime and native assets to the root.
    # Satellite assemblies retain the locale directory identified in the manifest.
    declared = set()
    for assets in targets[LAPTOP_TARGET].values():
        for section in ("runtime", "native"):
            declared.update(PurePosixPath(asset).name.casefold() for asset in assets.get(section, {}))
        declared.update(f"{metadata['locale']}/{PurePosixPath(asset).name}".casefold()
                        for asset, metadata in assets.get("resources", {}).items())

    for relative in relative_files:
        path = PurePosixPath(relative.casefold())
        if path.name in SHARED_RUNTIME_FILES:
            raise ValueError(f"Framework-dependent output contains bundled runtime files: {relative}; "
                             "use a fresh publish directory")
        if path.suffix == ".dll" and path.as_posix() not in declared:
            raise ValueError(f"Framework-dependent output contains an undeclared DLL: {relative}; "
                             "use a fresh publish directory")
    return frameworks[0]["version"]
