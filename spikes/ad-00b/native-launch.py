"""Qualify one published, idle native window. Run from the source checkout used to publish it."""
import argparse
import gzip
import hashlib
import json
import math
import os
from pathlib import Path
import stat
import subprocess
import tarfile
import tempfile
import zlib
from uuid import UUID

ROOT = Path(__file__).resolve().parents[2]
SPIKE = Path("spikes/ad-00b")
FULL_NAME = "Avalonia.Controls.DataGrid, Version=12.2.0.0, Culture=neutral, PublicKeyToken=c8d484a7012f9a8b"
RID_ARCH = {"win-x64": "X64", "linux-x64": "X64", "osx-arm64": "Arm64"}


def require(condition, message):
    if not condition:
        raise ValueError(message)


def positive(value):
    return type(value) in (float, int) and math.isfinite(value) and value > 0


def validate(data, rid, renderer, culture, commit, patch_version, dll_hash):
    require(isinstance(data, dict), "Expected a native receipt object")
    counts = ("schemaVersion", "totalRows", "totalColumns", "logicalRows", "firstSlot", "lastSlot",
              "surfaceCount", "renderPlanCount", "visualRows", "displayedRowControls", "recycledRows",
              "ownedRows", "ownedCells", "populatedCells", "compatibilityCells", "visualCells")
    for key in counts:
        require(type(data.get(key)) is int and data[key] >= 0, f"Invalid count: {key}")
    expected = {"schemaVersion": 1, "scenario": "native-launch", "outcome": "PASS", "error": None,
                "totalRows": 10000, "totalColumns": 40, "runtimeIdentifier": rid, "processArchitecture": RID_ARCH[rid],
                "requestedMode": renderer.capitalize(), "editorCulture": culture, "editor": None}
    for key, value in expected.items():
        require(key in data and data[key] == value, f"Expected {key}={value!r}, got {data.get(key)!r}")
    for key in ("os", "runtime"):
        require(isinstance(data.get(key), str) and data[key].strip(), f"Missing {key}")
    require(data.get("fallback") is False and type(data.get("rowless")) is bool, "Fallback or invalid row backend")
    for key, fields in (("viewport", ("width", "height")), ("extent", ("width", "height")),
                        ("window", ("width", "height", "renderScaling"))):
        require(isinstance(data.get(key), dict) and all(positive(data[key].get(f)) for f in fields), f"Invalid {key}")
    require(positive(data.get("cellsWidth")), "Invalid cells viewport width")
    require(all(data["extent"][axis] > data["viewport"][axis] for axis in ("width", "height")),
            "The fixture must scroll in both dimensions")
    # This is an idle startup receipt. Neither axis has been scrolled yet.
    offset = data.get("offset")
    require(isinstance(offset, dict) and all(type(offset.get(axis)) in (int, float) and offset[axis] == 0
                                             for axis in ("x", "y")), "Invalid initial scroll offset")
    rows = data["logicalRows"]
    # The origin is fixed. Allow 1 DIP of edge rounding and up to two extra display slots.
    height = data["viewport"]["height"]
    require(rows * 32 >= height - 1 and 0 < rows <= math.ceil(height / 32) + 2 and rows < 10000
            and data["firstSlot"] == 0 and data["lastSlot"] == rows - 1, "Invalid initial visible slots")
    for key in ("firstLineId", "lastLineId"):
        require(isinstance(data.get(key), str) and UUID(data[key]).int != 0, f"Missing {key}")
    require(rows == 1 or data["firstLineId"] != data["lastLineId"], "Distinct slots must identify distinct lines")
    columns = data.get("visibleColumns")
    require(isinstance(columns, list) and 0 < len(columns) < 40
            and all(type(column) is int for column in columns)
            and columns == list(range(len(columns))), "Invalid initial visible column indices")
    # The first five fixed widths total 600 DIP. Each remaining column is 120 DIP.
    widths = (120, 100, 130, 150, 100) + (120,) * 35
    # With no row headers, scrollbar/layout rounding can alter the edge but cannot displace a whole column.
    require(abs(data["cellsWidth"] - data["viewport"]["width"]) < min(widths),
            "Cells and presenter viewport widths disagree by a full column")
    end = sum(widths[:len(columns)])
    start = end - widths[len(columns) - 1]
    require(start <= data["cellsWidth"] + 1 and end >= data["cellsWidth"] - 1,
            "Visible column prefix does not cover the initial cells viewport")
    require(data["populatedCells"] <= data["ownedCells"] and data["compatibilityCells"] == 0, "Invalid idle cells")
    # Budget against the full client, allowing initial Dock layout/overscan beyond the smaller grid viewport.
    row_budget = math.ceil(data["window"]["height"] / 32) + 2
    require(max(data["visualRows"], data["displayedRowControls"], data["recycledRows"]) <= data["ownedRows"] <= row_budget,
            "Unbounded or inconsistent materialized rows")
    if renderer == "virtualized":
        require(data.get("effectiveBackend") == "VirtualSurface" and data["surfaceCount"] == 1
                and len(columns) <= data["renderPlanCount"] <= len(columns) + 1, "Surface/plans missing")
        require(data["ownedCells"] == data["visualCells"] == 0, "Surface owns idle cell controls")
        require(data["displayedRowControls"] == (0 if data["rowless"] else rows), "Inconsistent surface row backend")
    else:
        require(data.get("effectiveBackend") == "Nested" and data["rowless"] is False and data["surfaceCount"] == 0
                and data["displayedRowControls"] == rows and data["populatedCells"] >= rows * 40
                and data["visualCells"] >= rows * 40, "Expected populated Nested rows")
    assembly = data.get("assembly")
    require(isinstance(assembly, dict) and assembly.get("fullName") == FULL_NAME
            and assembly.get("informationalVersion") == f"{patch_version}+{commit}"
            and assembly.get("sha256") == dll_hash, "Loaded assembly identity does not match this checkout/package")


def sha256(stream):
    digest = hashlib.sha256()
    for block in iter(lambda: stream.read(1 << 20), b""):
        digest.update(block)
    return digest.hexdigest()


def file_hash(path):
    with path.open("rb") as stream:
        return sha256(stream)


def executable_name():
    return "GridLookupDock.Spike.exe" if os.name == "nt" else "GridLookupDock.Spike"


def require_clean_source(root):
    changed = subprocess.check_output(["git", "status", "--porcelain", "--untracked-files=all"],
                                      cwd=root, text=True)
    require(not changed.strip(), "Use a clean verification worktree or commit and rebuild the reviewed changes")


def archive_hashes(package, archive, required_files):
    # Compare without extracting. Links and special filesystem objects are outside this publish format.
    entries = {}
    for path in (package, *package.rglob("*")):
        name = path.relative_to(package).as_posix()
        attributes = path.lstat()
        require(stat.S_ISREG(attributes.st_mode) or stat.S_ISDIR(attributes.st_mode), f"Unsupported publish entry: {name}")
        require(not getattr(attributes, "st_file_attributes", 0) & stat.FILE_ATTRIBUTE_REPARSE_POINT,
                f"Reparse point in published package: {name}")
        entries[name] = attributes
    seen = set()
    hashes = {}
    with gzip.open(archive, "rb") as decoded, tarfile.open(fileobj=decoded, mode="r|", bufsize=tarfile.BLOCKSIZE) as tar:
        for member in tar:
            name = member.name.removeprefix("./")
            if name == "" and member.name == "./":
                name = "."
            require(name == "." or (":" not in name and "\\" not in name and
                    all(part not in ("", ".", "..") for part in name.split("/"))), f"Unsafe archive path: {member.name}")
            require(name in entries and name not in seen, f"Unexpected or duplicate archive entry: {name}")
            seen.add(name)
            mode = entries[name].st_mode
            if os.name != "nt":
                require(stat.S_IMODE(member.mode) == stat.S_IMODE(mode), f"Archive permissions differ: {name}")
            if stat.S_ISDIR(mode):
                require(member.isdir(), f"Expected archive directory: {name}")
                continue
            require(member.type in (tarfile.REGTYPE, tarfile.AREGTYPE), f"Expected regular archive file: {name}")
            digest = file_hash(package / name)
            with tar.extractfile(member) as stream:
                require(sha256(stream) == digest, f"Package/archive content differs: {name}")
            hashes[name] = digest
        # Consume the entire gzip stream so its trailer (CRC and original size) is verified.
        # The tar reader uses single 512-byte blocks; only tar padding may remain after logical EOF.
        while padding := decoded.read(1 << 20):
            require(not padding.strip(b"\0"), "Unexpected data after the tar terminator")
    # tar -C package . includes the entire published directory tree, including empty subdirectories.
    missing = entries.keys() - seen - {"."}
    require(not missing, f"Archive entries missing from publish tree: {sorted(missing)}")
    require(set(required_files) <= hashes.keys(), "Published package is missing its launcher, DLLs or notices")
    return hashes


def provenance(package, archive):
    require_clean_source(ROOT)
    grid_manifest = SPIKE / "ProDataGrid.Patched/upstream.json"
    grid = json.loads((ROOT / grid_manifest).read_bytes())
    # Hash the tracked inputs, excluding incidental or copied output under artifacts.
    inputs = subprocess.check_output(["git", "ls-files", "*packages.lock.json"], cwd=ROOT, text=True).splitlines()
    hashes = {str(name): file_hash(ROOT / name) for name in [*inputs, "NuGet.config", "global.json", grid_manifest.as_posix()]}
    binaries = [executable_name(), "GridLookupDock.Spike.dll", "Avalonia.Controls.DataGrid.dll",
                "third-party-notices/INDEX.txt"]
    binaries.extend("third-party-notices/" + name for name in grid["notices"])
    package_hashes = archive_hashes(package, archive, binaries)
    for name, digest in grid["notices"].items():
        require(package_hashes["third-party-notices/" + name] == digest, f"Wrong grid notice: {name}")
    commit = subprocess.check_output(["git", "rev-parse", "HEAD"], cwd=ROOT, text=True).strip()
    sdk = subprocess.check_output(["dotnet", "--version"], cwd=ROOT, text=True).strip()
    require(sdk == json.loads((ROOT / "global.json").read_bytes())["sdk"]["version"], "Active SDK differs from pin")
    return {"clientCommit": commit, "sdk": sdk, "backendCommit": json.loads((ROOT / "backend-contract.lock.json").read_bytes())["source"]["commit"],
            "gridUpstreamCommit": grid["commit"], "gridPatchVersion": grid["patchVersion"], "effectiveSourceSha256": grid["effectiveSha256"],
            "inputSha256": hashes, "packageFileSha256": package_hashes, "archive": archive.name, "archiveSha256": file_hash(archive)}


def launch(package, report, renderer, culture):
    package, report = package.resolve(), report.resolve()
    report.parent.mkdir(parents=True, exist_ok=True)
    report.unlink(missing_ok=True)
    command = [str(package / executable_name()), "--renderer", renderer, "--editor-culture", culture,
               "--native-probe", str(report)]
    with tempfile.TemporaryDirectory() as work, report.with_suffix(".stdout.log").open("w") as stdout, \
            report.with_suffix(".stderr.log").open("w") as stderr:
        try:
            process = subprocess.run(command, cwd=work, timeout=90, stdout=stdout, stderr=stderr)
        except subprocess.TimeoutExpired as error:
            raise ValueError(f"Native process timed out. Last available observation: {report}") from error
    require(process.returncode == 0, f"Native process exited {process.returncode}. Inspect {report} and stderr")
    require(report.is_file(), f"Native process did not create {report}")
    return json.loads(report.read_bytes())


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--package", type=Path, required=True)
    parser.add_argument("--archive", type=Path, required=True, help="tar.gz of the published directory including notices")
    parser.add_argument("--rid", choices=RID_ARCH, required=True)
    parser.add_argument("--renderer", choices=("virtualized", "nested"), required=True)
    parser.add_argument("--editor-culture", choices=("vi-VN", "en-US"), default="vi-VN")
    parser.add_argument("--report", type=Path, required=True, help="raw observation; sibling .result.json records qualification")
    args = parser.parse_args()
    report = args.report.resolve()
    if report.suffix != ".json" or report.is_relative_to(args.package.resolve()) or report == args.archive.resolve():
        parser.error("--report must be a JSON evidence path outside the package and archive")
    report.parent.mkdir(parents=True, exist_ok=True)
    result = report.with_suffix(".result.json")
    result.unlink(missing_ok=True)
    report.unlink(missing_ok=True)
    qualification = {"outcome": "ERROR", "report": report.name, "rid": args.rid, "renderer": args.renderer,
                     "editorCulture": args.editor_culture}
    try:
        metadata = provenance(args.package.resolve(), args.archive.resolve())
        qualification["provenance"] = metadata
        data = launch(args.package, report, args.renderer, args.editor_culture)
        validate(data, args.rid, args.renderer, args.editor_culture, metadata["clientCommit"], metadata["gridPatchVersion"],
                 metadata["packageFileSha256"]["Avalonia.Controls.DataGrid.dll"])
        qualification["outcome"] = "PASS"
    except (EOFError, OSError, ValueError, zlib.error, subprocess.SubprocessError, tarfile.TarError) as error:
        qualification["error"] = str(error)
        raise SystemExit(str(error)) from error
    finally:
        if report.is_file():
            qualification["reportSha256"] = file_hash(report)
        result.write_text(json.dumps(qualification, indent=2) + "\n", encoding="utf-8")
    print(f"PASS {args.rid} {args.renderer} {args.editor_culture}: {result}")


if __name__ == "__main__":
    main()
