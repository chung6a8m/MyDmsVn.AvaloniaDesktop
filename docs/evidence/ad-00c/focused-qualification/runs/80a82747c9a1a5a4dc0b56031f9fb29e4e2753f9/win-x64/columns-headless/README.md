# Windows x64 headless column and workload results

Tested client `80a82747c9a1a5a4dc0b56031f9fb29e4e2753f9` on Microsoft Windows 10.0.26300, .NET 10.0.15, SDK 10.0.404. Two fresh test processes per renderer and fixture produced 30 observations each (240 total); 15 separate column cases passed. This run uses the Release xUnit application output. The runtime package used for native input has separate provenance. See the [manifest](manifest.json), [raw XML ZIP](selected-evidence.zip), [sample table](measurements.csv), and [commands](commands-and-results.txt).

| Fixture | Renderer | Idle logical rows / plans | Idle owned / populated / attached cells | Numeric edit compatibility / owned / attached cells | Post-Gift working set (MiB) | Split pair attached cells (first + second) |
| --- | --- | --- | --- | --- | --- | --- |
| stress | virtualized | 19 / 11 | 0 / 0 / 0 | 40 / 40 / 1 | 124.8–125.4 | 0 + 0 |
| stress | nested | 19 / 0 | 760 / 760 / 760 | 0 / 760 / 760 | 214.3–214.7 | 760 + 80 |
| sales | virtualized | 19 / 7 | 0 / 0 / 0 | 8 / 8 / 1 | 123.4–127.4 | 0 + 0 |
| sales | nested | 19 / 0 | 152 / 152 / 152 | 0 / 152 / 152 | 165.8–167.2 | 152 + 160 |

Each axis reached extent minus viewport and returned to the original row identity on all three round trips in every process. Initial viewport, offsets, end slots, screen columns, surface/row backend, UI-thread allocations and process counters are recorded for each phase. The sales split shows two 10,000-row documents simultaneously. All required display columns represented by this synthetic fixture stayed on the VirtualSurface path; the isolated negative probes show where the entire grid falls back.

The samples include JIT, GC, the local xUnit host, shared graphics resources, and earlier operations in the process. Private bytes and working set are process observations. GC.GetTotalMemory(false) estimates managed memory without collecting. Differences between fixtures combine row counts, column counts and the number of large documents. These data establish retained-control behavior; the two replicates do not establish UI frame time, a leak, memory per document or a product cap. No native window manager, IME, clipboard, screen reader or mixed-DPI behavior was tested here.

The XML containing two `Unknown option: --fixture` failures exercised the parent CLI parser with the new fixture test before implementation. That working-tree XML did not record a loaded assembly identity. The individual successful C cases and each fresh workload process are in separate XML files in the same archive.
