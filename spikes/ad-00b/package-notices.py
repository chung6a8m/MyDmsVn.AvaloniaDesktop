"""Collect licenses for the published RID from the restore used to publish the application."""

import argparse
import json
import re
import shutil
import xml.etree.ElementTree as ET
from pathlib import Path

SPIKE = Path(__file__).resolve().parent
PDF_NOTICES = SPIKE.parents[1] / "src/MyDmsVn.Client.Platform/Printing/Notices"
# Repository commits declared in the restored NuGet packages' nuspecs.
SOURCE_NOTICES = {
    "5d9e6d1b0e87337f74f233bead580db186412357": ["Avalonia-licence.txt", "Avalonia-NOTICE.txt"],
    "903b4b2d37a249f90846c694d72303c1217f130d": ["Dock-LICENSE.txt"],
    "8ea600f0659664a1ec572716a261f6c349a02de4": ["ProDataGrid-licence.txt", "ProDataGrid-licence-avalonia.txt"],
    "cd2fa3c89525fbe7b46bd13f9ec8c77bd829e815": ["MicroCom-LICENSE.txt"],
    "b4a7fed0b878f74cb54f7cca84d2889af4e596ba": ["Tmds.DBus-COPYING.txt"],
    "8e0f8ed2312954727f8919d7d1c2f78b483b4ee7": ["dotnet-LICENSE.txt"],
}


# SQLitePCLRaw nuspecs omit a source commit and declare Apache-2.0.
# Apply this fallback only to the reviewed package IDs and version.
SQLITE_PCL_RAW_2_1_13 = {
    "SQLitePCLRaw.bundle_e_sqlite3", "SQLitePCLRaw.core",
    "SQLitePCLRaw.lib.e_sqlite3", "SQLitePCLRaw.provider.e_sqlite3",
}
DEPLOYMENT_MODES = ("self-contained", "framework-dependent")


def validate_framework_dependent(publish, project, deps):
    if deps.get("runtimeTarget", {}).get("name") != ".NETCoreApp,Version=v10.0/win-x64":
        raise ValueError("Framework-dependent notices require the LaptopWinX64 dependency target")
    options = json.loads((publish / f"{project.stem}.runtimeconfig.json").read_bytes()).get("runtimeOptions", {})
    frameworks = options.get("frameworks", [options["framework"]] if "framework" in options else [])
    if ("includedFrameworks" in options or ("framework" in options and "frameworks" in options)
            or not isinstance(frameworks, list) or len(frameworks) != 1
            or not isinstance(frameworks[0], dict) or frameworks[0].get("name") != "Microsoft.NETCore.App"
            or not isinstance(frameworks[0].get("version"), str)
            or not re.fullmatch(r"10\.0\.\d+", frameworks[0]["version"])
            or options.get("tfm", "net10.0") != "net10.0"):
        raise ValueError("Expected a framework-dependent .NET 10 build")
    if any(value.get("type") == "runtimepack" or name.lower().startswith("runtimepack.")
           for name, value in deps.get("libraries", {}).items()):
        raise ValueError("Framework-dependent output must not contain a runtime pack")
    runtime_files = {
        "coreclr.dll", "hostfxr.dll", "hostpolicy.dll", "system.private.corelib.dll",
        "clretwrc.dll", "clrgc.dll", "clrgcexp.dll", "clrjit.dll", "createdump.exe",
        "mscordaccore.dll", "mscordbi.dll", "mscorrc.dll",
        "libcoreclr.so", "libhostfxr.so", "libhostpolicy.so",
        "libcoreclr.dylib", "libhostfxr.dylib", "libhostpolicy.dylib",
    }
    if any(path.name.lower() in runtime_files for path in publish.rglob("*")):
        raise ValueError("Framework-dependent output contains bundled runtime files; use a fresh publish directory")


def collect(publish: Path, project: Path, *, inventory=False, deployment_mode="self-contained") -> None:
    if deployment_mode not in DEPLOYMENT_MODES:
        raise ValueError("Unsupported deployment mode")
    deps = json.loads((publish / f"{project.stem}.deps.json").read_bytes())
    assets = json.loads((project.parent / "obj/project.assets.json").read_bytes())
    target = deps["runtimeTarget"]["name"]
    if deployment_mode == "framework-dependent":
        validate_framework_dependent(publish, project, deps)
    notices = publish / "third-party-notices"
    notices.mkdir(exist_ok=True)
    index = []
    dependencies = []
    runtime_packs = []
    target_libraries = deps["targets"][target]
    for key, files in sorted(target_libraries.items()):
        kind = deps["libraries"][key]["type"]
        if kind == "project" or not any(files.get(section) for section in ("native", "runtime", "resources")):
            continue
        name, version = key.split("/")
        if kind == "runtimepack":
            name = name.removeprefix("runtimepack.")
            runtime_packs.append(name)
        package_dir = Path(name.lower()) / version.lower()
        folder = next((p for root in assets["packageFolders"] if (p := Path(root) / package_dir).is_dir()), None)
        if folder is None:
            raise ValueError(f"Missing restored package for {key}")

        metadata = ET.parse(folder / f"{name.lower()}.nuspec").getroot().find("{*}metadata")
        repository = metadata.find("{*}repository")
        source_files = SOURCE_NOTICES.get(repository.get("commit") if repository is not None else None, [])
        license_element = metadata.find("{*}license")
        declared_license = license_element.text if license_element is not None else "See notices"
        if name in SQLITE_PCL_RAW_2_1_13 and version == "2.1.13" and declared_license == "Apache-2.0":
            source_files = ["SQLitePCLRaw-LICENSE.txt"]
        # These exact MIT packages omit both the license file and source commit.
        # Use the pinned source notices from the AD-06 dependency inventory.
        pdf_source_files = []
        if (name in {"PDFsharp", "PDFsharp-MigraDoc"} and version == "6.2.4"
                and declared_license == "MIT" and repository is not None
                and repository.get("url") == "https://github.com/empira/PDFsharp"):
            pdf_source_files = ["PDFsharp-MIT.txt", "BigGustave-Unlicense.txt"]
        bundled = sorted(path for path in folder.iterdir()
                         if path.is_file() and any(word in path.name.lower() for word in ("notice", "license", "copying")))
        if not (bundled or source_files or pdf_source_files):
            raise ValueError(f"Missing license for {key}")
        copied = []
        for path in bundled:
            destination = notices / f"{name}-{version}" / path.name
            destination.parent.mkdir(exist_ok=True)
            shutil.copyfile(path, destination)
            copied.append(destination.relative_to(notices).as_posix())
        for filename in source_files:
            shutil.copyfile(SPIKE / "notices" / filename, notices / filename)
            copied.append(filename)
        for filename in pdf_source_files:
            shutil.copyfile(PDF_NOTICES / filename, notices / filename)
            copied.append(filename)
        if inventory:
            digest = (folder / f"{name.lower()}.{version.lower()}.nupkg.sha512").read_text(encoding="ascii").strip()
            dependencies.append({
                "id": name,
                "version": version,
                "type": kind,
                "nugetContentSha512": digest,
                "license": declared_license,
                "licenseUrl": metadata.findtext("{*}licenseUrl"),
                "source": repository.attrib if repository is not None else None,
                "notices": list(copied),
                "nativeAssets": sorted(files.get("native", {})),
            })
        copyright_text = metadata.findtext("{*}copyright")
        if copyright_text:
            copied.append(copyright_text)
        if name == "SQLitePCLRaw.lib.e_sqlite3":
            copied.append("SQLite source and public-domain notice: https://sqlite.org/copyright.html")
        index.append(f"{name} {version} ({declared_license})\n  " + "\n  ".join(copied))
    if deployment_mode == "self-contained" and not runtime_packs:
        raise ValueError("The publish folder must contain a self-contained runtime")
    apphost_notice = ""
    if deployment_mode == "framework-dependent":
        # The generated executable still redistributes the .NET apphost. Keep
        # the repository's pinned source notice without inventing a runtimepack
        # dependency or claiming that the shared runtime is in this package.
        shutil.copyfile(SPIKE / "notices/dotnet-LICENSE.txt", notices / "dotnet-LICENSE.txt")
        apphost_notice = "\n\n.NET apphost (generated executable; shared runtime not bundled)\n  dotnet-LICENSE.txt"
    (notices / "INDEX.txt").write_text(target + "\n\n" + "\n\n".join(index) + apphost_notice + "\n", encoding="utf-8", newline="\n")
    if inventory:
        manifest = {
            "schemaVersion": 1,
            "runtimeTarget": target,
            "dependencies": dependencies,
        }
        if deployment_mode == "framework-dependent":
            manifest["deploymentMode"] = deployment_mode
            manifest["appHostNotice"] = "dotnet-LICENSE.txt"
        (notices / "INVENTORY.json").write_text(json.dumps(manifest, indent=2) + "\n", encoding="utf-8", newline="\n")
    detail = f"including {', '.join(runtime_packs)}" if runtime_packs else "(framework-dependent, shared runtime not bundled)"
    print(f"Collected notices for {len(index)} published packages {detail}")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("publish", type=Path)
    parser.add_argument("--project", type=Path, default=SPIKE / "GridLookupDock.Spike/GridLookupDock.Spike.csproj")
    parser.add_argument("--inventory", action="store_true")
    parser.add_argument("--deployment-mode", choices=DEPLOYMENT_MODES, default="self-contained")
    options = parser.parse_args()
    collect(options.publish, options.project, inventory=options.inventory, deployment_mode=options.deployment_mode)
