"""LaptopNative task router. PowerShell entry points pass only structured task inputs."""

import argparse
from contextlib import ExitStack
from datetime import datetime, timezone
import hashlib
import json
import os
from pathlib import Path
import platform
import re
import stat
import subprocess
import sys
import time
import uuid

ROOT = Path(__file__).resolve().parents[2]
PROJECTS = {
    "Runtime": ROOT / "src/MyDmsVn.AvaloniaDesktop/MyDmsVn.AvaloniaDesktop.csproj",
    "Spike": ROOT / "spikes/ad-00b/GridLookupDock.Spike/GridLookupDock.Spike.csproj",
}
SOLUTION = ROOT / "MyDmsVn.AvaloniaDesktop.slnx"
HOST = Path("src/MyDmsVn.Server.AspNetCoreHost")
PROVIDER_GRAPH = Path("scripts/dev/LaptopNative.HostGraph.targets")
PROFILE = Path("Properties/PublishProfiles/LaptopWinX64.pubxml")
HOST_LOCK = "packages.laptop-win-x64.lock.json"
MODE = "LaptopNative"
SHA = re.compile(r"[0-9a-f]{40}")
HEX = re.compile(r"[0-9a-f]{64}")
FIXTURE = "schema13-live"
SMOKE_STEPS = ("Publish", "Create", "Migrate", "Seed", "Verify", "Start", "LoginAndRead",
               "CreateSalesDraft", "Oracle", "Restart", "OracleAfterRestart", "Stop")
PROVIDER_BLOCKERS = {
    "PrivateConfigRequired", "PrivateConfigInvalid", "PrivateAclRequired", "PrivateSecretFileRequired",
    "SmokePrivateFilesRequired", "CertificateFileRequired", "CertificatePasswordFileRequired",
    "CertificateInvalid", "CertificateExpired", "CertificateNotYetValid",
    "CertificateOriginMismatch", "CertificateNotTrusted", "PinnedHostNativeAuditUnsupported",
    "DatabasePurposeMismatch", "FixtureSelectionInvalid", "ConfigPinMismatch",
    "SqlTlsPolicyScopeRefused", "Sql2017DeveloperRequired", "HostSdkUnavailable",
    "SourceShaMismatch", "ToolsShaMismatch", "SourceCheckoutDirty", "ToolsCheckoutDirty",
    "RuntimeConnectionFileRequired", "VerifiedSqlTlsAndCatalogRequired",
}


class Blocked(ValueError):
    """An unmet prerequisite prevented the requested operation."""


def arguments(argv):
    parser = argparse.ArgumentParser(description=__doc__, allow_abbrev=False)
    parser.add_argument("--execution-mode", choices=[MODE], required=True)
    parser.add_argument("--task", choices=["Build", "Publish", "OpenApi", "Live"], required=True)
    parser.add_argument("--output-path", type=Path, required=True)
    parser.add_argument("--project", choices=["Solution", *PROJECTS, "Host"])
    parser.add_argument("--backend-source-path", type=Path)
    parser.add_argument("--backend-tools-path", type=Path)
    parser.add_argument("--backend-tools-sha")
    parser.add_argument("--config-path", type=Path)
    parser.add_argument("--scenario", choices=["SalesDraft"])
    parser.add_argument("--prepare-fixture", action="store_true")
    parser.add_argument("--allow-encrypted-loopback", action="store_true")
    parser.add_argument("--native-smoke", action="store_true")
    args = parser.parse_args(argv)
    if args.task == "Build" and args.project not in (None, "Solution", *PROJECTS):
        parser.error("Build supports Solution, Runtime or Spike")
    if args.task == "Publish" and args.project not in (*PROJECTS, "Host"):
        parser.error("Publish requires Runtime, Spike or Host")
    if args.task in ("OpenApi", "Live") and args.project:
        parser.error("Project is only accepted for Build or Publish")
    if args.native_smoke and (args.task, args.project) != ("Publish", "Runtime"):
        parser.error("NativeSmoke requires Publish Runtime")
    if args.task != "Live" and (args.config_path or args.scenario or args.prepare_fixture
                                or args.allow_encrypted_loopback):
        parser.error("ConfigPath, Scenario, PrepareFixture and AllowEncryptedLoopback are only accepted for Live")
    if args.task != "Live" and args.project != "Host" and (args.backend_tools_path or args.backend_tools_sha):
        parser.error("Backend tooling is only accepted for Publish Host or Live")
    if args.task == "Build" or (args.task == "Publish" and args.project in PROJECTS):
        if args.backend_source_path:
            parser.error("This task does not accept a Backend source path")
    return args


def sha256(path):
    with path.open("rb") as stream:
        return hashlib.file_digest(stream, "sha256").hexdigest()


def unique_fields(pairs):
    data = {}
    for key, value in pairs:
        if key in data:
            raise ValueError("Duplicate JSON field")
        data[key] = value
    return data


def read_json(path):
    with path.open(encoding="utf-8-sig") as stream:
        return json.load(stream, object_pairs_hook=unique_fields)


def safe_path(path):
    path = Path(os.path.abspath(path))
    for entry in (*reversed(path.parents), path):
        try:
            info = entry.lstat()
        except FileNotFoundError:
            continue
        if stat.S_ISLNK(info.st_mode) or getattr(info, "st_file_attributes", 0) & stat.FILE_ATTRIBUTE_REPARSE_POINT:
            raise Blocked("Reparse points are not allowed in LaptopNative paths")
    return path


def inventory(folder):
    safe_path(folder)
    files = []
    for path in sorted(folder.rglob("*")):
        info = path.lstat()
        if stat.S_ISLNK(info.st_mode) or getattr(info, "st_file_attributes", 0) & stat.FILE_ATTRIBUTE_REPARSE_POINT:
            raise ValueError("Artifact inventory contains a reparse point")
        if stat.S_ISREG(info.st_mode):
            files.append({"path": path.relative_to(folder).as_posix(),
                          "bytes": info.st_size, "sha256": sha256(path)})
    if not files:
        raise ValueError("Artifact inventory is empty")
    return files


def check_inventory(folder, declared):
    if inventory(folder) != sorted(declared, key=lambda item: Path(item["path"])):
        raise ValueError("Artifact inventory mismatch")


class Runner:
    """Record direct subprocess invocations. Never retain private provider stdout."""

    def __init__(self, output, receipt, run=subprocess.run):
        self.output = output
        self.receipt = receipt
        self.run = run
        self.child_env = dict(os.environ)
        for key in list(self.child_env):
            if key.upper().startswith(("GIT_", "DOTNET_ROOT")):
                del self.child_env[key]

    def call(self, name, argv, *, cwd=ROOT, private=False, accepted=(0,)):
        argv = tuple(map(str, argv))
        safe_args = list(argv)
        if "-ConfigPath" in argv:
            safe_args[safe_args.index("-ConfigPath") + 1] = "<private-config>"
        record = {"name": name, "argv": safe_args, "cwd": str(cwd), "exitCode": None}
        self.receipt["commands"].append(record)
        start = time.monotonic()
        try:
            result = self.run(argv, cwd=cwd, env=self.child_env, stdout=subprocess.PIPE,
                              stderr=subprocess.STDOUT, encoding="utf-8", errors="replace")
        except OSError:
            raise Blocked(f"{name} executable or working directory unavailable") from None
        finally:
            record["seconds"] = round(time.monotonic() - start, 3)
        record["exitCode"] = result.returncode
        if not private:
            log = f"{len(self.receipt['commands']):02d}-{name}.log"
            (self.output / log).write_text(result.stdout, encoding="utf-8", newline="\n")
            record["log"] = log
        if result.returncode not in accepted:
            print(f"{name} exited {result.returncode}", file=sys.stderr)
            if private:
                candidates = set(re.findall(r"\bLaptopNative\.([A-Za-z0-9]+)\b", result.stdout))
                codes = sorted(candidates & PROVIDER_BLOCKERS)
                if codes:
                    raise Blocked(f"{name}: LaptopNative.{codes[0]}")
            raise ValueError(f"{name} failed (exit {result.returncode})")
        return result.stdout.strip()

    def git(self, name, cwd, *args):
        return self.call(name, ("git", "--no-replace-objects", "-C", cwd, *args), cwd=cwd)

    def python(self, name, path, *args):
        return self.call(name, (sys.executable, ROOT / path, *args))

    def provider(self, tools, name, script, args, *, area="dev"):
        entry = safe_path(tools / "scripts" / area / script)
        if not entry.is_file():
            raise Blocked(f"Backend provider entry missing: {script}")
        return self.call(name, ("pwsh.exe", "-NoProfile", "-NonInteractive", "-File", entry,
                                "-ExecutionMode", MODE, *args), cwd=tools, private=True)


def checkout(runner, path, name, expected=None, *, clean=False):
    top = runner.git(f"{name}-root", path, "rev-parse", "--show-toplevel")
    if Path(top).resolve() != path:
        raise Blocked(f"{name} must be an exact Git checkout root")
    sha = runner.git(f"{name}-head", path, "rev-parse", "--verify", "HEAD^{commit}")
    if not SHA.fullmatch(sha) or (expected is not None and sha != expected):
        raise Blocked(f"{name} checkout SHA does not match the selected commit")
    tree = runner.git(f"{name}-tree", path, "rev-parse", "--verify", f"{sha}^{{tree}}")
    status = runner.git(f"{name}-status", path, "status", "--porcelain=v1",
                        "--untracked-files=all", "--ignore-submodules=none")
    if not SHA.fullmatch(tree):
        raise Blocked(f"{name} Git tree unavailable")
    if clean:
        flags = runner.git(f"{name}-index", path, "ls-files", "-v")
        if status or any(line.startswith("S ") or line[:1].islower() for line in flags.splitlines()):
            raise Blocked(f"{name} checkout must be clean with tracked files present")
    return {"sha": sha, "tree": tree, "treeState": "dirty" if status else "clean"}


def build(project, runner):
    target = PROJECTS[project] if project in PROJECTS else SOLUTION
    runner.call("build-restore", ("dotnet", "restore", target, "--locked-mode", "--configfile", ROOT / "NuGet.config"))
    runner.call("client-build", ("dotnet", "build", target, "-c", "Release", "--no-restore"))


def publication_commands(project, package):
    flags = (f"-p:ExecutionMode={MODE}", "-p:PublishProfile=LaptopWinX64", "-p:Configuration=Release",
             "-p:RuntimeIdentifier=win-x64", "-p:SelfContained=false", "-p:PublishTrimmed=false",
             "-p:PublishAot=false", f"-p:PublishDir={package}")
    restore = ("dotnet", "restore", project, "--locked-mode", "-p:SelfContained=false",
               "--configfile", ROOT / "NuGet.config")
    publish = ("dotnet", "publish", project, "--no-restore", *flags)
    return restore, publish, flags


def publish_client(args, runner, client):
    project = PROJECTS[args.project]
    profile = safe_path(project.parent / PROFILE)
    check_user_profile(profile)
    lock = project.parent / "packages.lock.json"
    profile_hash, lock_hash = sha256(profile), sha256(lock)
    package = runner.output / "package"
    restore, publish, flags = publication_commands(project, package)
    props = {
        "ExecutionMode": MODE, "PublishProfile": "LaptopWinX64", "PublishProfileImported": "true",
        "PublishProfileFullPath": None, "WebPublishProfileFile": None, "LaptopNativeClientProfilePath": None,
        "Configuration": "Release", "RuntimeIdentifier": "win-x64", "SelfContained": "false",
        "PublishSelfContained": "false", "PublishTrimmed": "false", "PublishAot": "false",
        "TargetFramework": "net10.0", "UseAppHost": "true", "PublishDir": None, "ProjectAssetsFile": None,
    }
    runner.call("publish-guard", ("dotnet", "msbuild", project, "-nologo",
                                  "-t:ValidateLaptopNativeClientPublication", *flags))
    raw = runner.call("publish-evaluation", ("dotnet", "msbuild", project, "-nologo",
                                             "-getProperty:" + ",".join(props), *flags))
    effective = json.loads(raw, object_pairs_hook=unique_fields)["Properties"]
    for name, expected in props.items():
        if expected is not None and effective[name].lower() != expected.lower():
            raise ValueError(f"Unexpected Client MSBuild property: {name}")
    for name in ("PublishProfileFullPath", "WebPublishProfileFile", "LaptopNativeClientProfilePath"):
        if safe_path(Path(effective[name])) != profile:
            raise ValueError("MSBuild imported a different Client publish profile")
        effective[name] = profile.relative_to(ROOT).as_posix()
    assets = project.parent / "obj/project.assets.json"
    if safe_path(Path(effective["PublishDir"])) != package or safe_path(Path(effective["ProjectAssetsFile"])) != assets:
        raise ValueError("Unexpected Client publish or restore assets path")
    runner.call("publish-restore", restore)
    assets_hash = check_restore_assets(assets, project)
    if package.exists():
        raise ValueError("Client publish destination must be fresh")
    runner.call("client-publish", publish)
    if (sha256(assets), sha256(profile), sha256(lock)) != (assets_hash, profile_hash, lock_hash):
        raise ValueError("Client publication inputs changed during publish")
    runner.python("client-notices", "spikes/ad-00b/package-notices.py", package, "--project", project,
                  "--deployment-mode", "framework-dependent", "--inventory")
    runtime = read_json(package / f"{project.stem}.runtimeconfig.json")["runtimeOptions"]["framework"]
    files = inventory(package)
    runner.receipt["publication"] = {
        "effective": effective, "profileSha256": profile_hash, "lockSha256": lock_hash,
        "restoreAssetsSha256": assets_hash, "files": files, "requiredRuntime": runtime, "actualRuntime": None,
    }
    if args.native_smoke:
        installed = runner.call("installed-runtimes", ("dotnet", "--list-runtimes"))
        required = tuple(map(int, runtime["version"].split(".")))
        if not any(tuple(map(int, version.split("."))) >= required for version in
                   re.findall(r"^Microsoft\.NETCore\.App (10\.0\.\d+) ", installed, re.MULTILINE)):
            raise Blocked("Required .NET 10 shared runtime is unavailable")
        report = runner.output / "native-smoke.json"
        runner.python("native-smoke", "tools/verify-runtime-smoke.py", "--package", package,
                      "--archive", runner.output / "runtime-win-x64.tar.gz", "--report", report,
                      "--rid", "win-x64", "--commit", client["sha"], "--deployment-mode", "framework-dependent")
        native = read_json(report)
        if (native["outcome"] != "PASS" or native["clientCommit"] != client["sha"]
                or native["filesSha256"] != {item["path"]: item["sha256"] for item in files}):
            raise ValueError("Native smoke receipt differs from the verified Client publication")
        runner.receipt["publication"]["actualRuntime"] = native["runtime"]
        runner.receipt["native"] = {"status": "PASS", "passed": 1, "receiptSha256": sha256(report)}


def capture_openapi(runner, source, pin, expected_tree):
    tree = runner.git("openapi-tree", source, "rev-parse", "--verify", f"{pin}^{{tree}}")
    if tree != expected_tree:
        raise Blocked("OpenAPI Backend tree differs from the Client corpus")
    runner.receipt["backendSource"] = {"sha": pin, "tree": tree, "treeState": "archived Git tree"}
    capture = runner.output / "capture"
    runner.python("openapi-capture", "tools/capture-pinned-openapi.py", "--backend-git", source,
                  "--output", capture)
    names = ("v1-native.json", "capture-manifest.json", "build-provenance.json")
    runner.receipt["capture"] = {name: sha256(capture / name) for name in names}


def check_restore_assets(assets, project, expected_hash=None):
    safe_path(assets)
    data = assets.read_bytes()
    digest = hashlib.sha256(data).hexdigest()
    graph = json.loads(data, object_pairs_hook=unique_fields)
    if ("net10.0/win-x64" not in graph["targets"]
            or Path(graph["project"]["restore"]["projectPath"]) != project
            or (expected_hash is not None and digest != expected_hash)):
        raise ValueError("Locked restore assets do not match the required RID, project or receipt")
    return digest


def check_user_profile(profile):
    if safe_path(profile.with_suffix(".pubxml.user")).exists():
        raise Blocked("Remove the per-user publish profile override for reproducible evidence")


def check_host_profile_inputs(source):
    profile = safe_path(source / HOST / PROFILE)
    if not profile.is_file() or not safe_path(source / HOST / HOST_LOCK).is_file():
        raise Blocked("Pinned Backend has no LaptopWinX64 Host profile or lock")
    check_user_profile(profile)


def open_private_config(path):
    """Allow the provider to read the admitted config while preventing replacement."""
    import ctypes
    from ctypes import wintypes
    import msvcrt

    kernel = ctypes.WinDLL("kernel32", use_last_error=True)
    create_file = kernel.CreateFileW
    create_file.argtypes = (wintypes.LPCWSTR, wintypes.DWORD, wintypes.DWORD, wintypes.LPVOID,
                            wintypes.DWORD, wintypes.DWORD, wintypes.HANDLE)
    create_file.restype = wintypes.HANDLE
    # GENERIC_READ, FILE_SHARE_READ only, OPEN_EXISTING, FILE_ATTRIBUTE_NORMAL.
    handle = create_file(str(path), 0x80000000, 0x1, None, 3, 0x80, None)
    if handle == ctypes.c_void_p(-1).value:
        raise ctypes.WinError(ctypes.get_last_error())
    try:
        fd = msvcrt.open_osfhandle(handle, os.O_RDONLY | os.O_BINARY)
    except OSError:
        kernel.CloseHandle.argtypes = (wintypes.HANDLE,)
        kernel.CloseHandle(handle)
        raise
    return os.fdopen(fd, encoding="utf-8-sig")


def check_host_publication(runner, output, source, tools, pin, tools_sha):
    manifest_path = safe_path(output / "publication.json")
    manifest = read_json(manifest_path)
    expected = {
        "schemaVersion": 1, "kind": "MyDmsVn.LaptopNative.Host", "executionMode": MODE,
        "backendSourceSha": pin, "toolsSha": tools_sha,
        "sdk": read_json(source / HOST / "global.json")["sdk"]["version"],
        "profile": "LaptopWinX64", "configuration": "Release", "rid": "win-x64", "selfContained": False,
        "profilePath": (HOST / PROFILE).as_posix(), "lockPath": (HOST / HOST_LOCK).as_posix(),
        "profileSha256": sha256(source / HOST / PROFILE), "lockSha256": sha256(source / HOST / HOST_LOCK),
        "toolsGraphSha256": sha256(tools / PROVIDER_GRAPH),
        "projectGuard": (source / HOST / "LaptopNative.Publish.targets").is_file(),
    }
    if (any(manifest.get(key) != val for key, val in expected.items())
            or manifest.get("selfContained") is not False
            or not HEX.fullmatch(manifest["restoreAssetsSha256"])):
        raise ValueError("Host publication receipt does not match the selected sources or profile")
    check_restore_assets(output / "build/obj/MyDmsVn.Server.AspNetCoreHost/project.assets.json",
                         source / HOST / "MyDmsVn.Server.AspNetCoreHost.csproj", manifest["restoreAssetsSha256"])
    if not safe_path(output / "publication.bin").is_file():
        raise ValueError("Host publication ownership seal missing")
    files = manifest["files"]
    package = output / "host"
    check_inventory(package, files)
    sidecar = safe_path(output / "laptop-verification.json")
    verification = read_json(sidecar)
    manifest_hash = sha256(manifest_path)
    if (verification["publicationSha256"] != manifest_hash or verification["artifacts"] != files
            or verification["backendSourceSha"] != pin or verification["toolsSha"] != tools_sha
            or [(check["scenario"], check["status"], check["exitCode"]) for check in verification["checks"][:2]]
            != [("HostLockedRestore", "PASS", 0), ("HostPublication", "PASS", 0)]):
        raise ValueError("Host publication sidecar disagrees with its manifest")
    runtime = read_json(package / "MyDmsVn.Server.AspNetCoreHost.runtimeconfig.json")["runtimeOptions"]
    if ("includedFrameworks" in runtime or runtime["tfm"] != "net10.0"
            or {framework["name"] for framework in runtime["frameworks"]}
            != {"Microsoft.NETCore.App", "Microsoft.AspNetCore.App"}):
        raise ValueError("Host publication is not framework-dependent")
    runner.receipt["publication"] = manifest | {
        "receiptSha256": manifest_hash, "sidecarSha256": sha256(sidecar),
        "requiredRuntime": runtime["frameworks"], "actualRuntime": None,
    }


def check_fixture_config(config, pin, tools_sha, *, allow_encrypted_loopback=False):
    fixture_id = config.get("fixtureId", "")
    if (config.get("schemaVersion") != 1 or config.get("executionMode") != MODE
            or config.get("backendSourceSha") != pin or config.get("toolsSha") != tools_sha):
        raise Blocked("Private config source, tools or mode does not match the selected run")
    if (config.get("purpose") != "Integration" or config.get("schemaTarget") != 13
            or config.get("fixtureProfile") != FIXTURE or not isinstance(fixture_id, str)
            or not re.fullmatch(r"[0-9a-f]{32}", fixture_id)
            or config.get("expectedSqlDatabaseName") != "MyDmsVn_LaptopIT_" + fixture_id):
        raise Blocked("SalesDraft requires a new owned schema13-live Integration database")
    tls = config.get("sqlTlsMode", "Verified")
    if tls != "Verified" and not (tls == "EncryptedLoopback" and allow_encrypted_loopback):
        raise Blocked("Verified SQL TLS is required unless EncryptedLoopback is explicitly selected for Integration")
    return tls


def check_live_report(runner, output, source, tools, pin, tools_sha, config, tls):
    publication = output / "publication"
    check_host_publication(runner, publication, source, tools, pin, tools_sha)
    report_path = safe_path(output / "laptop-verification.json")
    fixture_path = safe_path(publication / "fixture.json")
    report, fixture = read_json(report_path), read_json(fixture_path)
    fixture_manifest = safe_path(tools / "scripts/dev/fixtures" / (FIXTURE + ".json"))
    fixture_hash = sha256(fixture_manifest)
    for record in (fixture, report):
        if (record["schemaVersion"] != 1 or record["executionMode"] != MODE
                or record["backendSourceSha"] != pin or record["toolsSha"] != tools_sha
                or record["schemaTarget"] != 13):
            raise ValueError("Live receipt source or schema mismatch")
    if (fixture["status"] != "VERIFIED" or fixture["purpose"] != "Integration"
            or fixture["profile"] != FIXTURE or report["fixtureProfile"] != FIXTURE
            or fixture["fixtureId"] != config["fixtureId"] or fixture["httpsOrigin"] != config["httpsOrigin"]
            or fixture["manifestSha256"] != fixture_hash or report["fixtureManifestSha256"] != fixture_hash
            or fixture["publicationSha256"] != runner.receipt["publication"]["receiptSha256"]
            or report["sql"] != fixture["sql"]):
        raise ValueError("Live fixture receipt does not match the selected database or publication")
    sql = fixture["sql"]
    if (sql["fixtureId"] != config["fixtureId"] or sql["originalProfile"] != FIXTURE
            or sql["originalSource"] != pin or sql["sqlTlsMode"] != tls
            or not sql["productVersion"].startswith("14.") or "Developer" not in sql["edition"]
            or sql["compatibility"] != 140 or not HEX.fullmatch(sql["seedSha256"])):
        raise ValueError("Native SQL receipt does not prove the admitted fixture and engine")
    scenarios = report["scenarios"]
    if ([(case["name"], case["status"]) for case in scenarios] != [(name, "PASS") for name in SMOKE_STEPS]
            or report["passed"] != len(SMOKE_STEPS) or report["failed"] != 0 or report["notRun"] != 0):
        raise ValueError("Backend smoke did not pass the complete Lifecycle and Oracle scenario set")
    grants = publication / "grants"
    for name in ("Provision-MyDmsVnWebPrincipals.sql", "Provision-MyDmsVnDesktopApiGrants.sql"):
        if sha256(safe_path(grants / name)) != sha256(source / "deployment/sql" / name):
            raise ValueError("Native SQL grant script differs from the pinned source")
    runner.receipt["sql"] = {
        "status": "PASS", "schemaTarget": 13, "fixtureProfile": FIXTURE, "fixtureManifestSha256": fixture_hash,
        "productVersion": sql["productVersion"], "edition": sql["edition"], "compatibility": sql["compatibility"],
        "tls": sql["sqlTlsMode"], "seedSha256": sql["seedSha256"],
        "identityVerifiedByProvider": True, "roleChecks": ["runtime admission", "migration", "SELECT-only oracle"],
        "fixtureReceiptSha256": sha256(fixture_path), "providerSmokeSha256": sha256(report_path),
        "migratorFiles": inventory(publication / "migrator"), "grantFiles": inventory(grants),
        "scenarios": list(SMOKE_STEPS), "passed": len(SMOKE_STEPS), "failed": 0, "notRun": 0,
    }


def record_provider_progress(sql, output, pin, tools_sha):
    """Keep observed step outcomes without treating an incomplete run as a pass."""
    try:
        path = safe_path(output / "laptop-verification.json")
        if not path.is_file():
            return
        with path.open("rb") as stream:
            raw = stream.read(65_537)
        if len(raw) > 65_536:
            return
        sql["providerSmokeSha256"] = hashlib.sha256(raw).hexdigest()
        report = json.loads(raw, object_pairs_hook=unique_fields)
        if (report["schemaVersion"], report["executionMode"], report["backendSourceSha"],
                report["toolsSha"], report["fixtureProfile"], report["schemaTarget"]) != (
                    1, MODE, pin, tools_sha, FIXTURE, 13):
            return
        scenarios = [{"name": case["name"], "status": case["status"]} for case in report["scenarios"]]
        if (len(scenarios) != len(SMOKE_STEPS) or {case["name"] for case in scenarios} != set(SMOKE_STEPS)
                or any(case["status"] not in ("PASS", "FAIL", "NOT_RUN") for case in scenarios)):
            return
        counts = {field: sum(case["status"] == status for case in scenarios)
                  for field, status in (("passed", "PASS"), ("failed", "FAIL"), ("notRun", "NOT_RUN"))}
        if any(report[field] != count for field, count in counts.items()):
            return
    except (OSError, ValueError, KeyError, TypeError):
        return
    sql["providerProgress"] = {"scenarios": scenarios, **counts}


def backend_task(args, runner, pin, expected_tree, source, tools):
    if source is None or tools is None or not SHA.fullmatch(args.backend_tools_sha or ""):
        raise Blocked("Backend work requires an explicit source checkout, tools checkout and full tools SHA")
    if source.is_relative_to(tools) or tools.is_relative_to(source):
        raise Blocked("Use separate Backend product and tools checkouts")
    tool_sha = args.backend_tools_sha
    source_id = checkout(runner, source, "backend-source", pin, clean=True)
    if source_id["tree"] != expected_tree:
        raise Blocked("Backend product tree differs from the Client corpus")
    runner.receipt["backendSource"] = source_id
    runner.receipt["backendTools"] = checkout(runner, tools, "backend-tools", tool_sha, clean=True)
    check_host_profile_inputs(source)
    identity = ("-SourcePath", source, "-SourceSha", pin, "-ToolsSha", tool_sha)
    preflight = runner.output / "host-preflight"
    with ExitStack() as resources:
        if args.task == "Live":
            if args.scenario != "SalesDraft" or not args.prepare_fixture:
                raise Blocked("Select -Scenario SalesDraft -PrepareFixture to prepare a new synthetic fixture")
            # The bounded provider scenario prepares the fixture before Start. Fail
            # early if the exact product lacks the Start capability it will require.
            program = runner.git("native-audit-source", source, "show", f"{pin}:{HOST.as_posix()}/Program.cs")
            if '"--describe-laptop-native-audit"' not in program or '"LaptopNative.WindowsProtectedAudit.v1"' not in program:
                raise Blocked("Pinned Host lacks Windows Native audit capability required before fixture preparation")
            if args.config_path is None:
                raise Blocked("An explicit private config is required for native SQL")
            config_path = safe_path(args.config_path)
            if not config_path.is_file() or any(config_path.is_relative_to(root)
                                                for root in (ROOT, source, tools, runner.output)):
                raise Blocked("Provide the private config outside the checkouts and run output")
            try:
                stream = resources.enter_context(open_private_config(config_path))
                config = json.load(stream, object_pairs_hook=unique_fields)
            except (OSError, ValueError):
                raise Blocked("Private config is unreadable or invalid") from None
            if not isinstance(config, dict):
                raise Blocked("Private config must be a JSON object")
            tls = check_fixture_config(config, pin, tool_sha, allow_encrypted_loopback=args.allow_encrypted_loopback)
            runner.receipt["sql"] = {"status": "NOT_RUN", "requestedTls": tls}
            catalog = read_json(safe_path(tools / "scripts/dev/fixtures" / (FIXTURE + ".json")))
            if (catalog["schemaVersion"], catalog["profile"], catalog["purpose"], catalog["schemaTarget"]) != (
                    1, FIXTURE, "Integration", 13):
                raise Blocked("Backend provider does not supply the supported schema13-live fixture")

        runner.provider(tools, "host-build-preflight", "Test-LaptopEnvironment.ps1",
                        (*identity, "-Scope", "Build", "-OutputPath", preflight))
        environment_path = safe_path(preflight / "environment.json")
        environment = read_json(environment_path)
        if (environment["schemaVersion"] != 1 or environment["executionMode"] != MODE
                or environment["status"] != "PASS" or environment["scope"] != "Build"
                or environment["sdk"] != read_json(source / HOST / "global.json")["sdk"]["version"]
                or environment["sql"] is not None
                or environment["backendSourceSha"] != pin or environment["toolsSha"] != tool_sha
                or environment["profileSha256"] != sha256(source / HOST / PROFILE)
                or environment["lockSha256"] != sha256(source / HOST / HOST_LOCK)):
            raise ValueError("Backend build preflight receipt does not match the selected sources")
        runner.receipt["backendPreflightSha256"] = sha256(environment_path)
        if args.task == "Publish":
            output = runner.output / "host-publication"
            runner.provider(tools, "host-publication", "Publish-LaptopHost.ps1",
                            (*identity, "-OutputPath", output))
            check_host_publication(runner, output, source, tools, pin, tool_sha)
        else:
            output = runner.output / "live"
            try:
                runner.provider(tools, "native-sales-draft", "Test-LaptopDevSql.ps1",
                                (*identity, "-ConfigPath", config_path, "-OutputPath", output), area="tests")
                check_live_report(runner, output, source, tools, pin, tool_sha, config, tls)
            except Blocked as failure:
                sql = runner.receipt["sql"]
                sql.update(status="BLOCKED", reason=str(failure))
                record_provider_progress(sql, output, pin, tool_sha)
                raise
            except (OSError, ValueError, KeyError, TypeError, AttributeError):
                sql = runner.receipt["sql"]
                sql.update(status="FAIL", reason="Provider run or SQL evidence did not complete.")
                record_provider_progress(sql, output, pin, tool_sha)
                raise
    check_host_profile_inputs(source)
    checkout(runner, source, "backend-source-final", pin, clean=True)
    checkout(runner, tools, "backend-tools-final", tool_sha, clean=True)


def main(argv):
    args = arguments(argv)
    if os.name != "nt" or platform.machine().upper() not in ("AMD64", "X86_64"):
        print("LaptopNative requires Windows x64", file=sys.stderr)
        return 2
    try:
        output = safe_path(args.output_path)
        source = safe_path(args.backend_source_path) if args.backend_source_path else None
        tools = safe_path(args.backend_tools_path) if args.backend_tools_path else None
        if any(path and (output.is_relative_to(path) or path.is_relative_to(output)) for path in (source, tools)):
            raise Blocked("Use a run output directory outside the Backend checkouts")
        if output.is_relative_to(ROOT) and not output.is_relative_to(ROOT / "artifacts"):
            raise Blocked("Use an output under Client artifacts/ or outside the checkout")
        output.mkdir(parents=True, exist_ok=False)
    except (OSError, ValueError):
        print("LaptopNative requires a fresh output with safe, non-overlapping paths", file=sys.stderr)
        return 2

    receipt = {
        "schemaVersion": 1, "executionMode": MODE, "runId": str(uuid.uuid4()),
        "startedAt": datetime.now(timezone.utc).isoformat(), "task": args.task,
        "project": args.project or ("Solution" if args.task == "Build" else None), "scenario": args.scenario,
        "os": platform.platform(), "architecture": platform.machine(), "commands": [],
        "publication": {"status": "NOT_RUN" if args.task in ("Publish", "Live") else "notApplicable"},
        "native": {"status": "NOT_RUN"}, "sql": {"status": "NOT_RUN"}, "b": "NOT_REQUESTED",
    }
    runner = Runner(output, receipt)
    try:
        lock_path = ROOT / "backend-contract.lock.json"
        lock = read_json(lock_path)
        pin = lock["source"]["commit"]
        tree = read_json(ROOT / lock["corpus"]["receiptPath"])["tree"]
        if not SHA.fullmatch(pin) or not SHA.fullmatch(tree):
            raise ValueError("Invalid Backend contract lock")
        receipt["backendContract"] = {"sha": pin, "tree": tree, "lockSha256": sha256(lock_path)}
        exact = args.task != "Build"
        client = checkout(runner, ROOT, "client", clean=exact)
        receipt["clientSource"] = client
        try:
            sdk = runner.call("client-sdk", ("dotnet", "--version"))
        except ValueError:
            raise Blocked("Pinned Client .NET SDK unavailable") from None
        if sdk != lock["toolchain"]["dotnetSdk"]:
            raise Blocked("Pinned Client .NET SDK unavailable")
        receipt["sdk"] = sdk
        if args.task == "Build":
            build(args.project or "Solution", runner)
        elif args.task == "OpenApi":
            if source is None:
                raise Blocked("OpenApi requires a Backend source checkout or Git object store")
            capture_openapi(runner, source, pin, tree)
        elif args.project in PROJECTS:
            publish_client(args, runner, client)
        else:
            backend_task(args, runner, pin, tree, source, tools)
        if exact:
            checkout(runner, ROOT, "client-final", client["sha"], clean=True)
        receipt["status"] = "PASS"
        return 0
    except Blocked as failure:
        receipt.update(status="BLOCKED", reason=str(failure))
        print(f"LaptopNative BLOCKED: {failure}", file=sys.stderr)
        return 2
    except (OSError, ValueError, KeyError, TypeError, AttributeError, UnicodeError):
        receipt.update(status="FAIL", reason="Command or evidence validation failed; see recorded step and local logs.")
        print("LaptopNative FAIL: inspect the recorded steps and local logs", file=sys.stderr)
        return 1
    finally:
        (output / "laptop-verification.json").write_text(json.dumps(receipt, indent=2) + "\n",
                                                        encoding="utf-8", newline="\n")


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
