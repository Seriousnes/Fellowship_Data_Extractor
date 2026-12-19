# Fellowship Data Extractor

## Extraction work is always approved

Adding a field to a document, writing a new reader in `src/FellowshipExtractor/Extraction/`, and
re-running the export are standing approvals. They are available at any time, not a cost to be
weighed, a blocker to be reported or a reason to reach for a cheaper route.

**Why:** the export is the API's source of truth, and the game assets are the extractor's. A fact in
the assets belongs on the document for it, computed once at extraction time. Deriving it in
`Fellowship.Codex` instead puts a second, weaker copy in a place with no access to the assets, and
every consumer of the export then has neither.

**How to apply:**

- When a UI or API need is not met by a document's current fields, extend the document and the
  projection first. Do not infer, guess or approximate the value in the Api layer.
- Say what you are extracting and run it. Do not ask whether to extract, and do not offer a
  no-extraction alternative as the safer option.
- Run it whenever the documents change, so the checked-out export matches the document classes that
  read it back.

## One command refreshes the output folder

```powershell
dotnet run --project src/FellowshipExtractor
```

With no destination named the run writes `output/` in one pass: the documents under
`export-<build>/`, every composed texture under `ui/`, each build's `patch-notes.jsonl` against the
build before it, and `src/Fellowship.SDK/settings.json`, the source generator's input for the enums
the documents are read against. `dotnet run --project src/FellowshipExtractor -- patch-notes` writes
the patch notes alone and needs no game install. The export run needs no variables set,
because the committed `mappings/` has the usmap. It does need the game install, for the paks and the
appmanifest naming the build. The install is found in the Steam libraries; `FELLOWSHIP_INSTALL` or
`--install <path>` names it outright. The first run against a clean `bin/` downloads Oodle.

## Patch notes hold game changes alone

A run that rewrites a build's existing `entities.jsonl` adds each changed field's first value to that
build's `extraction-changes.jsonl`. Both exports read the same game data, so the extractor made the
change. A patch note leaves out a field whose value in the build before equals the recorded first value,
and a document the first export is recorded without.

## The export folder is named for the build

`<build>` is the Steam build id from the `appmanifest_*.acf` whose `installdir` matches the game
install. `FELLOWSHIP_BUILD` overrides it for a copy Steam did not install. Everything reading an
export out of `output/` globs `output/export-*` and takes the highest build with both
`entities.jsonl` and `settings.json`. Several builds are present at once and the highest is read.
`FELLOWSHIP_EXPORT`, and `--export` on the MCP server, name one export folder outright, or an
`output/` folder whose highest build is read.

## The user-scope MCP server reads the main checkout

The user-scope `fellowship-codex` server runs the binary `deploy/mcp/publish.ps1` publishes, with
`--export <main checkout>/output`. It reads the highest build in the main checkout's
`output/`, and every 15 seconds checks that folder again. A new highest build, or a rewritten
`entities.jsonl` or `settings.json`, loads once two checks in a row agree, and a load that fails
leaves the previous export in place. An `--export` or `FELLOWSHIP_EXPORT` that names one export
folder outright is never swapped. `deploy/mcp/publish.ps1 -Destination <folder>` republishes the binary to that folder, and
renames each file a running server holds open to `*.replaced`, so a publish succeeds while sessions
run. The next publish deletes the `*.replaced` files no server still holds.

Textures are at `ui/<texture>_<size>.webp`, one set for every build. A size is `small`, `medium`,
`large` or `full`. `full` is the native resolution and exists for every texture. Each square size
exists where the native image is at least that many pixels on its shorter edge. A document's texture
field has the name alone, so `TextureSizes.Key` composes the file from a name and a size.

The whole of `output/` is tracked, so a fresh clone has the documents and the textures, and every
test reads them from the checkout. `mappings/fellowship-<build>.usmap` from a `--usmap` run is
tracked too, so a fresh clone reads the containers with no regeneration.
`ResolvedMappingsFile` picks the highest build present, and `FELLOWSHIP_USMAP` names one outright.

## Building

The solution is `src/FellowshipExtractor.slnx`, and the repository root has none. `dotnet build` and
`dotnet test` at the root end in MSB1003, so name the solution or a project.

A running `Fellowship.Codex`, `testhost` or `FellowshipExtractor` holds its `bin` folder (MSB3021,
MSB3027). Stop the one you started before a build or an export. An export that ends in `user-mapped section
open` on an `output/ui` texture has a process holding that file: close it and run the export again.

## Package versions

`global.json` pins the .NET SDK. `dotnet run tools/update-packages.cs` sets each package version to the latest stable
release compatible with that SDK, and regenerates the lock files. `-- --dry-run` prints the updates alone. The
`MaxMajor` attribute of a `PackageVersion` in `src/Directory.Packages.props` is the highest major version the script
picks for that package.

## Extraction scripts

- `dotnet run tools/check-not-in-the-build.cs`: run it after every change to the extractor, the codex or the export.
- `dotnet run tools/compare-builds.cs -- <previous> <build>`: run it when a new build's export exists, to find entities
  and fields lost against the build before.
- `dotnet run tools/trace.cs -- <type> <id> [<id> ...]`: run it when a value is missing or wrong, to see where the game
  holds it. One run takes several ids.
- `dotnet run tools/entity.cs -- <type>:<id> [<type>:<id> ...]`: run it to read documents of the export.
- `dotnet run tools/diff-export.cs`: run it after an export, to list each document and field changed against the
  committed export.
- `dotnet run --project src/FellowshipExtractor -- documents <type>:<id> [<type>:<id> ...]`: run it to print the named
  documents under the current readers with no file written.

A turn that changes extraction ends with the check passing. The agent fixes a failure itself and does not ask the user.

A value is absent from the build only after `tools/trace.cs` has run and each candidate it lists has been followed.

## No explanatory filler in the UI

Do not add a `<Note>` or any paragraph that explains how the data works under a panel ("One id,
several items. The name follows the armor type..."). The panel's heading and contents speak for
themselves. Text in the UI is limited to data, labels, and instructions a user needs to operate a
control.
