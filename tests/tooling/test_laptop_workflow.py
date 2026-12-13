import argparse
import contextlib
import importlib.util
import io
import json
import os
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
            workflow.build("Solution", workflow.Runner(Path(tmp).resolve(), receipt, run))
        self.assertEqual([argv[:2] for argv in commands], [("dotnet", "restore"), ("dotnet", "build")])
        self.assertTrue(all("PublishProfile" not in str(argv) and "win-x64" not in argv for argv in commands))

    def test_secret_bearing_provider_failure_is_not_persisted(self):
        output = "password=never-save; LaptopNative.CertificateNotTrusted\nServer=hidden"

        def run(argv, **kwargs):
            return subprocess.CompletedProcess(argv, 1, output)

        with tempfile.TemporaryDirectory() as tmp:
            receipt = {"commands": []}
            runner = workflow.Runner(Path(tmp).resolve(), receipt, run)
            with self.assertRaisesRegex(workflow.Blocked, "CertificateNotTrusted"):
                runner.call("native", ("powershell.exe", "-ConfigPath", "C:/private/secret.json"),
                            private=True)
            self.assertEqual(list(Path(tmp).resolve().iterdir()), [])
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

    def test_loopback_exception_requires_explicit_opt_in_on_new_integration_fixture(self):
        pin, tools = "a" * 40, "b" * 40
        config = {"schemaVersion": 1, "executionMode": "LaptopNative",
                  "backendSourceSha": pin, "toolsSha": tools,
                  "purpose": "Integration", "schemaTarget": 13, "fixtureProfile": "schema13-live",
                  "fixtureId": "c" * 32, "expectedSqlDatabaseName": "MyDmsVn_LaptopIT_" + "c" * 32,
                  "sqlTlsMode": "EncryptedLoopback"}
        with self.assertRaises(workflow.Blocked):
            workflow.check_fixture_config(config, pin, tools)
        self.assertEqual(workflow.check_fixture_config(config, pin, tools, allow_encrypted_loopback=True),
                         "EncryptedLoopback")
        with self.assertRaises(workflow.Blocked):
            workflow.check_fixture_config(config | {"purpose": "Development"}, pin, tools,
                                          allow_encrypted_loopback=True)

    def test_artifact_inventory_rejects_forgery(self):
        with tempfile.TemporaryDirectory() as tmp:
            folder = Path(tmp).resolve()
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
            output = Path(tmp).resolve()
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
                output = Path(tmp).resolve()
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
            folder = Path(tmp).resolve()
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


class LaptopNativeInputTests(unittest.TestCase):
    def test_host_profile_refuses_ignored_user_override(self):
        with tempfile.TemporaryDirectory() as tmp:
            source = Path(tmp).resolve()
            profile = source / workflow.HOST / workflow.PROFILE
            profile.parent.mkdir(parents=True)
            profile.touch()
            (source / workflow.HOST / workflow.HOST_LOCK).touch()
            workflow.check_host_profile_inputs(source)
            profile.with_suffix(".pubxml.user").touch()
            with self.assertRaisesRegex(workflow.Blocked, "per-user"):
                workflow.check_host_profile_inputs(source)

    if os.name == "nt":
        def test_private_config_cannot_change_during_provider_invocation(self):
            with tempfile.TemporaryDirectory() as tmp:
                config = Path(tmp).resolve() / "private.json"
                contents = '{"mode": "private"}'
                config.write_text(contents, encoding="utf-8")
                with workflow.open_private_config(config) as stream:
                    self.assertEqual(stream.read(), contents)
                    with config.open(encoding="utf-8") as provider_reader:
                        self.assertEqual(provider_reader.read(), contents)
                    with self.assertRaises(PermissionError):
                        config.write_text("other", encoding="utf-8")
                    with self.assertRaises(PermissionError):
                        config.rename(config.with_name("replacement.json"))
                config.write_text("other", encoding="utf-8")

    def test_host_restore_receipt_must_match_assets_bytes_and_exact_project(self):
        with tempfile.TemporaryDirectory() as tmp:
            folder = Path(tmp).resolve()
            project = folder / "product" / "Host.csproj"
            assets = folder / "project.assets.json"
            graph = {"targets": {"net10.0/win-x64": {}}, "project": {"restore": {"projectPath": str(project)}}}
            assets.write_text(json.dumps(graph), encoding="utf-8")
            digest = workflow.sha256(assets)
            self.assertEqual(workflow.check_restore_assets(assets, project, digest), digest)
            for expected_project, expected_hash in ((project, "0" * 64), (folder / "tools" / "Host.csproj", digest)):
                with self.subTest(project=expected_project, digest=expected_hash), self.assertRaises(ValueError):
                    workflow.check_restore_assets(assets, expected_project, expected_hash)

    def test_wrong_live_inputs_never_spawn_provider(self):
        from unittest.mock import patch

        pin, tree, tools_sha = "a" * 40, "b" * 40, "c" * 40
        with tempfile.TemporaryDirectory() as tmp:
            folder = Path(tmp).resolve()
            output, tools, source = (folder / name for name in ("output", "tools", "source"))
            output.mkdir()
            config_path = folder / "private.json"
            config = {"schemaVersion": 1, "executionMode": "LaptopNative",
                      "backendSourceSha": pin, "toolsSha": tools_sha,
                      "purpose": "Integration", "schemaTarget": 13, "fixtureProfile": "schema13-live",
                      "fixtureId": "1" * 32, "expectedSqlDatabaseName": "MyDmsVn_LaptopIT_" + "1" * 32,
                      "sqlTlsMode": "Verified"}
            args = argparse.Namespace(task="Live", backend_tools_sha=tools_sha, prepare_fixture=True,
                                      scenario="SalesDraft", config_path=config_path, allow_encrypted_loopback=False)

            def run(argv, **kwargs):
                self.assertEqual(argv[0], "git")
                return subprocess.CompletedProcess(
                    argv, 0, '"--describe-laptop-native-audit" "LaptopNative.WindowsProtectedAudit.v1"')

            for bad_config in (None, config | {"expectedSqlDatabaseName": "Development"},
                               config | {"sqlTlsMode": "EncryptedLoopback"}, config | {"schemaTarget": 18}):
                if bad_config is not None:
                    config_path.write_text(json.dumps(bad_config), encoding="utf-8")
                runner = workflow.Runner(output, {"commands": []}, run)
                with self.subTest(config=bad_config), patch.object(workflow, "checkout", return_value={"tree": tree}), \
                        patch.object(workflow, "check_host_profile_inputs"), \
                        patch.object(workflow, "open_private_config", side_effect=lambda path: path.open(encoding="utf-8")):
                    with self.assertRaises(workflow.Blocked):
                        workflow.backend_task(args, runner, pin, tree, source, tools)
                    self.assertEqual([step["name"] for step in runner.receipt["commands"]], ["native-audit-source"])

    def test_live_failure_receipt_classifies_blockers_without_losing_provider_progress(self):
        from unittest.mock import patch

        lock = workflow.read_json(ROOT / "backend-contract.lock.json")
        pin = lock["source"]["commit"]
        tree = workflow.read_json(ROOT / lock["corpus"]["receiptPath"])["tree"]
        tools_sha = "c" * 40
        for label, code, steps, expected in (
            ("certificate", "CertificateNotTrusted", None, "BLOCKED"),
            ("publish", "HostSdkUnavailable", [("Publish", "FAIL")], "BLOCKED"),
            ("late blocker", "PrivateSecretFileRequired",
             [("Publish", "PASS"), ("Create", "PASS"), ("Migrate", "FAIL")], "BLOCKED"),
            ("execution", "SqlError18452", [("Publish", "PASS"), ("Create", "FAIL")], "FAIL"),
        ):
            with self.subTest(label=label), tempfile.TemporaryDirectory() as tmp:
                folder = Path(tmp).resolve()
                output, tools, source = (folder / name for name in ("output", "tools", "source"))
                output.mkdir()
                host = source / workflow.HOST
                profile = host / workflow.PROFILE
                profile.parent.mkdir(parents=True)
                profile.touch()
                (host / workflow.HOST_LOCK).touch()
                (host / "global.json").write_text('{"sdk":{"version":"test"}}', encoding="utf-8")
                for script in ("dev/Test-LaptopEnvironment.ps1", "tests/Test-LaptopDevSql.ps1"):
                    entry = tools / "scripts" / script
                    entry.parent.mkdir(parents=True, exist_ok=True)
                    entry.touch()
                catalog = tools / "scripts/dev/fixtures/schema13-live.json"
                catalog.parent.mkdir()
                catalog.write_text(json.dumps({"schemaVersion": 1, "profile": "schema13-live",
                                               "purpose": "Integration", "schemaTarget": 13}), encoding="utf-8")
                config_path = folder / "private.json"
                config_path.write_text(json.dumps({
                    "schemaVersion": 1, "executionMode": "LaptopNative", "backendSourceSha": pin,
                    "toolsSha": tools_sha, "purpose": "Integration", "schemaTarget": 13,
                    "fixtureProfile": "schema13-live", "fixtureId": "1" * 32,
                    "expectedSqlDatabaseName": "MyDmsVn_LaptopIT_" + "1" * 32,
                }), encoding="utf-8")
                args = argparse.Namespace(task="Live", backend_tools_sha=tools_sha, prepare_fixture=True,
                                          scenario="SalesDraft", config_path=config_path,
                                          allow_encrypted_loopback=False)

                def run(argv, **kwargs):
                    if argv[:2] == ("dotnet", "--version"):
                        return subprocess.CompletedProcess(argv, 0, lock["toolchain"]["dotnetSdk"])
                    if argv[0] == "git":
                        return subprocess.CompletedProcess(
                            argv, 0, '"--describe-laptop-native-audit" "LaptopNative.WindowsProtectedAudit.v1"')
                    target = Path(argv[argv.index("-OutputPath") + 1])
                    if "-Scope" in argv:
                        target.mkdir()
                        (target / "environment.json").write_text(json.dumps({
                            "schemaVersion": 1, "executionMode": "LaptopNative", "status": "PASS",
                            "scope": "Build", "sdk": "test", "sql": None, "backendSourceSha": pin,
                            "toolsSha": tools_sha, "profileSha256": workflow.sha256(profile),
                            "lockSha256": workflow.sha256(host / workflow.HOST_LOCK),
                        }), encoding="utf-8")
                        return subprocess.CompletedProcess(argv, 0, "")
                    if steps is not None:
                        target.mkdir()
                        rows = {name: status for name, status in steps}
                        scenarios = [dict(name=name, status=rows.get(name, "NOT_RUN"))
                                     for name in workflow.SMOKE_STEPS]
                        counts = {key: sum(case["status"] == status for case in scenarios)
                                  for key, status in (("passed", "PASS"), ("failed", "FAIL"), ("notRun", "NOT_RUN"))}
                        (target / "laptop-verification.json").write_text(json.dumps({
                            "schemaVersion": 1, "executionMode": "LaptopNative", "backendSourceSha": pin,
                            "toolsSha": tools_sha, "schemaTarget": 13, "fixtureProfile": "schema13-live",
                            "scenarios": scenarios, **counts,
                        }), encoding="utf-8")
                    return subprocess.CompletedProcess(argv, 1, f"LaptopNative.{code}\npassword=never-save")

                receipt = {"commands": []}
                runner = workflow.Runner(output, receipt, run)
                with patch.object(workflow, "checkout", return_value={"tree": tree}), \
                        patch.object(workflow, "open_private_config", side_effect=lambda path: path.open(encoding="utf-8")):
                    with self.assertRaises(workflow.Blocked if expected == "BLOCKED" else ValueError) as raised:
                        workflow.backend_task(args, runner, pin, tree, source, tools)
                    if expected == "FAIL":
                        self.assertNotIsInstance(raised.exception, workflow.Blocked)
                self.assertEqual(receipt["sql"]["status"], expected)
                self.assertNotIn("never-save", json.dumps(receipt))
                if expected == "BLOCKED":
                    self.assertIn(code, receipt["sql"]["reason"])
                if steps is not None:
                    observed = receipt["sql"]["providerProgress"]
                    self.assertEqual(observed["passed"], sum(status == "PASS" for _, status in steps))
                    self.assertIn("providerSmokeSha256", receipt["sql"])
                else:
                    self.assertNotIn("providerProgress", receipt["sql"])

                if os.name == "nt":
                    main_output = folder / "main"
                    with patch.object(workflow, "Runner", side_effect=lambda target, receipt: type(runner)(
                            target, receipt, run)), patch.object(workflow, "checkout", return_value={"tree": tree}), \
                            patch.object(workflow, "open_private_config", side_effect=lambda path: path.open(encoding="utf-8")):
                        code = workflow.main([
                            "--execution-mode", "LaptopNative", "--task", "Live", "--scenario", "SalesDraft",
                            "--prepare-fixture", "--config-path", str(config_path), "--output-path", str(main_output),
                            "--backend-source-path", str(source), "--backend-tools-path", str(tools),
                            "--backend-tools-sha", tools_sha,
                        ])
                    persisted = workflow.read_json(main_output / "laptop-verification.json")
                    self.assertEqual(code, 2 if expected == "BLOCKED" else 1)
                    self.assertEqual(persisted["status"], expected)
                    self.assertEqual(persisted["sql"], receipt["sql"])
