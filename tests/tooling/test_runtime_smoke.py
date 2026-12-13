"""Validate the evidence admitted from the AD-01A smoke process."""

import importlib.util
import json
from pathlib import Path
import tempfile
import unittest
from unittest import mock


SOURCE = Path(__file__).resolve().parents[2] / "tools" / "verify-runtime-smoke.py"
SPEC = importlib.util.spec_from_file_location("runtime_smoke", SOURCE)


class RuntimeSmokeTests(unittest.TestCase):
    def setUp(self):
        self.smoke = importlib.util.module_from_spec(SPEC)
        SPEC.loader.exec_module(self.smoke)
        self.receipt = {
            "schemaVersion": 1,
            "opened": True,
            "closed": True,
            "cancelled": True,
            "exitCode": 0,
            "clientCommit": "a" * 40,
            "clientSha256": "b" * 64,
            "rid": "win-x64",
            "framework": ".NET 10.0.15",
        }

    def test_accepts_only_matching_launched_client_and_runtime(self):
        self.smoke.validate(self.receipt, "win-x64", "a" * 40, "b" * 64, "Microsoft.NETCore.App", "10.0.15")
        for field, value in (
            ("opened", 1),
            ("closed", False),
            ("cancelled", False),
            ("exitCode", False),
            ("clientCommit", "c" * 40),
            ("clientSha256", "e" * 64),
            ("rid", "linux-x64"),
            ("framework", ".NET 10.0.14"),
        ):
            with self.subTest(field=field), self.assertRaises(ValueError):
                self.smoke.validate(
                    {**self.receipt, field: value}, "win-x64", "a" * 40, "b" * 64,
                    "Microsoft.NETCore.App", "10.0.15"
                )

    def test_rejects_arbitrary_fields_before_copying_raw_receipt(self):
        with self.assertRaises(ValueError):
            self.smoke.validate(
                {**self.receipt, "error": "arbitrary process data"}, "win-x64",
                "a" * 40, "b" * 64, "Microsoft.NETCore.App", "10.0.15"
            )

    def test_requires_included_runtime_for_self_contained_smoke(self):
        with tempfile.TemporaryDirectory() as work:
            package = Path(work)
            path = package / "MyDmsVn.AvaloniaDesktop.runtimeconfig.json"
            path.write_text(json.dumps({"runtimeOptions": {"framework": {
                "name": "Microsoft.NETCore.App", "version": "10.0.15"
            }}}), encoding="utf-8")
            with self.assertRaises(ValueError):
                self.smoke.included_runtime(package)
            path.write_text(json.dumps({"runtimeOptions": {"includedFrameworks": [{
                "name": "Microsoft.NETCore.App", "version": "10.0.15"
            }]}}), encoding="utf-8")
            self.assertEqual(("Microsoft.NETCore.App", "10.0.15"), self.smoke.included_runtime(package))

    def make_framework_dependent_package(self, package):
        for name in (f"{self.smoke.APP}.exe", f"{self.smoke.APP}.dll", "libSkiaSharp.dll",
                     "System.Text.Json.dll", "fr/System.Text.Json.resources.dll"):
            path = package / name
            path.parent.mkdir(exist_ok=True)
            path.write_bytes(b"synthetic package fixture")
        config = {"runtimeOptions": {"tfm": "net10.0", "framework": {
            "name": "Microsoft.NETCore.App", "version": "10.0.0"
        }}}
        deps = {
            "runtimeTarget": {"name": ".NETCoreApp,Version=v10.0/win-x64"},
            "targets": {".NETCoreApp,Version=v10.0/win-x64": {
                f"{self.smoke.APP}/1.0.0": {"runtime": {f"{self.smoke.APP}.dll": {}}},
                "NativeFixture/1.0.0": {"native": {"runtimes/win-x64/native/libSkiaSharp.dll": {}}},
                "System.Text.Json/10.0.16": {
                    "runtime": {"lib/net10.0/System.Text.Json.dll": {}},
                    "resources": {"lib/net10.0/fr/System.Text.Json.resources.dll": {"locale": "fr"}},
                },
            }},
            "libraries": {f"{self.smoke.APP}/1.0.0": {"type": "project"},
                          "NativeFixture/1.0.0": {"type": "package"}, "System.Text.Json/10.0.16": {"type": "package"}},
        }
        (package / f"{self.smoke.APP}.runtimeconfig.json").write_text(json.dumps(config), encoding="utf-8")
        (package / f"{self.smoke.APP}.deps.json").write_text(json.dumps(deps), encoding="utf-8")
        return config, deps

    def test_framework_dependent_package_accepts_shared_runtime_and_app_native_library(self):
        with tempfile.TemporaryDirectory() as work:
            package = Path(work)
            self.make_framework_dependent_package(package)
            self.assertEqual(("Microsoft.NETCore.App", "10.0.0"), self.smoke.shared_runtime(package, "win-x64"))

    def test_framework_dependent_package_rejects_incorrect_or_missing_shared_framework(self):
        for options in (
            {},
            {"framework": {"name": "Microsoft.NETCore.App", "version": "9.0.0"}},
            {"framework": {"name": "Microsoft.AspNetCore.App", "version": "10.0.0"}},
            {"frameworks": [{"name": "Microsoft.NETCore.App", "version": "10.0.0"}] * 2},
            {"includedFrameworks": [], "framework": {"name": "Microsoft.NETCore.App", "version": "10.0.0"}},
        ):
            with self.subTest(options=options), tempfile.TemporaryDirectory() as work:
                package = Path(work)
                self.make_framework_dependent_package(package)
                (package / f"{self.smoke.APP}.runtimeconfig.json").write_text(
                    json.dumps({"runtimeOptions": options}), encoding="utf-8")
                with self.assertRaises(ValueError):
                    self.smoke.shared_runtime(package, "win-x64")

    def test_framework_dependent_package_rejects_wrong_rid_and_runtime_pack(self):
        with tempfile.TemporaryDirectory() as work:
            package = Path(work)
            _, deps = self.make_framework_dependent_package(package)
            with self.assertRaises(ValueError):
                self.smoke.shared_runtime(package, "linux-x64")
            for target in (".NETCoreApp,Version=v10.0", ".NETCoreApp,Version=v10.0/win-arm64"):
                deps["runtimeTarget"]["name"] = target
                deps["targets"] = {target: {}}
                (package / f"{self.smoke.APP}.deps.json").write_text(json.dumps(deps), encoding="utf-8")
                with self.subTest(target=target), self.assertRaises(ValueError):
                    self.smoke.shared_runtime(package, "win-x64")
            _, deps = self.make_framework_dependent_package(package)
            deps["libraries"]["runtimepack.Microsoft.NETCore.App.Runtime.win-x64/10.0.15"] = {"type": "runtimepack"}
            (package / f"{self.smoke.APP}.deps.json").write_text(json.dumps(deps), encoding="utf-8")
            with self.assertRaises(ValueError):
                self.smoke.shared_runtime(package, "win-x64")

    def test_framework_dependent_package_rejects_stale_runtime_files_recursively(self):
        with tempfile.TemporaryDirectory() as work:
            package = Path(work)
            self.make_framework_dependent_package(package)
            (package / "stale").mkdir()
            for name in ("coreclr.dll", "HOSTFXR.DLL", "hostpolicy.dll", "libcoreclr.so", "libcoreclr.dylib",
                         "clrjit.dll", "clrgc.dll", "createdump.exe", "mscordaccore.dll"):
                path = package / "stale" / name
                path.write_bytes(b"old self-contained runtime")
                with self.subTest(name=name), self.assertRaises(ValueError):
                    self.smoke.shared_runtime(package, "win-x64")
                path.unlink()

    def test_framework_dependent_package_rejects_undeclared_managed_runtime_files(self):
        with tempfile.TemporaryDirectory() as work:
            package = Path(work)
            self.make_framework_dependent_package(package)
            (package / "stale").mkdir()
            for filename in ("System.Private.Xml.dll", "stale/System.Private.Xml.dll", "stale/System.Text.Json.dll"):
                path = package / filename
                path.write_bytes(b"old managed runtime")
                with self.subTest(filename=filename), self.assertRaisesRegex(ValueError, "undeclared DLL"):
                    self.smoke.shared_runtime(package, "win-x64")
                path.unlink()

    def test_framework_dependent_receipt_allows_patch_rollforward_but_not_wrong_runtime(self):
        self.smoke.validate(self.receipt, "win-x64", "a" * 40, "b" * 64,
                            "Microsoft.NETCore.App", "10.0.0", deployment_mode="framework-dependent")
        for framework in (".NET 9.0.15", ".NET 11.0.0", ".NET 10.0.14", ".NET 10.0.15-preview.1"):
            with self.subTest(framework=framework), self.assertRaises(ValueError):
                self.smoke.validate({**self.receipt, "framework": framework}, "win-x64", "a" * 40,
                                    "b" * 64, "Microsoft.NETCore.App", "10.0.15",
                                    deployment_mode="framework-dependent")
        for field, value in (("clientCommit", "c" * 40), ("clientSha256", "e" * 64),
                             ("rid", "linux-x64"), ("cancelled", False)):
            with self.subTest(field=field), self.assertRaises(ValueError):
                self.smoke.validate({**self.receipt, field: value}, "win-x64", "a" * 40,
                                    "b" * 64, "Microsoft.NETCore.App", "10.0.0",
                                    deployment_mode="framework-dependent")

    def test_framework_dependent_smoke_records_mode_size_and_actual_runtime(self):
        with tempfile.TemporaryDirectory() as folder:
            root = Path(folder)
            package = root / "package"
            package.mkdir()
            self.make_framework_dependent_package(package)
            source = root / "source"
            lock = source / "src" / self.smoke.APP / "packages.lock.json"
            lock.parent.mkdir(parents=True)
            lock.write_text("{}", encoding="utf-8")
            (source / "backend-contract.lock.json").write_text(
                json.dumps({"source": {"commit": "d" * 40}}), encoding="utf-8")
            report = root / "smoke.json"
            archive = root / "package.tar.gz"
            original_files = [path for path in package.rglob("*") if path.is_file()]
            original_size = sum(path.stat().st_size for path in original_files)

            def launch(argv, **kwargs):
                self.assertEqual("fixture-dotnet-root", kwargs["env"]["DOTNET_ROOT"])
                app = Path(argv[0])
                self.assertFalse(app.is_relative_to(source))
                Path(argv[2]).write_text(json.dumps({**self.receipt,
                    "clientSha256": self.smoke.file_hash(app.with_suffix(".dll"))}), encoding="utf-8")
                return self.smoke.subprocess.CompletedProcess(argv, 0)

            with (mock.patch.object(self.smoke, "ROOT", source),
                  mock.patch.dict(self.smoke.os.environ, {"DOTNET_ROOT": "fixture-dotnet-root"}),
                  mock.patch.object(self.smoke, "subprocess", wraps=self.smoke.subprocess) as process):
                # Isolate the verifier's process calls; platform.platform() can
                # itself call subprocess.check_output (notably on macOS).
                process.run.side_effect = launch
                process.check_output.return_value = "10.0.404\n"
                self.smoke.run_smoke(package, archive, report, "win-x64", "a" * 40,
                                     deployment_mode="framework-dependent")
                process.check_output.assert_called_once_with(["dotnet", "--version"], cwd=source, text=True)
            data = json.loads(report.read_text())
            self.assertEqual("framework-dependent-window-startup-shutdown", data["scenario"])
            self.assertEqual("framework-dependent", data["deploymentMode"])
            self.assertEqual("LaptopWinX64", data["verificationProfile"])
            self.assertEqual({"name": "Microsoft.NETCore.App", "version": "10.0.0"}, data["requiredRuntime"])
            self.assertEqual(".NET 10.0.15", data["runtime"])
            self.assertEqual("Windows desktop", data["desktopSession"])
            self.assertEqual({"fileCount": len(original_files), "bytes": original_size}, data["packageSize"])
            self.assertEqual(len(original_files), len(data["filesSha256"]))
            self.assertTrue(archive.is_file())

            # Existing callers omit deployment_mode and still get bundled-runtime
            # validation, no shared-runtime environment and the original report schema.
            (package / "coreclr.dll").write_bytes(b"synthetic bundled runtime")
            (package / "System.Private.Xml.dll").write_bytes(b"synthetic bundled managed runtime")
            (package / f"{self.smoke.APP}.runtimeconfig.json").write_text(json.dumps({
                "runtimeOptions": {"includedFrameworks": [{
                    "name": "Microsoft.NETCore.App", "version": "10.0.15"
                }]}
            }), encoding="utf-8")

            def launch_self_contained(argv, **kwargs):
                self.assertNotIn("DOTNET_ROOT", kwargs["env"])
                app = Path(argv[0])
                Path(argv[2]).write_text(json.dumps({**self.receipt,
                    "clientSha256": self.smoke.file_hash(app.with_suffix(".dll"))}), encoding="utf-8")
                return self.smoke.subprocess.CompletedProcess(argv, 0)

            with (mock.patch.object(self.smoke, "ROOT", source),
                  mock.patch.dict(self.smoke.os.environ, {"DOTNET_ROOT": "fixture-dotnet-root"}),
                  mock.patch.object(self.smoke, "subprocess", wraps=self.smoke.subprocess) as process):
                process.run.side_effect = launch_self_contained
                process.check_output.return_value = "10.0.404\n"
                self.smoke.run_smoke(package, archive, report, "win-x64", "a" * 40)
                process.check_output.assert_called_once_with(["dotnet", "--version"], cwd=source, text=True)
            default_data = json.loads(report.read_text())
            self.assertEqual("self-contained-window-startup-shutdown", default_data["scenario"])
            self.assertEqual(set(data) - {"deploymentMode", "verificationProfile", "requiredRuntime", "packageSize"},
                             set(default_data))

    def test_default_smoke_still_rejects_framework_dependent_output_before_launch(self):
        with tempfile.TemporaryDirectory() as folder:
            root = Path(folder)
            package = root / "package"
            package.mkdir()
            self.make_framework_dependent_package(package)
            with mock.patch.object(self.smoke.subprocess, "run") as launch, self.assertRaises(ValueError):
                self.smoke.run_smoke(package, root / "out.tar.gz", root / "out.json", "win-x64", "a" * 40)
            launch.assert_not_called()

    def test_invalid_mode_fails_before_launch(self):
        with tempfile.TemporaryDirectory() as folder:
            root = Path(folder)
            self.make_framework_dependent_package(root)
            with self.assertRaises(ValueError):
                self.smoke.run_smoke(root, root / "out.tar.gz", root / "out.json", "win-x64", "a" * 40,
                                     deployment_mode="auto")
