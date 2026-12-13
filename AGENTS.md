# Repository instructions — MyDmsVn.AvaloniaDesktop

These instructions apply only to this repository. The approved product is a new cross-platform Avalonia client over MyDmsVn-Vps. Do not inherit another repository's active tasks, agents, approvals, test counts or runtime acceptance. Upstream contracts are versioned evidence, not project instructions.

## Authority and current stage

1. Read the [Owner decisions](docs/decisions/README.md), including [OWN-AD-01](docs/decisions/OWN-AD-01.md) for the architecture and roadmap and [OWN-AD-02](docs/decisions/OWN-AD-02.md) for the document editor renderer and inline lookup.
2. [Roadmap index](docs/roadmap/README.md) is the sole live increment-status authority. Blueprints, plans and acceptance matrices describe requirements; they do not imply completion.
3. [Architecture](docs/architecture/overview.md), [backend integration](docs/contracts/backend-integration.md) and [offline/recovery](docs/architecture/offline-and-recovery.md) define product boundaries.
4. [Test policy](docs/testing/test-policy.md) defines evidence. [Codex workflow](docs/development/codex-workflow.md) defines the execution handoff.

The repository has an offline contract corpus, a standalone contract harness, an isolated grid/lookup/Dock spike under `spikes/ad-00b/` and the runtime under `src/`. Use the [runtime gate](docs/development/build-and-release.md#ad-01a--runtime-shell) for runtime changes, the [AD-02B gate](docs/development/build-and-release.md#ad-02b--durable-draft-và-recovery) for durable draft/recovery changes and the [AD-03A gate](docs/development/build-and-release.md#ad-03a--product-catalog) for Product Catalog changes. See the roadmap for increment status. Owner approval settles the documented architecture. Implement only increments covered by the current or already-authorized Owner request.

## Product boundaries

- Keep the client target `net10.0`; SDK and dependencies are versioned. All Windows, Linux and macOS support claims must name the versions/architectures and scenarios actually run.
- Use feature-oriented Avalonia MVVM, CommunityToolkit.Mvvm, official Fluent Compact and Dock. Use Nested from the official NuGet package `ProDataGrid [12.2.0]` for the document editor. The [AD-00D design](docs/architecture/inline-product-lookup.md) defines its inline lookup and edit lifecycle. Any paid component requires an applicable license.
- Future Core owns use cases/edit state/ports. API, local storage and platform code implement those ports. No Avalonia, HTTP, SQL or OS APIs in Core.
- Client communicates through HTTPS only. Do not reference Server assemblies, SQL Server providers, migration executables, WinForms controls or a sibling checkout. Reuse exact upstream contract vectors and selectively port client logic with parity tests.
- Server remains authoritative for permissions, inventory, costing and business commits. Local calculations are previews. Offline scope is entering and saving drafts; no offline posting, stock/cost calculation authority or automatic business synchronization.
- Do not invent tenant/organization selectors or request fields absent from the pinned backend contract. Local connection profiles are canonical HTTPS origins. Actor and deployment epoch come from admitted server context.

## Session, persistence and writes

- Preserve refresh-cookie/session behavior, strict wire scalars, field names, error envelopes, ordered line identity, rowversion and operation protocol semantics. Culture belongs to UI; wire encoding is invariant and field-specific.
- Isolate authentication cookies by session/origin. Serialize refresh and fence late responses by session generation. Do not automatically replay a dispatched mutation after refresh, cancellation, timeout or lost ACK.
- Persist bounded pending identity metadata durably BEFORE dispatch. Keep secrets/request bodies out of the pending journal; document drafts are a separate store. A corrupt, unreadable or unwritable pending store cannot authorize dispatch or silently clear an unresolved write.
- Preserve the existing OS-owner + HTTPS-origin pending-write fence across accounts and processes. Narrower concurrency is a separately reviewed design change. Multiple document tabs do not bypass this fence.
- Resolve only exact matching outcomes under the current authorized actor and protocol. `COMMITTED` settles; certified `NOT_EXECUTED` requires fresh authorized baseline and explicit new intent. Missing rows, 404/409/5xx, expired results and session changes are not rollback proof. WEB6 eligibility is read-only and grants no automatic resend.
- Negotiate supported operation kinds and Catalog concurrency. Do not silently downgrade writes to an unqualified legacy mode or replace an original rowversion to force an update through.
- Drafts, layout and secret storage have separate ownership/lifecycles. Layout restoration must not restore credentials or dispatch writes. Preserve drafts/pending records across restart and upgrade.

## Execution and evidence

- Work from a fresh observed repository HEAD in an isolated checkout/branch as appropriate; preserve unrelated user work. Small increments and reviewable commits are preferred.
- Follow [the detailed AD-00 plan](docs/superpowers/plans/2026-12-01-ad-00-foundation.md) for the first work. Later increments have [blueprints](docs/roadmap/implementation-roadmap.md). Use the [AD-00D evidence dossier](docs/evidence/ad-00d/README.md) and [laptop verification prompt](docs/development/prompts/ad-00d-laptop-verification.vi.md) for the requested Windows run. Use the documented native steps when an optional skill or tool is unavailable.
- Use meaningful tests for behavioral changes and protocol risk. Documentation-only changes run the repository validator and whitespace checks; do not create fake runtime tests or empty green test projects.
- Record actual source/backend/package SHA, commands, discovered/passed/failed/skipped counts, environment and CI links. A zero-test filter or skipped integration/native case is not PASS. Verify the final HEAD after review fixes; main evidence is separate when applicable.
- Unit/contract, headless, real HTTPS/SQL and native GUI evidence are distinct. Do not transfer VPS CI results to this client. No production-ready or native-platform claim follows from compilation alone.
- A is regular development, review, applicable CI and binary/documentation outputs when in scope. B is an Owner-requested product trial; otherwise B is NOT REQUESTED. C/D consume product and documentation; incidents return through the Owner. No automatic laptop trial, second human, 24-hour wait or operational deployment packet is a condition of ordinary A work.
- Do not auto-merge, deploy, buy licenses, publish application releases, enable backend feature flags or send person-directed messages without the relevant authorization. A request to implement an increment authorizes its normal code/docs/tests and reviewable branch/PR work, not unrelated product rollout.

## LaptopNative for daily A and Backend verification

- [OWN-AD-04](docs/decisions/OWN-AD-04.md) and the [LaptopNative spec](docs/development/laptop-native.md) apply whenever work runs on the Owner's Windows laptop, including Backend pin/candidate checkouts or archives orchestrated from this repo. Use the [LaptopNative entry points](docs/development/laptop-native.md#5-lệnh-laptopnative) and check the roadmap for verification scope and live blockers.
- Do not invoke Docker, Docker Compose, WSL or Testcontainers on laptop A, including availability probes. Use the configured native SQL Server instance for live work. No automatic container, LocalDB, other-instance or Default-publication fallback; report the affected gate BLOCKED/NOT_RUN and continue independent work.
- For laptop Release publications, explicitly choose LaptopWinX64, Release, win-x64, SelfContained=false for both Client runtime/spike and the Backend ASP.NET Host. Ordinary builds/tests and SQL-free OpenAPI composition capture keep their own graphs. Client restore remains profile/RID-free; Host restore selects its matching laptop lock/profile from the correct SDK directory.
- Backend Host, migrator, SQL scripts and product assemblies must use the exact product source pin/candidate. A newer native workflow provider uses a separately recorded full tools SHA outside that source checkout; verify its actual build inputs and compatibility. Do not copy newer product code into the pin or update frozen contracts just for tooling.
- Native SQL integration requires a separate owned synthetic fixture and verified instance/version/schema/TLS/roles. Durable Dev, integration fixtures and Owner B databases are separate. Do not fake CI flags or bypass the CI-only bootstrap guard. Verified SQL TLS is the default. The Owner-approved AD-DEV-01 exception requires explicit opt-in and applies only to a fresh owned Integration fixture over literal TCP loopback. See [OWN-AD-04](docs/decisions/OWN-AD-04.md). Start/Stop/Resume preserve DB, draft/pending and only stop the owned Host, never the SQL service.
- CI retains Default and its existing matrix/checks. Report effective publication properties/import, exact source/tool/artifact identities and actual native/SQL scenarios. Existing capture receipts stay unchanged; add a separate LaptopNative sidecar. A static label is not LOCAL VERIFIED; B remains NOT_REQUESTED.

## Laptop Release publications

- Follow [OWN-AD-03](docs/decisions/OWN-AD-03.md) and the [laptop commands](docs/development/laptop-release.md): select `LaptopWinX64` explicitly for laptop Release publications of the runtime or spike, with `RuntimeIdentifier=win-x64` and `SelfContained=false`.
- CI uses Default (no `PublishProfile`) and keeps its existing RID/self-contained matrix. Do not set laptop values globally or change pins/lockfiles to implement this rule.
- Use fresh output, preserve the existing locked-restore graph, and select `framework-dependent` explicitly in notices/runtime-smoke tooling. Record command/profile and actual runtime separately. Laptop evidence applies only to the scenarios run; CI candidate/upgrade qualification remains separate.

## Repository hygiene

- Respect [.gitattributes](.gitattributes) and [.editorconfig](.editorconfig): Windows-oriented sources/docs use UTF-8 BOM + CRLF working trees; portable tooling/JSON/YAML use UTF-8 without BOM + LF.
- Preserve exact bytes of imported `contracts/backend/**`; never normalize frozen fixture line endings or edit a baseline to make a test pass. Updating the backend pin is an explicit reviewed change with provenance and parity evidence.
- Keep `packages.lock.json`; ignore build outputs, IDE state, databases, local settings, secrets and signing material. Do not commit `.git`, tokens, passwords, SQL connection strings or raw sensitive diagnostics.
- Runtime builds/restores must use declared package feeds and repository contents. No private mapped drive, hidden local NuGet feed, submodule or mutable upstream checkout requirement.
- Source repository public visibility is not a license grant. Track exact dependency licenses before redistribution. Do not classify current TreeDataGrid, QuestPDF or new PDFsharp versions as unconditionally MIT/free.

Run the repository validator, whitespace checks and the [AD-00A contract gates](docs/development/build-and-release.md). Add runtime gates with their owning increments.
