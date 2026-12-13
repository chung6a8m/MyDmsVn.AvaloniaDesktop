import argparse
import contextlib
import importlib.util
import io
import json
import subprocess
import tempfile
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
SPEC = importlib.util.spec_from_file_location("laptop_workflow", ROOT / "tools/laptop/workflow.py")
workflow = importlib.util.module_from_spec(SPEC)
SPEC.loader.exec_module(workflow)


class LaptopWorkflowTests(unittest.TestCase):
    def test_mode_and_task_are_explicit(self):
        for args in (["--task", "Build"], ["--execution-mode", "LaptopNative", "--task", "Other"]):
            with self.subTest(args=args), self.assertRaises(SystemExit):
                with contextlib.redirect_stderr(io.StringIO()):
                    workflow.arguments([*args, "--output-path", "fresh"])

    def test_client_restore_has_no_profile_or_rid(self):
        restore, publish, flags = workflow.publication_commands(Path("app.csproj"), Path("package"))
        self.assertIn("--locked-mode", restore)
        self.assertNotIn("-r", restore)
        self.assertFalse(any("PublishProfile" in str(arg) for arg in restore))
        self.assertIn("--no-restore", publish)
        for expected in ("-p:PublishProfile=LaptopWinX64", "-p:RuntimeIdentifier=win-x64",
                         "-p:ExecutionMode=LaptopNative", "-p:SelfContained=false"):
            self.assertIn(expected, flags)
            self.assertIn(expected, publish)

    def test_build_does_not_resolve_sql(self):
        commands = []

        def run(argv, **kwargs):
            commands.append(argv)
            return subprocess.CompletedProcess(argv, 0, "")

        with tempfile.TemporaryDirectory() as tmp:
            receipt = {"commands": []}
            workflow.build("Solution", workflow.Runner(Path(tmp), receipt, run))
        self.assertEqual([argv[:2] for argv in commands], [("dotnet", "restore"), ("dotnet", "build")])
        self.assertTrue(all("PublishProfile" not in str(argv) and "win-x64" not in argv for argv in commands))

    def test_secret_bearing_provider_failure_is_not_persisted(self):
        output = "password=never-save; LaptopNative.CertificateNotTrusted\nServer=hidden"

        def run(argv, **kwargs):
            return subprocess.CompletedProcess(argv, 1, output)

        with tempfile.TemporaryDirectory() as tmp:
            receipt = {"commands": []}
            runner = workflow.Runner(Path(tmp), receipt, run)
            with self.assertRaisesRegex(workflow.Blocked, "CertificateNotTrusted"):
                runner.call("native", ("powershell.exe", "-ConfigPath", "C:/private/secret.json"),
                            private=True)
            self.assertEqual(list(Path(tmp).iterdir()), [])
        record = json.dumps(receipt)
        self.assertNotIn("never-save", record)
        self.assertNotIn("secret.json", record)
        self.assertNotIn("hidden", record)
        self.assertEqual(receipt["commands"][0]["exitCode"], 1)

    def test_wrong_fixture_selection_is_refused(self):
        config = {"schemaVersion": 1, "executionMode": "LaptopNative",
                  "backendSourceSha": "a" * 40, "toolsSha": "b" * 40,
                  "purpose": "Integration", "schemaTarget": 13, "fixtureProfile": "schema13-live",
                  "fixtureId": "c" * 32, "expectedSqlDatabaseName": "MyDmsVn_LaptopIT_" + "c" * 32,
                  "sqlTlsMode": "Verified"}
        workflow.check_fixture_config(config, "a" * 40, "b" * 40)
        for key, wrong in (("purpose", "Development"), ("schemaTarget", 23),
                           ("expectedSqlDatabaseName", "MyDmsVn_Development"),
                           ("fixtureProfile", "schema18-catalog"), ("sqlTlsMode", "EncryptedLoopback"),
                           ("toolsSha", "e" * 40), ("backendSourceSha", "d" * 40)):
            with self.subTest(key=key), self.assertRaises(workflow.Blocked):
                workflow.check_fixture_config(config | {key: wrong}, "a" * 40, "b" * 40)

    def test_artifact_inventory_rejects_forgery(self):
        with tempfile.TemporaryDirectory() as tmp:
            folder = Path(tmp)
            (folder / "app.dll").write_bytes(b"original")
            files = workflow.inventory(folder)
            workflow.check_inventory(folder, files)
            (folder / "app.dll").write_bytes(b"replaced")
            with self.assertRaisesRegex(ValueError, "inventory"):
                workflow.check_inventory(folder, files)

    def test_openapi_calls_only_git_and_existing_sql_free_capture(self):
        calls = []
        pin, tree = "a" * 40, "b" * 40

        def run(argv, **kwargs):
            calls.append(argv)
            if argv[0] == "git":
                return subprocess.CompletedProcess(argv, 0, tree)
            out = Path(argv[-1])
            out.mkdir()
            for name in ("v1-native.json", "capture-manifest.json", "build-provenance.json"):
                (out / name).write_text("{}", encoding="utf-8")
            return subprocess.CompletedProcess(argv, 0, "")

        with tempfile.TemporaryDirectory() as tmp:
            output = Path(tmp)
            receipt = {"commands": []}
            source = output / "backend.git"
            workflow.capture_openapi(workflow.Runner(output, receipt, run), source, pin, tree)
            self.assertEqual(len(calls), 2)
            self.assertEqual(calls[0][-1], pin + "^{tree}")
            self.assertEqual(calls[1][2:4], ("--backend-git", str(source)))
            self.assertEqual(len(receipt["capture"]), 3)
            self.assertNotIn("publish", str(calls).lower())

    def test_wrong_checkout_fails_before_backend_provider_can_run(self):
        for bad_role in ("source", "tools"):
            with self.subTest(bad_role=bad_role), tempfile.TemporaryDirectory() as tmp:
                output = Path(tmp)
                source, tools = output / "backend-product", output / "backend-tools"
                source.mkdir()
                tools.mkdir()
                pin, tree, tools_sha = "a" * 40, "b" * 40, "c" * 40
                calls = []

                def run(argv, **kwargs):
                    calls.append(argv)
                    self.assertEqual(argv[0], "git")
                    cwd = kwargs["cwd"]
                    role = "source" if cwd == source else "tools"
                    actual = "d" * 40 if role == bad_role else (pin if cwd == source else tools_sha)
                    result = { "--show-toplevel": str(cwd), "HEAD^{commit}": actual,
                               pin + "^{tree}": tree, tools_sha + "^{tree}": "e" * 40 }.get(argv[-1], "")
                    return subprocess.CompletedProcess(argv, 0, result)

                args = argparse.Namespace(task="Publish", backend_tools_sha=tools_sha)
                runner = workflow.Runner(output, {"commands": []}, run)
                with self.assertRaisesRegex(workflow.Blocked, f"backend-{bad_role} checkout SHA"):
                    workflow.backend_task(args, runner, pin, tree, source, tools)
                self.assertTrue(all(call[0] == "git" for call in calls))

    def test_provider_uses_explicit_powershell_7(self):
        with tempfile.TemporaryDirectory() as tmp:
            folder = Path(tmp)
            script = folder / "scripts/dev/Test-LaptopEnvironment.ps1"
            script.parent.mkdir(parents=True)
            script.touch()
            calls = []
            def run(argv, **kwargs):
                calls.append(argv)
                return subprocess.CompletedProcess(argv, 0, "")
            runner = workflow.Runner(folder, {"commands": []}, run)
            runner.provider(folder, "host-preflight", script.name, ("-Scope", "Build"))
            self.assertEqual(calls[0][0], "pwsh.exe")
            self.assertEqual(calls[0][-4:], ("-ExecutionMode", "LaptopNative", "-Scope", "Build"))
