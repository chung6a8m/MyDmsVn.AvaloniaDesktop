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
GRID_PACKAGE = "ProDataGrid"
GRID_VERSION = "12.2.0"
GRID_UPSTREAM_COMMIT = "8ea600f0659664a1ec572716a261f6c349a02de4"
GRID_DLL = "Avalonia.Controls.DataGrid.dll"
CLIENT_DLL = "GridLookupDock.Spike.dll"
# The net10.0 asset from the official locked NuGet package. The same DLL is used for each RID.
GRID_DLL_SHA256 = "c7f760d15cc6af7fc4a787a3259558e589898fbfe0d64bb8f88d657bba68eeab"
GRID_NOTICES = ("ProDataGrid-licence.txt", "ProDataGrid-licence-avalonia.txt")
FIXTURE_WIDTHS = {
    "sales": (120, 100, 130, 150, 100, 140, 580, 180),
    "stress": (120, 100, 130, 150, 100) + (120,) * 35,
}


def require(condition, message):
    if not condition:
        raise ValueError(message)


def positive(value):
    return type(value) in (float, int) and math.isfinite(value) and value > 0


def validate(data, rid, culture, fixture, total_rows, dll_hash, *, client_commit, client_dll_hash):
    require(isinstance(data, dict), "Expected a native receipt object")
    widths = FIXTURE_WIDTHS[fixture]
    column_count = len(widths)
    counts = ("schemaVersion", "totalRows", "totalColumns", "logicalRows", "firstSlot", "lastSlot",
              "surfaceCount", "renderPlanCount", "visualRows", "displayedRowControls", "recycledRows",
              "ownedRows", "ownedCells", "populatedCells", "compatibilityCells", "visualCells")
    for key in counts:
        require(type(data.get(key)) is int and data[key] >= 0, f"Invalid count: {key}")
    expected = {"schemaVersion": 1, "scenario": "native-launch", "outcome": "PASS", "error": None,
                "fixture": fixture.capitalize(), "totalRows": total_rows, "totalColumns": column_count,
                "runtimeIdentifier": rid, "processArchitecture": RID_ARCH[rid], "editorCulture": culture,
                "requestedMode": "Nested", "effectiveBackend": "Nested", "editor": None}
    for key, value in expected.items():
        require(key in data and data[key] == value, f"Expected {key}={value!r}, got {data.get(key)!r}")
    for key in ("os", "runtime"):
        require(isinstance(data.get(key), str) and data[key].strip(), f"Missing {key}")
    require(data.get("fallback") is False and data.get("rowless") is False
            and data["surfaceCount"] == data["renderPlanCount"] == 0, "Expected the retained Nested backend")
    for key, fields in (("viewport", ("width", "height")), ("extent", ("width", "height")),
                        ("window", ("width", "height", "renderScaling"))):
        require(isinstance(data.get(key), dict) and all(positive(data[key].get(f)) for f in fields), f"Invalid {key}")
    require(positive(data.get("cellsWidth")), "Invalid cells viewport width")
    # Idle startup begins at the first row and column. Content that fits may have a smaller extent than the viewport.
    offset = data.get("offset")
    require(isinstance(offset, dict) and all(type(offset.get(axis)) in (int, float) and offset[axis] == 0
                                             for axis in ("x", "y")), "Invalid initial scroll offset")
    rows = data["logicalRows"]
    height = data["viewport"]["height"]
    require(0 < rows <= min(total_rows, math.ceil(height / 32) + 2)
            and (rows == total_rows or rows * 32 >= height - 1)
            and data["firstSlot"] == 0 and data["lastSlot"] == rows - 1, "Invalid initial visible slots")
    require(rows == total_rows or data["extent"]["height"] > height, "Missing vertical scroll extent")
    for key in ("firstLineId", "lastLineId"):
        require(isinstance(data.get(key), str) and UUID(data[key]).int != 0, f"Missing {key}")
    require((data["firstLineId"] == data["lastLineId"]) == (rows == 1), "Visible slots do not match line identities")
    columns = data.get("visibleColumns")
    require(isinstance(columns, list) and 0 < len(columns) <= column_count
            and all(type(column) is int for column in columns)
            and columns == list(range(len(columns))), "Invalid initial visible column indices")
    width = data["viewport"]["width"]
    require(len(columns) == column_count or data["extent"]["width"] > width, "Missing horizontal scroll extent")
    # A layout rounding difference cannot displace a full column.
    require(abs(data["cellsWidth"] - width) < min(widths), "Cells and presenter viewport widths disagree by a full column")
    end = sum(widths[:len(columns)])
    start = end - widths[len(columns) - 1]
    require(start <= data["cellsWidth"] + 1 and (len(columns) == column_count or end >= data["cellsWidth"] - 1),
            "Visible column prefix does not cover the initial cells viewport")
    # Budget against the full client to permit initial Dock layout/overscan beyond the grid viewport.
    row_budget = math.ceil(data["window"]["height"] / 32) + 2
    require(max(data["visualRows"], data["displayedRowControls"], data["recycledRows"]) <= data["ownedRows"] <= row_budget,
            "Unbounded or inconsistent materialized rows")
    require(data["displayedRowControls"] == rows and data["compatibilityCells"] == 0
            and rows * column_count <= min(data["populatedCells"], data["visualCells"])
            and max(data["populatedCells"], data["visualCells"]) <= data["ownedCells"],
            "Expected populated and attached Nested cells")
    assembly = data.get("assembly")
    require(isinstance(assembly, dict) and assembly.get("fullName") == FULL_NAME
            and assembly.get("informationalVersion") == f"{GRID_VERSION}+{GRID_UPSTREAM_COMMIT}"
            and assembly.get("sha256") == dll_hash == GRID_DLL_SHA256,
            "Loaded grid does not match the archived official ProDataGrid DLL")
    client = data.get("clientAssembly")
    require(isinstance(client, dict) and isinstance(client.get("fullName"), str)
            and client["fullName"].startswith("GridLookupDock.Spike, Version="), "Missing or invalid client assembly")
    version = client.get("informationalVersion")
    # The .NET SDK appends the revision as the final SemVer build metadata identifier.
    require(isinstance(version, str) and version.partition("+")[2].rsplit(".", 1)[-1] == client_commit,
            "Loaded client source revision does not match this checkout")
    require(client.get("sha256") == client_dll_hash, "Loaded client does not match its archived DLL")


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
    locks = subprocess.check_output(["git", "ls-files", "*packages.lock.json"], cwd=ROOT, text=True).splitlines()
    inputs = [*locks, "NuGet.config", "global.json", "backend-contract.lock.json",
              (SPIKE / "GridLookupDock.Spike/GridLookupDock.Spike.csproj").as_posix()]
    hashes = {name: file_hash(ROOT / name) for name in inputs}
    binaries = [executable_name(), CLIENT_DLL, GRID_DLL, "third-party-notices/INDEX.txt",
                *("third-party-notices/" + name for name in GRID_NOTICES)]
    package_hashes = archive_hashes(package, archive, binaries)
    require(package_hashes[GRID_DLL] == GRID_DLL_SHA256, "The package must contain the official ProDataGrid DLL")
    for name in GRID_NOTICES:
        require(package_hashes["third-party-notices/" + name] == file_hash(ROOT / SPIKE / "notices" / name),
                f"Wrong grid notice: {name}")
    commit = subprocess.check_output(["git", "rev-parse", "HEAD"], cwd=ROOT, text=True).strip()
    sdk = subprocess.check_output(["dotnet", "--version"], cwd=ROOT, text=True).strip()
    require(sdk == json.loads((ROOT / "global.json").read_bytes())["sdk"]["version"], "Active SDK differs from pin")
    backend = json.loads((ROOT / "backend-contract.lock.json").read_bytes())["source"]["commit"]
    return {"clientCommit": commit, "sdk": sdk, "backendCommit": backend,
            "gridPackage": GRID_PACKAGE, "gridPackageVersion": GRID_VERSION, "gridUpstreamCommit": GRID_UPSTREAM_COMMIT,
            "inputSha256": hashes, "packageFileSha256": package_hashes, "archive": archive.name, "archiveSha256": file_hash(archive)}


def launch(package, report, culture, fixture, rows):
    package, report = package.resolve(), report.resolve()
    report.parent.mkdir(parents=True, exist_ok=True)
    report.unlink(missing_ok=True)
    command = [str(package / executable_name()), "--renderer", "nested", "--editor-culture", culture,
               "--fixture", fixture, "--rows", str(rows), "--native-probe", str(report)]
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
    parser.add_argument("--renderer", choices=("nested",), default="nested")
    parser.add_argument("--editor-culture", choices=("vi-VN", "en-US"), default="vi-VN")
    parser.add_argument("--fixture", choices=FIXTURE_WIDTHS, default="sales")
    parser.add_argument("--rows", type=int, default=10000, help="number of rows in the primary document, 1 through 10000")
    parser.add_argument("--report", type=Path, required=True, help="raw observation; sibling .result.json records qualification")
    args = parser.parse_args()
    if not 1 <= args.rows <= 10000:
        parser.error("--rows must be an integer from 1 through 10000")
    report = args.report.resolve()
    if report.suffix != ".json" or report.is_relative_to(args.package.resolve()) or report == args.archive.resolve():
        parser.error("--report must be a JSON evidence path outside the package and archive")
    report.parent.mkdir(parents=True, exist_ok=True)
    result = report.with_suffix(".result.json")
    result.unlink(missing_ok=True)
    report.unlink(missing_ok=True)
    qualification = {"outcome": "ERROR", "report": report.name, "rid": args.rid, "renderer": args.renderer,
                     "editorCulture": args.editor_culture, "fixture": args.fixture, "rows": args.rows}
    try:
        metadata = provenance(args.package.resolve(), args.archive.resolve())
        qualification["provenance"] = metadata
        data = launch(args.package, report, args.editor_culture, args.fixture, args.rows)
        packaged = metadata["packageFileSha256"]
        validate(data, args.rid, args.editor_culture, args.fixture, args.rows, packaged[GRID_DLL],
                 client_commit=metadata["clientCommit"], client_dll_hash=packaged[CLIENT_DLL])
        qualification["outcome"] = "PASS"
    except (EOFError, OSError, ValueError, zlib.error, subprocess.SubprocessError, tarfile.TarError) as error:
        qualification["error"] = str(error)
        raise SystemExit(str(error)) from error
    finally:
        if report.is_file():
            qualification["reportSha256"] = file_hash(report)
        result.write_text(json.dumps(qualification, indent=2) + "\n", encoding="utf-8", newline="\n")
    print(f"PASS {args.rid} {args.renderer} {args.fixture} {args.rows} rows {args.editor_culture}: {result}")


if __name__ == "__main__":
    main()
