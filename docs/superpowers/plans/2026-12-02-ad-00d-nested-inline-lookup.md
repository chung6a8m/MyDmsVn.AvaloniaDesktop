# AD-00D Nested inline lookup implementation plan

> **For agentic workers:** Use superpowers:subagent-driven-development or the equivalent native workflow to execute the tasks. The Owner explicitly requested implementation and a new PR from main in the same turn.

**Goal:** Build a document product editor that operates inside the selected grid cell using Nested and the official ProDataGrid package, and prepare an exact-source laptop verification handoff.

**Architecture:** Reuse the PR #4 numeric editing, focus, Dock and diagnostic work that remains relevant to Nested. A product editor uses a text cell with an anchored result popup, a distinct pending query/highlight/accepted candidate, and a document-owned edit identity; successful grid completion applies the product tuple to the existing line. Application adapters own behavior; the grid is an unmodified package.

**Tech Stack:** .NET 10, SDK 10.0.404, Avalonia 12.2.0, ProDataGrid 12.2.0, Dock 12.2.0, CommunityToolkit.Mvvm 8.4.2, xUnit v3.

**Spec:** [Inline product lookup](../../architecture/inline-product-lookup.md), [OWN-AD-02](../../decisions/OWN-AD-02.md).

## Global constraints

- Branch from observed main `67a1fd6f07914829e5640ad792877e090ed402f9`; PR #4 `5abca92cf2929891b2248bd4f5fd7631c00424ab` is a reuse source, not the PR base.
- Use official `ProDataGrid [12.2.0]`; no project reference to a patched grid, vendored runtime grid source, hidden feed or sibling-checkout dependency.
- Requested and effective editor renderer is Nested, with the standard Fluent theme. Historical Virtualized experiments are evidence, not supported runtime modes in this increment.
- Keep the existing synthetic spike boundary. No backend writes, authentication implementation, posting, persistent drafts or claim that AD-04A is delivered.
- Product choice preserves `LineId`, `SaleLineId`, quantity, price and Gift; duplicate products on separate lines remain allowed.
- Pending text, highlighted option, accepted candidate and committed product are separate. Invalid/unresolved text blocks explicit navigation; abandoning focus may discard pending search but cannot silently change the product.
- First-character entry, popup navigation, Enter, Tab/Shift+Tab and two-stage Escape are required; old responses must not update another query, line, edit or disposed document.
- Owner-deprioritized UIA TextPattern selection, active native composition, mixed DPI, screen-reader speech and Dock Light tab contrast remain disclosed limitations, not new decision blockers.
- Record actual commit/environment/package identity and counts. Headless, package launch and native input evidence remain distinct; laptop results start NOT_RUN.
- Human docs and .NET sources use UTF-8 BOM + CRLF; portable tools/JSON/YAML use UTF-8 LF; frozen contracts are unchanged.

## Review focus

1. Reused cell editor receives a late response for the previous line; the current line must remain unchanged.
2. Popup pointer focus or a double Enter/Tab event applies a candidate twice or moves twice; one accepted edit must produce one transition.
3. Escape after a pending query, or invalid text on Tab, mutates the original tuple; original identity/value must be preserved.
4. Product editing routes into numeric validation because it is also a TextBox; Qty/Price/Gift regressions must continue to pass.
5. A package or launcher silently loads the old fork or reports the configured enum rather than the effective backend; receipts must identify the actual loaded assembly and Nested backend.

## Task 1: Reuse relevant source and qualify official Nested runtime

**Files:** `spikes/ad-00b/GridLookupDock.Spike/{LaunchOptions.cs,MainWindow.axaml.cs,Views/SalesGridRendering.cs,Diagnostics/**}`, existing official csproj/locks, `native-launch.py`, `.github/workflows/ad-00b-spike.yml`, selected existing regression tests.

**Interfaces:** Preserve existing CLI options for culture, fixture and report; accept `--renderer nested`, reject unsupported modes; add bounded `--rows 1..10000` with 100 Sales rows by default. Preserve existing snapshot request/response mechanism, with `AD00D_SNAPSHOT_DIR` and a compatibility alias for historical tooling.

- [x] Verify clean main baseline: repository validator and 50 spike tests pass.
- [x] Transfer relevant PR #4 application and regression files; preserve official package references/locks and standard App theme.
- [ ] First run updated tests that expect Nested/default Sales/row controls to expose candidate defaults and provenance assumptions.
- [ ] Adapt mode selection, package receipts, native launcher and tests to official Nested; retain meaningful numeric/focus/Dock regression assertions.
- [ ] Verify locked restore, selected regressions and launcher tooling; record source-reuse scope and historical evidence without transferring PASS claims.

## Task 2: Inline product transaction and cell editor

**Files:** `Editing/SalesLineVm.cs`, new product edit state/controller under `Lookup/`, `Workspace/DocumentSession.cs`, lookup editor/control and grid adapter under `Views/`, new behavioral tests in `GridLookupDock.Spike.Tests`.

**Interfaces:** `SalesGridView` receives a `DocumentSession` for document-owned lookup lifetime while retaining the collection constructor used by numeric fixtures. `SalesLineVm.ProductText` provides display code (or invariant ID); `ApplyProduct(ProductOption)` updates the tuple consistently. Exact private controller decomposition is an implementation choice documented in the technical spec; `IProductLookup.SearchAsync` remains the provider port.

- [ ] Write and observe failing behavior tests for typing into the Product cell, state/identity preservation, invalid commit, cancellation and stale responses.
- [ ] Implement a text editor with nonfocusable popup result presentation and explicit selection; do not instantiate lookup controls for every display cell.
- [ ] Route edit preparation/validation/ending by field identity. Complete product changes through the grid edit lifecycle; detach handlers and fence queries on editor reuse/end/document disposal.
- [ ] Implement current-result admission and unique text resolution, explicit Enter/Tab/Shift+Tab, popup key ownership and two-stage Escape; clicking a result selects it without accidental grid focus commit.
- [ ] Verify real headless key/pointer input paths and deterministic provider races; keep numeric and Dock regressions passing.

## Task 3: Diagnostics and native verification evidence

**Files:** `Diagnostics/InteractiveSnapshots.cs`, native launch/tooling tests, evidence metadata under `docs/evidence/ad-00d/`, laptop prompt under `docs/development/prompts/`.

**Interfaces:** Snapshot receipts expose committed product tuple and current inline session/query/selection without mutating input. The laptop dossier keys native runs by tested source SHA and records actual loaded package, environment, commands and nonzero test counts.

- [ ] Add non-mutating diagnostic assertions for inline product state and inspect the actual assembly/backend.
- [ ] Verify Windows/Linux/macOS packaging where CI runs; use existing X11 input automation for applicable native evidence and extend or explicitly distinguish its toolbar scope.
- [ ] Import the exact `PR4_InlineLookup_Evidence_2026-12-02.zip` as historical evidence with its hash and limitations.
- [ ] Provide native cases, report format and a Codex prompt that resolves the new PR, tests its observed HEAD, records failures with reproduction evidence, and attaches sanitized results to the same PR dossier. Address confirmed runtime findings in a separate engineering change and retest the affected source SHA.

## Task 4: Decision, review and PR handoff

**Files:** `OWN-AD-02.md`, architecture/spec, roadmap, acceptance matrix, build/run docs, AGENTS/README and evidence index.

- [ ] Record the Owner's approved renderer decision and the superseded selection direction, while preserving historical results and future product boundaries.
- [ ] Run applicable repository, tooling, contract and complete spike suites; run targeted independent review of implementation and documentation.
- [ ] Fix material findings, verify final source, commit and push a new branch; create a PR targeting `main` without merging other PRs.
- [ ] Report actual CI and local evidence, the PR URL, material limitations and the ready-to-use laptop verification prompt.

## Execution record

The temporary controller ledger lives under `artifacts/ad-00d/implementation-progress.md`. Durable results belong to the PR evidence dossier and PR body. Source changes and evidence-only commits name the tested runtime SHA separately where necessary.
