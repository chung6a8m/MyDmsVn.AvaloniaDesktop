# AD-00C Grid Qualification Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox syntax for tracking.

**Goal:** Deliver a reproducible virtualized-grid candidate with continuous editing, trustworthy diagnostics, and a laptop verification handoff.

**Architecture:** Retain the isolated AD-00B spike and its edit model. Build a pinned, minimally patched grid from imported source, then integrate a selectable renderer and mode-aware measurements. Keep runtime/shell and editor-adoption decisions explicit.

**Tech Stack:** net10.0 / SDK 10.0.404; Avalonia and Dock 12.2.0; ProDataGrid source 8ea600f0659664a1ec572716a261f6c349a02de4; xUnit v3.

**Spec:** [AD-00C design](../specs/2026-12-01-ad-00c-grid-qualification-design.md).

## Global Constraints

- Work only on the branch based on merged PR #2, `67a1fd6f07914829e5640ad792877e090ed402f9`; never merge the new PR automatically.
- Keep net10.0, SDK 10.0.404, exact declared NuGet dependencies and locked restore. No hidden feed, external checkout, committed binary or private signing key is required by builds.
- Preserve the synthetic 10,000-row by 40-column fixture and 1280 by 800 comparison window. Retain a selectable Nested baseline and historical FAIL evidence.
- Preserve raw numeric text and the deliberate OneWay display boundary, LineId, Gift, keyboard navigation, one commit, cancellation and Dock session identity.
- Native composition and platform support are not inferred from headless tests. Missing scenarios remain NOT_RUN. No arbitrary timing threshold becomes a product SLO.
- Source-authored .NET/docs files use UTF-8 BOM + CRLF. Imported vendor bytes remain exact under narrow manifest-verified exceptions. Frozen backend fixtures are unchanged.
- Every dotnet invocation in this environment uses AVALONIA_TELEMETRY_OPTOUT=1 and DOTNET_CLI_TELEMETRY_OPTOUT=1.

## Review Focus

- A requested Virtualized mode can execute retained fallback; the diagnostic and its negative test must show the effective path (Task 2).
- Offscreen active editors must retain input focus and raw state without reparenting on ordinary layout (Task 1).
- Commit/cancel, row changes and document disposal must release old editors instead of leaking or retaining callbacks (Tasks 1 and 2).
- Drawing surfaces can have zero row/cell controls; native launch must validate meaningful display state and record automation-driven row materialization separately (Task 3).
- A patched project dependency must carry its own identity, source manifest and notices through clean restore/publish on each RID (Tasks 1 and 3).

### Task 1: Reproducible dependency and editor attachment fix

**Files:**
- Create `spikes/ad-00b/ProDataGrid.Patched/Avalonia.Controls.DataGrid.csproj`, selected upstream C# and Themes XAML, `upstream.json`, `README.md` and generated lockfile.
- Create `tools/verify-prodatagrid-source.py` and focused tooling tests for mutated/missing/unexpected imported bytes.
- Modify `.gitattributes`, `.editorconfig` and `tools/verify_repository.py` only for narrow verified upstream-source handling.
- Modify spike app project, app/test lockfiles and `spikes/ad-00b/package-notices.py` for the project-backed grid and its versioned notices.
- Create `spikes/ad-00b/GridLookupDock.Spike.Tests/VirtualizedEditorHeadlessTests.cs` and a test-only candidate setup helper if needed.

**Interfaces:**
- Consumes the existing SalesGridView, EditCellController and exact ProDataGrid source API.
- Produces one assembly named Avalonia.Controls.DataGrid with explicit version `12.2.0-mydmsvn.1`, source/patch provenance and a single active-editor attachment patch. Public theme resource paths remain unchanged.
- Produces `python tools/verify-prodatagrid-source.py` as an offline, fail-closed integrity check.

- [ ] Import only grid C# and Themes XAML from the pinned commit; record upstream and effective per-file SHA-256 values, source selection and notices. Keep a mechanical import commit separate from the presenter fix. Use exact Avalonia and FormulaEngine package references at 12.2.0, no upstream build/keypair dependency.
- [ ] Add the behavioral regression before modifying the presenter: virtualized quantity editor receives '-', stable layout, horizontal end/return, then '7'; assert same LineId/editor ownership, focus true, raw and editor '-7', caret 2, commit count 0. Observe the unpatched failure and retain command/result evidence.
- [ ] Patch SyncFlatCells to keep unchanged active editor visual/logical attachment and data context; remove only obsolete cells. Exercise horizontal resize/layout, edit transition and cancel cleanup. Do not restore focus through a callback.
- [ ] Verify package identity, themes and notices; run focused tests and full spike suite. Run the source verifier and tooling tests. Record any native gap without asserting native acceptance.
- [ ] Commit import and functional changes with scope-specific messages and provide red/green evidence to the task reviewer.

### Task 2: Eligible column configuration and trustworthy measurements

**Files:**
- Modify `spikes/ad-00b/GridLookupDock.Spike/Views/SalesGridView.axaml`, its code-behind and `App.axaml`.
- Add `spikes/ad-00b/GridLookupDock.Spike/Views/SalesGridRendering.cs` if useful for the single shared configuration.
- Modify `spikes/ad-00b/GridLookupDock.Spike/Diagnostics/GridProbe.cs` and associated tests, including `VirtualizationHeadlessTests.cs`.
- Add focused tests for fallback, rowless display, active editing, mode changes and repeated horizontal/vertical round trips.

**Interfaces:**
- Consumes the patched assembly and original edit state from Task 1.
- Expose a constructor/configuration path to choose Nested or Virtualized before grid realization; Virtualized becomes the candidate default and Nested remains available for comparison. Keep the parameterless AXAML constructor supported.
- GridMetrics keeps existing compatible fields where practical and adds requested mode, effective backend/fallback, logical rows, visual cells, owned cells/content and actual editor identity/focus. Unavailable internal diagnostics throw or report an explicit unavailable state.

- [ ] Write the probe regression showing Flat retained fallback has populated cells even though row-descendant enumeration reports zero; assert nonzero grid-wide and row-owned counts and fallback state. Write a rowless candidate case that asserts a real surface and expected display-column plans.
- [ ] Configure all 40 columns with compatible binding metadata and typed accessors; preserve existing binding paths/modes and raw numeric strings. Load Flat theme resources, use fixed RowHeight 32, explicit widths and column headers.
- [ ] Implement mode-aware probe using public APIs where possible and a narrow pinned-version diagnostic adapter for internals where necessary. Do not instrument CellPrepared/CellClearing and change the renderer under measurement. Account for the real cells viewport and one compatibility edit row.
- [ ] Preserve an explicit Nested baseline test. Test candidate horizontal-only, vertical-only and combined scrolls, repeated round trips and follow-on typing, Gift traversal, commit/cancel and existing Dock scenarios. Fix failures with root-cause evidence within this scope.
- [ ] Record phase-separated repeated measurements without arbitrary performance gates. Run the full spike suite and commit.

### Task 3: Native workflow, decisions and laptop handoff

**Files:**
- Modify `spikes/ad-00b/GridLookupDock.Spike/App.axaml.cs`, startup/window wiring, `Diagnostics/NativeLaunch.cs`, `native-launch.py` and `.github/workflows/ad-00b-spike.yml`.
- Add a Windows laptop qualification script under `spikes/ad-00b/` if it materially makes exact-head build/publish/evidence reproducible.
- Create `docs/evidence/ad-00c/README.md`, `docs/decisions/ad-00c-grid-qualification.md` and `docs/development/prompts/ad-00c-laptop-verification.vi.md`.
- Update spike README, dependency inventory, roadmap index/blueprint, decision index, test acceptance matrix and relevant AD-00 plan references.

**Interfaces:**
- Consumes selectable rendering modes and extended GridMetrics from Task 2.
- Native command-line supports an explicit renderer choice plus an optional probe report path; unknown arguments fail clearly. Native receipts record effective renderer and patched assembly identity.
- The laptop prompt contains exact clone/checkout, SDK, locked restore, tests, publish, native cases, evidence locations and fallback decision steps; it discovers the PR's latest SHA and verifies that SHA rather than trusting a stale branch label.

- [ ] Test native receipt validation against a valid surface, retained fallback and invalid/empty receipts; preserve expected RID/fixture checks and nonzero test gates. Launch the actual published package outside its installation directory.
- [ ] Run source integrity in CI, record patched assembly/source/lock hashes, package notices and preserve three-OS tests/publish/native launch scope. Keep telemetry opt-outs for repeatable builds. Add no runtime downloads beyond declared dependencies.
- [ ] Record observed evidence and remaining native scenarios. Preserve AD-00B history. Add AD-00C to roadmap and blueprint with truthful status. Document Owner-authorized AD-01A neutral-shell dependency amendment; leave AD-01A NOT_STARTED, keep editor-dependent adoption gated by AD-00C.
- [ ] Write the complete Vietnamese Codex laptop prompt: start from observed PR HEAD, protect unrelated work, measure disk before one-RID build, run automated checks, then verify actual Windows input/focus/IME/DPI/Dock. Record PASS/FAIL/NOT_RUN with raw artifacts and environment; completed Telex is distinct from active native composition. No automatic merge, purchase, release or arbitrary threshold.
- [ ] Include fallbacks: retain Nested only after measured workload-limit acceptance; otherwise evaluate current licensed TreeDataGrid on the same fixture; preserve raw-edit semantics and report license needs without purchasing. TableView and a broad custom framework are not the next remedy. Any laptop fix is committed to a reviewable branch and reverified on its final SHA.
- [ ] Run repository validator, full tooling and contract gates, full spike suite, self-contained publish/notices/native launch available locally, and final-HEAD CI. Open a separate PR, include evidence links and keep laptop/native gaps explicit.
