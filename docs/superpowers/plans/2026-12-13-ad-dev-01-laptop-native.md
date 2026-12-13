# AD-DEV-01 — LaptopNative Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.
>
> Skill availability follows repository policy: when those optional skills are unavailable, execute the same tasks with Git/PowerShell/Python/.NET and independent review. Do not block the Owner on installing a plugin.

**Goal:** Make daily laptop A and Client-driven Backend verification select LaptopNative, explicit FDD publication and native SQL with reviewable evidence.

**Architecture:** A small Client workflow adapter owns task selection and Client publication. A separately pinned Backend provider owns Host publication, SQL preparation and Host lifecycle. Product source pins, runtime boundaries and existing CI graphs remain intact.

**Tech Stack:** PowerShell on Windows x64, Python 3.11+ repository tooling, pinned .NET SDK, existing Avalonia FDD verifiers, Backend native SQL provider from VPS-DEV-01.

**Spec:** [OWN-AD-04](../../decisions/OWN-AD-04.md), [LaptopNative](../../development/laptop-native.md), [acceptance](../../testing/ad-dev-01-acceptance.md).

**Handoff state:** Documentation only. Code NOT_STARTED, wrappers NOT_IMPLEMENTED, native Windows/SQL NOT_RUN. This plan is not evidence that any task below is complete. Live status belongs to [roadmap](../../roadmap/README.md).

## Global Constraints

- No Docker, Compose, WSL, Testcontainers, implicit instance/LocalDB/Default fallback or availability subprocesses on laptop A.
- Release publications explicitly select LaptopWinX64, Release, win-x64, SelfContained=false. Ordinary builds and SQL-free OpenAPI harness retain their own graphs.
- Preserve Client profile/RID-free locked restore; Backend Host restore selects its separate LaptopWinX64 lock graph. Never reuse incompatible assets after changing restore mode.
- Exact Client SHA, Backend product SHA and tools SHA are separate. Host/migrator/scripts/product assemblies must come from product pin; tooling must not substitute its checkout's product code.
- No automatic pin/SDK/package/lockfile/corpus update, CI workflow/matrix/check-name change, runtime SQL dependency or sibling-repo build dependency.
- New fixture/preflight/Start behavior must preserve verified TLS, least privileges, Dev/B data, draft/pending and process ownership. Start never initializes/migrates/resets.
- No merge, deploy or release publication authorization follows from this plan. B remains NOT_REQUESTED. Only Owner-assigned code work executes these tasks.

## Task 1 — Observe sources and lock the provider contract

**Files to read:** `AGENTS.md`, `backend-contract.lock.json`, `docs/development/laptop-release.md`, `tools/capture-pinned-openapi.py`, `tools/capture_evidence.py`, `tools/laptop_publish.py`, `build/packaging/README.md`, and the VPS-DEV-01 spec/acceptance in Backend.

- [ ] Observe fresh branch/HEAD/status/remotes and existing PR; preserve unrelated edits. If this documentation PR is open, extend its branch; if merged, branch from fresh main. Do not force push.
- [ ] Mark AD-DEV-01 IN_PROGRESS when code starts. Record existing Client pin and exact provider `toolsSha`; never use a floating branch name as an execution identity.
- [ ] Agree the interfaces in the spec: `-ExecutionMode LaptopNative`, backend source/tool paths and SHAs, task/project/scenario allowlists and config/receipt schemas. Add implementation detail only where source inspection requires it.
- [ ] Inspect backend provider readiness at the chosen tools SHA. Without it, finish Client publication, routing, harness and isolated adapter tests; mark real live gate BLOCKED. Do not claim completion by substituting CI bootstrap.

**Check:** source/contract note distinguishes backendSourceSha from toolsSha, native provider support and unimplemented scenarios; no product pin or frozen file has changed.

## Task 2 — Implement Client publication entry and an independent guard

**Create:** `tools/laptop/Publish-LaptopClient.ps1`, a small shared helper under `tools/laptop/` only if needed, and a project-scoped publish guard file if the existing targets cannot express it cleanly.

**Modify only as needed:** `src/MyDmsVn.AvaloniaDesktop/MyDmsVn.AvaloniaDesktop.csproj`, `spikes/ad-00b/GridLookupDock.Spike/GridLookupDock.Spike.csproj` to import that guard independently of `.pubxml`; existing `LaptopWinX64.pubxml` validation; tooling tests listed below. No global laptop defaults.

**Interface:** `-ExecutionMode LaptopNative -Project Runtime|Spike -OutputPath <new-owned-path>`; source SHA and output receipt obtained from the inspected Client checkout.

- [ ] Validate mode, Windows/x64 target, selected project, SDK and a new owned output path before invoking publish. Missing SDK/runtime is reported with scope; no install or profile fallback.
- [ ] Use the existing Client locked-restore graph without `-r` or PublishProfile. Publish with explicit `-c Release -r win-x64 --self-contained false -p:PublishProfile=LaptopWinX64`, existing no-trim/no-AOT options and matching `--no-restore` assets.
- [ ] Pass explicit laptop execution context to the executable's publish guard. The guard must load even when PublishProfile is omitted and reject wrong/missing profile, wrong RID, wrong configuration or self-contained output for marked laptop publish. Do not require the profile for normal build/test/restore, libraries or CI.
- [ ] Collect actual evaluated properties and imported profile path/hash with the same property set used by publish. A filename/string search or report label alone is insufficient. Avoid secret-bearing binlogs.
- [ ] Reuse `tools/laptop_publish.py` and existing notices/native-smoke interfaces for Client artifacts. Reject stale/bundled runtime output and undeclared DLLs. Do not reuse this Client-specific validator for ASP.NET Host frameworks.
- [ ] Record required shared runtime and actual runtime when executed; a publish-only task records native smoke NOT_RUN. Publish only the selected app; do not create extra SCD/three-RID packages for this task.

**Meaningful checks:** actual runner/guard rejection of missing profile, wrong RID, SelfContained=true and stale output before productive publish; one valid app publish follows the required command graph. CI Default remains governed by existing gates, with no new local SCD publication to prove it.

## Task 3 — Implement task routing without accidental Backend/SQL work

**Create:** `tools/laptop/Invoke-LaptopVerification.ps1` and minimal helper(s) needed for command execution/receipts.

**Interface:** `-ExecutionMode LaptopNative -Task Build|Publish|OpenApi|Live`; Build/Publish use a project allowlist, OpenApi uses `-BackendSourcePath`, Live additionally requires `-BackendToolsPath -BackendToolsSha -ConfigPath -Scenario`.

- [ ] Keep Build/unit/contract selection on existing commands; no profile/RID, sibling lookup, SQL connection or container probe. Check only prerequisites used by the selected task.
- [ ] Publish delegates to Task 2. OpenApi maps the checked source Git checkout/object store to `--backend-git` of `tools/capture-pinned-openapi.py`, which creates its own verified archive, and preserves locked restore/build, HTTP route verification and strict receipt format; it does not call Host publication or SQL preparation.
- [ ] Live requires a known scenario and explicit product source/provider/config, then runs Backend preflight and consumes publication/fixture receipts. Never guess an adjacent directory or default SQL instance.
- [ ] Restrict allowed commands/actions by task. Missing provider, SQL, certificate or schema stops the affected path; no automatic fallback. Log sanitized command/cwd/exit code through the execution boundary.
- [ ] Keep existing tools callable by current CI. Wrappers are the supported laptop entry; ordinary build/test commands remain valid during implementation under the same policy.

**Check:** Build and OpenApi succeed in a fixture environment without any SQL config/provider. Simulated missing live prerequisite causes non-success with no Host/SQL mutation or forbidden subprocess.

## Task 4 — Bind live verification to exact product and tools sources

**Modify:** the new adapter/helper; scenario registration metadata under `tools/laptop/` if required; live probe code only for a demonstrated native-adapter need, without changing business assertions.

- [ ] Resolve Client pin/candidate to full SHA/tree; verify a clean exact-SHA Git checkout for native provider Live/Host. A bare extracted archive is not accepted by that provider; OpenApi retains the existing internal archive path. Read the provider's exact `toolsSha`, compatibility contract and expected fixture/seed identity.
- [ ] Invoke Backend scripts from provider checkout with explicit `-SourcePath/-SourceSha/-ToolsSha` and checked config/output. Do not overwrite product source, copy the new profile into an old pin or build linked migrations from provider source.
- [ ] Verify Host+migrator+SQL scripts provenance and lock hashes before using artifacts. Require pre/post source integrity and reject receipt/artifact/source disagreement. If an older pin lacks the new project-imported publish guard, require the provider wrapper preflight/command/effective-property guard and record that coverage; do not transplant targets or claim old direct publish is guarded.
- [ ] Use catalog `schema13-live`, `schema18-catalog`, `schema23-security` as required by each probe, with synthetic actor grants, feature flags, fresh journal and independent SELECT-only oracle. Provider controls native schema preparation; do not translate CI scripts by changing environment gates.
- [ ] For integration preparation, require explicit Initialize with purpose Integration and ownership-protected database identity. Start validates an existing publication+fixture; it never initializes the durable Dev database implicitly.
- [ ] Wire only the supported scenarios and list native fault/helper gaps as NOT_RUN. Use bounded impact analysis to pick actual live smoke; do not rerun all historic feature suites to mark tooling green.
- [ ] Stop via ownership receipt only; test Stop/Resume preserve database, deployment identity, origin and Client draft/pending state. Never stop SQL service or delete unrelated output/state.

**Check:** a newer tools checkout cannot substitute its own Host/migrator; mismatched source, schema, DB, actor/grant or receipt fails before the relevant operation. Do not intentionally target a real unrelated database to test this: use fake adapters or an owned synthetic fixture.

## Task 5 — Add evidence that proves what ran

**Create/modify:** new receipt helper/schema/tests under `tools/laptop/`, an AD-DEV-01 evidence dossier under `docs/evidence/ad-dev-01/` when runs exist, and the PR report.

- [ ] Emit `laptop-verification.json`, schemaVersion 1, executionMode LaptopNative; include task/scenario, source/tool identities, tree state, command/exit records, lock/artifact hashes and statuses.
- [ ] Include actual evaluated publication/import fields only when publish occurs. Record `notApplicable` for build/harness. Keep strict OpenAPI/capture/import receipts untouched; cross-reference their hashes instead.
- [ ] For SQL runs include safe expected/actual server/database/version/schema identity, fixture/seed profile and role evidence. Redact connection strings, passwords, certificate secrets and raw credential-bearing process arguments.
- [ ] Bind Stop ownership to actual process start identity and artifact. Treat missing or altered receipt as an error, not permission to kill by name.
- [ ] Describe no-container evidence as the runner actions observed plus negative routing tests; do not claim machine-wide absence. Distinguish static tests, native startup, actual live SQL, CI and B.

**Check:** deliberately inconsistent receipts/artifact hashes and secret-bearing fake errors are rejected/redacted; a failed prerequisite cannot produce an overall PASS or positive test count.

## Task 6 — Run focused tests and the Windows evidence that remains

**Proposed tests:** `tests/tooling/test_laptop_workflow.py` for portable contract/receipt behavior, and `tests/tooling/laptop_workflow_contract.ps1` for the real PowerShell entry/guard on Windows. Reuse existing `test_package_notices.py` and `test_runtime_smoke.py` for FDD artifact coverage. Do not require a new test framework merely to run these cases.

- [ ] Use an injectable process/SQL boundary for negative command tests; assertion must inspect actual requested executable+arguments/actions. Never launch real Docker/WSL/Testcontainers as a negative test.
- [ ] Cover missing mode/profile, wrong RID/FDD, unknown task, missing SQL, wrong source/tools SHA, wrong DB/schema, unsupported fixture and forged receipt. Prove each failure prevents the specific subsequent action.
- [ ] Prove Build/OpenApi do not load SQL and retain default graphs, while Host restore/publish uses Backend's laptop lock. Verify exact pin is selected even if the tooling checkout has different migration sources.
- [ ] Run applicable existing tooling/contract gates, repository validator and whitespace checks. Observe existing CI Default results at actual HEAD; do not change workflows or use skip as PASS.
- [ ] On the Owner laptop, run one relevant Client FDD publish/native startup, Backend FDD publish/start on configured SQL Server, one supported live HTTPS/oracle scenario and a Stop/Resume preservation scenario. Select the smallest meaningful set for the changed paths; add a spike-specific check only if that path changes.
- [ ] Record OS, SDK, required/actual runtimes, SQL engine/schema, identities, hashes and counts. If native provider is unavailable or SQL2017 is incompatible, leave that gate BLOCKED/NOT_RUN and implementation IN_PROGRESS.

**Completion rule:** [AD-DEV acceptance](../../testing/ad-dev-01-acceptance.md) passes for the implemented scope, independent review findings resolved, exact tested SHA preserved. A docs-only check, headless test or CI SCD run cannot satisfy the Windows/native SQL gate.

## Task 7 — Update entry documents and hand off reviewable work

**Modify:** `AGENTS.md`, `README.md`, `docs/development/{codex-workflow,laptop-release,laptop-native,build-and-release}.md`, `docs/contracts/{backend-integration,openapi-capture}.md`, `docs/testing/{test-policy,ad-dev-01-acceptance}.md`, affected live-probe READMEs, roadmap and `.github/pull_request_template.md` as implementation makes their statements true.

- [ ] Replace NOT_IMPLEMENTED labels only for actual code, document exact runnable commands and remaining unsupported scenarios, and keep the native/CI boundary clear.
- [ ] Maintain docs links/encoding. Record AD-DEV-01 status manually as well as with the repository validator, whose current increment-ID regex does not recognize AD-DEV IDs; do not call that validator proof of this new dependency row.
- [ ] Review the final diff independently, fix material findings and repeat only affected checks. Preserve historical evidence and tested SHA; evidence-only follow-up commits do not invent runtime execution at a new code SHA.
- [ ] Push reviewable commits to the same open PR or create the implementation PR if docs have merged. Report dependencies and checks with real URLs. Do not merge/deploy or activate B.

## Review Focus

- Profile omission guard is outside profile import and scoped to publish; CI and ordinary restores stay unchanged.
- Source SHA actually controls Host/migrations/scripts, not only receipt strings; tools SHA and fixture version remain distinct.
- Native SQL setup has supported seed/identity/TLS behavior on the observed SQL2017 instance; CI bootstrap admission remains intact.
- Dev/B data, origin/epoch, draft/pending and process ownership survive restart; integration destructive work is isolated.
- Evidence is bounded to actual commands/scenarios, strict old receipt formats are intact and unfinished native gates remain visible.
