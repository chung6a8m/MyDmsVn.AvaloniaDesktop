# AD-01A Runtime Foundation Implementation Plan

**Goal** — Deliver a neutral Avalonia shell, five runtime projects and verifiable startup and shutdown.

**Architecture** — Desktop is the composition root. Core has no dependencies on the adapters. The Platform adapter owns app paths and allowlisted diagnostics. API and LocalStorage reserve the approved adapter boundaries for later increments. Use the official Fluent Compact and Dock stack from the AD-00D spike, with Vietnamese shell resources and keyboard navigation.

**Spec** — [AD-01A blueprint](../../roadmap/implementation-roadmap.md#ad-01a--runtime-foundations), [OWN-AD-01](../../decisions/OWN-AD-01.md), and [acceptance matrix](../../testing/acceptance-matrix.md#ad-01a--runtime-foundations).

- [ ] Add Platform tests for user directories and diagnostic redaction. Implement Platform and scaffold the five dependency boundaries.
- [ ] Exercise real shell navigation and theme changes in Headless. Test cancellation, safe error reporting and scope disposal. Build the application composition root and shell.
- [ ] Add the graph gate and packaged smoke receipt. Publish and verify an isolated self-contained launch on each configured CI RID.
- [ ] Run current baseline and runtime gates, review independently and open the PR with observed source, package, test and platform evidence.

Backend stays at the existing contract pin. No backend session, business data or durable write is exercised in this increment.
