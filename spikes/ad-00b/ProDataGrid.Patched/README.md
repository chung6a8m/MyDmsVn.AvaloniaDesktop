# ProDataGrid source for the AD-00B spike

This project builds the grid control from [ProDataGrid v12.2.0](https://github.com/wieslawsoltes/ProDataGrid/tree/8ea600f0659664a1ec572716a261f6c349a02de4/src/Avalonia.Controls.DataGrid). It uses the 376 C# files and 11 theme XAML files from the pinned grid directory. The spike references this project directly. The Avalonia and FormulaEngine NuGet dependencies remain pinned to 12.2.0.

[The manifest](upstream.json) records the original Git tree, the SHA-256 of each upstream and effective file, and both aggregate digests. Each aggregate hashes the UTF-8 concatenation of one line per path sorted by ordinal path, consisting of its lowercase hex digest, two spaces, the relative path with forward slashes and a line feed. Run `python tools/verify-prodatagrid-source.py` at the repository root to verify the source and notices offline.

The first patch keeps editors attached during horizontal layout. The second uses the owning grid's themed foreground for virtualized text and checkbox strokes and honors explicitly set column foregrounds. The third clears the hovered column before releasing virtual compatibility cells and bounds-checks hover updates during teardown.

The local assembly is named `Avalonia.Controls.DataGrid` to preserve the existing theme URIs. Its version is `12.2.0-mydmsvn.3`, with assembly version `12.2.0.0`. Avalonia.Base grants friend access by strong-name identity. The project public-signs the output with the public key recorded in upstream Directory.Build.props (token `c8d484a7012f9a8b`). The per-build file under obj contains public bytes only. The local build and version identify this repository's assembly.

Redistribution includes the [ProDataGrid MIT license](../notices/ProDataGrid-licence.txt) and the [Avalonia MIT license](../notices/ProDataGrid-licence-avalonia.txt). The collector indexes both under this project's version and upstream commit.
