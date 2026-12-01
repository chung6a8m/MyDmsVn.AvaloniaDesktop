# AD-00C — Grid virtualization and editor qualification

## Authorization and scope

On 2026-12-01 the Owner requested merging fixed PR #2, implementing the preceding grid-remediation proposal in a separate PR, and supplying a Codex prompt for native verification on the Owner's laptop, including fallback options. PR #2 was merged as `67a1fd6f07914829e5640ad792877e090ed402f9` after review of `efdc7a42662c3b1856aea427e50bc0f072906a5e`, the two Gift regressions and final-head CI.

This increment improves the isolated synthetic spike. It does not implement the production Sales editor, backend mutations, or the AD-01A runtime projects. The approved proposal also permits documenting a narrower AD-01A dependency: accepted Dock plus neutral document content may support runtime/shell development while editor adoption awaits qualification.

## Problem and evidence

ProDataGrid 12.2.0 at upstream `8ea600f0659664a1ec572716a261f6c349a02de4` defaults to Nested. The 10,000-row, 40-column, 1280 by 800 fixture retains 920 populated cells for 23 realized rows. Virtualized requires Flat resources, a fixed row height, supported columns and compatible typed value accessors. The original XAML bindings have non-null default anchors and force retained fallback. The old probe incorrectly counts zero cells in that Flat fallback because cells are row siblings.

A focused headless comparison activated the surface with equivalent programmatic bindings and typed accessors. Idle state had 23 logical rows and zero cell controls. Editing retained 40 populated cells in one compatibility row and one attached editor. Horizontal scrolling detached and reattached that editor; raw '-' survived but the next '7' was ignored because focus was lost. Nested passed the same case. These are observed headless results, not native IME qualification.

## Selected approach and alternatives

Use the built-in Virtualized path and a small source patch that preserves unchanged editor attachment. Import the exact grid source and themes into a normal project within the spike. Keep original bytes and per-file provenance, separate the import from the functional patch, and reference published FormulaEngine packages at the exact existing version. Build only from repository files and declared NuGet sources.

The retained Nested strategy remains selectable for comparison and a possible measured-cost exception. Such an exception requires explicit workload limits, evidence and a recorded decision; it does not turn the original horizontal criterion into PASS. If required Sales behavior remains incompatible, evaluate current TreeDataGrid on the same fixture after verifying an applicable license. TableView is not an editable/horizontal-virtualization replacement. A broad custom grid or fork is outside this increment.

## Required behavior

- Preserve focus and the same active edit session during horizontal layout when its row and column have not changed. Detach only obsolete cells or on a real lifecycle transition. No repeated Focus/BeginEdit workaround.
- Preserve raw quantity and price strings, caret/selection, culture, LineId, duplicate-product identity, Gift, commit/cancel and Tab/Shift+Tab behavior. Keep numeric display bindings OneWay and Gift TwoWay as appropriate.
- Expose requested and effective rendering modes, fallback, retained row-owned cells and content, grid-wide visual cells, logical visible rows, display columns and active editor identity separately. Unknown diagnostics fail explicitly rather than returning fabricated zeros.
- Accept rowless surface rendering only with independent evidence of a nonempty, correctly configured display. Include negative tests for retained fallback and unsupported columns. Instrumentation must not subscribe to cell lifecycle events that force fallback.
- Retain the 10,000 by 40 baseline and explicit Nested mode. Distinguish a single compatibility edit row from retained display rows. Measure horizontal, vertical and combined operations separately; repeat round trips to detect accumulation. Do not define a product SLO from a CI timing.
- Package receipts name source SHA, upstream SHA, patch revision, assembly identity/hash, RID, lock hashes and measured mode. Original NuGet evidence remains historical and is not relabeled as patched evidence.
- Native launch, native interaction, IME composition and headless tests remain distinct. The requested laptop prompt covers exact-head Windows qualification and fallback decisions; unavailable scenarios are NOT_RUN with a reason.

## Project constraints

Use net10.0, SDK 10.0.404, Avalonia/Dock 12.2.0 and xUnit v3 already pinned by the repository. Keep all imported backend bytes unchanged. Preserve third-party MIT notices. Never copy an upstream private signing key. If friend-assembly compatibility requires a public key, only public-key material may be used and its role must be documented.

Repository-authored Windows-oriented files use UTF-8 BOM and CRLF. Imported third-party source uses narrowly scoped byte-preserving rules with an independent digest verifier. No broad validator bypass. No binary dependency checked into git, hidden local feed, submodule or mutable external checkout required for build.

The new PR remains open for review. This request authorizes merging PR #2 only. Paid adoption, upstream publication and product release are separate actions. The laptop check is specifically requested for this increment, not a recurring laptop gate.

## Completion evidence

Implementation includes meaningful red/green focus and probe regressions, a full headless suite, repository/contract gates, self-contained package validation and CI on the final branch HEAD. Native scope is recorded honestly. AD-00C may remain IN_PROGRESS pending the requested laptop/native decision; AD-01A is not marked implemented merely by amending its dependency.
