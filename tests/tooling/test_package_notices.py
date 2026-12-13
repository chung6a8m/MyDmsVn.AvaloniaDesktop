"""Exercise deployment-mode boundaries with restored package and publication fixtures."""

import importlib.util
import json
from pathlib import Path
import tempfile
import unittest


SOURCE = Path(__file__).resolve().parents[2] / "spikes/ad-00b/package-notices.py"
SPEC = importlib.util.spec_from_file_location("package_notices", SOURCE)


class PackageNoticesTests(unittest.TestCase):
    def setUp(self):
        self.notices = importlib.util.module_from_spec(SPEC)
        SPEC.loader.exec_module(self.notices)
        self.work = tempfile.TemporaryDirectory()
        self.addCleanup(self.work.cleanup)
        self.root = Path(self.work.name)
        self.publish = self.root / "publish"
        self.publish.mkdir()
        self.project = self.root / "project" / "Demo.csproj"
        (self.project.parent / "obj").mkdir(parents=True)
        self.cache = self.root / "cache"
        (self.project.parent / "obj/project.assets.json").write_text(json.dumps({
            "packageFolders": {str(self.cache): {}}
        }), encoding="utf-8")
        self.target = ".NETCoreApp,Version=v10.0/win-x64"
        self.deps = {"runtimeTarget": {"name": self.target},
                     "targets": {self.target: {}}, "libraries": {}}
        self.add_package("NativeFixture", "1.0.0", "package", "native")
        self.config = {"runtimeOptions": {"framework": {"name": "Microsoft.NETCore.App", "version": "10.0.0"}}}
        self.save()

    def add_package(self, name, version, kind, section):
        key = ("runtimepack." if kind == "runtimepack" else "") + name + "/" + version
        self.deps["targets"][self.target][key] = {section: {"NativeFixture.dll": {}}}
        self.deps["libraries"][key] = {"type": kind}
        package = self.cache / name.lower() / version
        package.mkdir(parents=True)
        (package / f"{name.lower()}.nuspec").write_text(
            "<package><metadata><license type='expression'>MIT</license></metadata></package>", encoding="utf-8")
        (package / "LICENSE.txt").write_text("Synthetic license fixture", encoding="utf-8")
        (package / f"{name.lower()}.{version}.nupkg.sha512").write_text("fixture-package-hash", encoding="ascii")

    def save(self):
        (self.publish / "Demo.deps.json").write_text(json.dumps(self.deps), encoding="utf-8")
        (self.publish / "Demo.runtimeconfig.json").write_text(json.dumps(self.config), encoding="utf-8")

    def test_fdd_collects_actual_native_package_notices_without_runtime_pack(self):
        self.notices.collect(self.publish, self.project, inventory=True, deployment_mode="framework-dependent")
        folder = self.publish / "third-party-notices"
        self.assertEqual("Synthetic license fixture", (folder / "NativeFixture-1.0.0/LICENSE.txt").read_text())
        inventory = json.loads((folder / "INVENTORY.json").read_text())
        self.assertEqual("framework-dependent", inventory["deploymentMode"])
        self.assertEqual(["NativeFixture"], [entry["id"] for entry in inventory["dependencies"]])
        self.assertEqual(["NativeFixture.dll"], inventory["dependencies"][0]["nativeAssets"])

    def test_fdd_preserves_pinned_dotnet_apphost_notice_without_inventing_runtime_pack(self):
        self.notices.collect(self.publish, self.project, inventory=True, deployment_mode="framework-dependent")
        folder = self.publish / "third-party-notices"
        self.assertEqual((SOURCE.parent / "notices/dotnet-LICENSE.txt").read_bytes(),
                         (folder / "dotnet-LICENSE.txt").read_bytes())
        self.assertIn(".NET apphost", (folder / "INDEX.txt").read_text())
        inventory = json.loads((folder / "INVENTORY.json").read_text())
        self.assertEqual("dotnet-LICENSE.txt", inventory["appHostNotice"])
        self.assertEqual(["package"], [entry["type"] for entry in inventory["dependencies"]])

    def test_default_still_requires_runtime_pack(self):
        with self.assertRaisesRegex(ValueError, "self-contained runtime"):
            self.notices.collect(self.publish, self.project)

    def test_default_self_contained_inventory_schema_is_unchanged(self):
        self.add_package("Microsoft.NETCore.App.Runtime.win-x64", "10.0.15", "runtimepack", "runtime")
        (self.publish / "System.Private.Xml.dll").write_bytes(b"bundled managed runtime")
        self.save()
        self.notices.collect(self.publish, self.project, inventory=True)
        inventory = json.loads((self.publish / "third-party-notices/INVENTORY.json").read_text())
        self.assertEqual({"schemaVersion", "runtimeTarget", "dependencies"}, set(inventory))
        self.assertEqual(2, len(inventory["dependencies"]))

    def test_fdd_rejects_a_runtime_pack(self):
        self.add_package("Microsoft.NETCore.App.Runtime.win-x64", "10.0.15", "runtimepack", "runtime")
        self.save()
        with self.assertRaises(ValueError):
            self.notices.collect(self.publish, self.project, deployment_mode="framework-dependent")

    def test_fdd_rejects_wrong_rid(self):
        self.deps["runtimeTarget"]["name"] = ".NETCoreApp,Version=v10.0/linux-x64"
        self.save()
        with self.assertRaises(ValueError):
            self.notices.collect(self.publish, self.project, deployment_mode="framework-dependent")

    def test_fdd_rejects_self_contained_runtime_config(self):
        self.config["runtimeOptions"] = {"includedFrameworks": [{"name": "Microsoft.NETCore.App", "version": "10.0.15"}]}
        self.save()
        with self.assertRaises(ValueError):
            self.notices.collect(self.publish, self.project, deployment_mode="framework-dependent")

    def test_fdd_rejects_stale_runtime_files(self):
        stale = self.publish / "stale"
        stale.mkdir()
        for name in ("HOSTPOLICY.DLL", "clrjit.dll", "clrgc.dll", "createdump.exe", "mscordaccore.dll"):
            path = stale / name
            path.write_bytes(b"old runtime")
            with self.subTest(name=name), self.assertRaisesRegex(ValueError, "bundled runtime files"):
                self.notices.collect(self.publish, self.project, deployment_mode="framework-dependent")
            path.unlink()

    def test_fdd_rejects_undeclared_managed_runtime_files(self):
        stale = self.publish / "stale"
        stale.mkdir()
        for path in (self.publish / "System.Private.Xml.dll", stale / "System.Private.Xml.dll"):
            path.write_bytes(b"old managed runtime")
            with self.subTest(path=path), self.assertRaisesRegex(ValueError, "undeclared DLL.*System.Private.Xml.dll"):
                self.notices.collect(self.publish, self.project, deployment_mode="framework-dependent")
            path.unlink()
        self.assertFalse((self.publish / "third-party-notices").exists())

    def test_fdd_accepts_declared_package_dlls_at_expected_locations(self):
        self.add_package("System.Text.Json", "10.0.16", "package", "runtime")
        self.deps["targets"][self.target]["System.Text.Json/10.0.16"] = {
            "runtime": {"lib/net10.0/System.Text.Json.dll": {}},
            "resources": {"lib/net10.0/fr/System.Text.Json.resources.dll": {"locale": "fr"}},
        }
        for filename in ("NativeFixture.dll", "System.Text.Json.dll", "fr/System.Text.Json.resources.dll"):
            path = self.publish / filename
            path.parent.mkdir(exist_ok=True)
            path.write_bytes(b"published package asset")
        self.save()
        self.notices.collect(self.publish, self.project, inventory=True, deployment_mode="framework-dependent")
        folder = self.publish / "third-party-notices"
        inventory = json.loads((folder / "INVENTORY.json").read_text())
        self.assertEqual(["NativeFixture", "System.Text.Json"], [entry["id"] for entry in inventory["dependencies"]])
        duplicate = self.publish / "fr/System.Text.Json.dll"
        duplicate.write_bytes(b"stale duplicate at an undeclared path")
        with self.assertRaisesRegex(ValueError, "undeclared DLL.*fr/System.Text.Json.dll"):
            self.notices.collect(self.publish, self.project, deployment_mode="framework-dependent")

    def test_invalid_mode_is_rejected(self):
        with self.assertRaises(ValueError):
            self.notices.collect(self.publish, self.project, deployment_mode="auto")
