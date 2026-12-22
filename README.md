# typed

## Content thumbnails

Content types override `Content.CreateThumbnailAsync()` to return a preview bitmap.
`Initialize()` still runs on every load for metadata, before the thumbnail is loaded.
Existing types that assign `Thumbnail` in `Initialize()` continue to work.
Generation runs on a worker thread; dispatch UI-dependent rendering to
`Dispatcher.UIThread`.

Override `CacheThumbnail` to opt into the disk cache under
`%LOCALAPPDATA%\TypeO\Thumbnails`. Entries include the source file's bytes and
path, content type, module build identity, and `ThumbnailCacheKey`, so edits and
module rebuilds cannot reuse stale previews. Include generation settings in
`ThumbnailCacheKey` and change it when the recipe changes. Cache entries are
disposable PNGs; the directory can be deleted while the editor is closed.
Unreadable entries are regenerated and cache I/O failures are logged without
discarding a successfully generated preview.

## Generic Editor Contracts

TypeD provides component selection, clipboard, camera and history services,
shared command data, icon/drag helpers, and component-tree move validation.
`AddNodeCommandData` carries an optional definition so module-provided add-child
commands can serve browser drops as well as the component picker.
Component templates can override `MaxInstancesPerParent` to limit active
children of the same component type per parent, including inherited children.
The default `-1` is unlimited; `0` disallows adding that type. Parent templates
overriding `CanAddChild` must call its base implementation.
Primitive bool/string/int/double/enum and string-list property definitions are registered by
TypeD initialization. Numeric text controls live in `TypeD.View.PropertyTemplates`
and can be reused by both generic and module-specific templates.
String lists use an inline editor with one item per line; empty lines are omitted.
When `Property.DynamicOptions` is provided, the string-list editor instead offers
searchable choices and removable selected entries, without duplicate selections.
`Property.DynamicOptionLabel` can supply display names while the list stores
stable identifiers; filtering, suggestions, and selected entries use those labels.

Engine-specific creation dialogs are supplied through
`CreateComponentDialogHook` and `AddCustomPropertyDialogHook`. The editor knows
only their TypeD data contracts; loaded modules own the windows and engine
semantics.

Component definitions also carry an optional, engine-agnostic `EventGraph`: node
ID paths, signal property names, named target inputs, event payload type names, connections, retained
handler signatures, node positions and sizes, per-node port visibility, and
per-connection input payload properties as JSON values.
TypeD saves, loads, and deep-copies this data; editor modules interpret
it and provide the UI and runtime code generation. Empty graphs are omitted from
component JSON.

Child instance IDs remain assignable before a component has been compiled or its
properties extracted. Loading older definitions repairs missing child IDs,
logs the repair, and queues the component and generated code for the next save.
Existing nonempty IDs and descendant IDs are preserved.

## Module Dependency Loading

Module assemblies are loaded into separate contexts so they can be rebuilt and
reloaded. Non-module dependencies with matching assembly identities are shared
across those contexts. This keeps native binding state, such as OpenTK's OpenGL
entry points, consistent between an embedded viewer and its engine module.
Registered modules still resolve to their latest loaded assembly before shared
dependency lookup.
Game assemblies also resolve already-loaded shared dependencies through this
lookup, so direct references to types such as OpenTK input enums use the same
assembly and binding state as the modules.
Native dependencies are resolved from each module's
`.deps.json`, including platform-specific assets in its `runtimes` directory.

Restart the editor after changing loader behavior or native dependency bindings;
already-loaded assembly copies cannot be merged in a running process.
Run loader regression checks with
`dotnet test TypeDTest/TypeDTest.csproj --filter FullyQualifiedName~ModuleLoadContextTests`.

## Project builds

For projects containing `typeo.json`, `ProjectModel.Build` runs TypeR dependency
resolution before compiling changed modules or the game. When available, the
project's `TypeO/cache/modules.json` is passed as `--resolvedModules` so module
project references use the same selected dependency versions. Resolution failures
stop the build and appear in its diagnostics; without a cache, normal manifest
resolution is used. Plain C# projects without `typeo.json` still build directly.

Project builds include the project `content` folder recursively under `content`
in the output and publish directories. Run refreshes those files before launching
the game, even if content changed since the last build. TypeDCore-generated games
load content relative to that output folder; manually written content paths should
therefore be relative to `content`, without a `content/` prefix.

TypeR discovery prefers the top-level checkout over nested module/editor copies.
Set `TYPER_PATH` to explicitly choose a different TypeR folder.

When opening a project, source watching starts only after module preparation,
restoration and code generation finish. This prevents generated project-file
changes from launching a game build while the initial module build is running.
A failed module build stops opening before any module assemblies are initialized,
even if older output files are still present; the compiler output is logged.
Successful compilation without the expected module assemblies is reported with
the missing output paths and captured build output.
Dependency references are prepared before compilation. Editor builds then pass
`TypeODependenciesResolved=true` to skip TypeR's dependency pre-build hooks across
the graph, preventing concurrent project-file rewrites by those hooks. Other
pre-build tasks are unaffected.

## File format versions and module conversions

Project (`.typeo`) and component (`.component`) JSON documents contain independent
integer format versions, not editor or module package versions:

```json
{
  "FormatVersions": {
    "TypeD": 1,
    "ExampleModule": 2
  }
}
```

Missing metadata, or a missing module entry, means version **0**. TypeD's first
version is 1; its 0-to-1 conversion only adds version metadata. Each module opts
in separately for project files, component files, or both. Component version
metadata belongs to the entire definition, including nested children and
property overrides, not to individual child instances.

### Registering conversions

Override `TypeDModuleInitializer.FormatVersions` in the editor-side module:

```csharp
using System.Text.Json.Nodes;
using TypeD;
using TypeD.Models.Data;

public class ExampleInitializer : TypeDModuleInitializer
{
    public override IEnumerable<FormatVersionDefinition> FormatVersions =>
        new[]
        {
            new FormatVersionDefinition(
                FormatDocumentKind.Component,
                currentVersion: 2,
                new Dictionary<int, Action<JsonObject>>
                {
                    [0] = json =>
                    {
                        // Adopt the module's first format without changing old data.
                    },
                    [1] = json =>
                    {
                        if (json.Remove("OldModuleOptions", out var options))
                            json["ModuleOptions"] = options;
                    }
                })
        };

    public override void Initializer(Project project) { }
    public override void Uninitializer() { }
}
```

The module name is the stable metadata id; do not include its package version.
Definitions are registered before `Initializer` and disposed automatically on
module unload, including hot reload. A module may define one registration per
document kind. For non-module integrations and tests,
`IFormatVersionModel.Register(moduleId, definition)` returns an `IDisposable`
registration.

Each dictionary entry converts version **n** to **n + 1**. Supply every step
needed for the old versions you support, including version 0 for existing
unversioned projects. To release a new format, increment `CurrentVersion` and
add the old current version's conversion. Missing steps are errors, never
implicit no-ops.

Conversions receive a copy of the complete raw JSON **before DTO
deserialization**, so they can rename fields, update nested children and
property values, and add module-owned data. Preserve unrelated data and do not
edit `FormatVersions`; the editor owns the bookkeeping. Converters should be
deterministic and only change the supplied JSON, with no external side effects.
They run TypeD-first, then by module id in ordinal order, with steps in ascending
version order. Do not depend on other modules' conversion order.

Root module-owned JSON fields are preserved through ordinary saves using DTO
extension data. Unknown fields inside child/property DTOs are not extension
points; use the existing child/property structures or a module-owned root field.

### Opening and saving

1. The project header is read using only TypeD conversions, without changing
   files, so the editor can locate and load module dependencies.
2. After modules register their definitions, project and component conversions
   are all preflighted before any upgraded document is saved.
3. Each changed file is atomically replaced, with the original bytes retained
   beside it as `<original-name>.<unique-id>.bak`. Backup locations are logged.
   Current files are not rewritten or backed up again.
4. Component code and the program entry point are regenerated after any format
   upgrade, even if ordinary regeneration was disabled.

Module project converters cannot change `ProjectName`, `CSSolutionPath`, or
`CSProjName`, since those fields locate the dependencies that supply the
converters. They may change other project fields such as `StartScene` and
module-owned extension fields.

Malformed versions, missing converters, missing module format handlers, and
unsupported future versions stop loading without rewriting the documents.
Conversion or deserialization failures in a batch leave that batch untouched.
I/O failures during replacement are reported; files already replaced retain
their backups. Backups are never removed automatically.

After changing format definitions during development, reopen the project to run
its conversions. Saving an already-loaded document with older stored versions
is rejected rather than stamping a new version without conversion.

### Generated code

Every auto-generated Codalyzer file includes a comment such as:

```csharp
// TypeO format versions: {"TypeD":1,"ExampleModule":2}
```

Component generators use component format versions; other generators use
project format versions. User-maintained C# files are neither stamped nor
converted. Generated code is derived output: converters edit JSON, and the
editor regenerates C# instead of migrating generated text.

Run format regression tests with:

```text
dotnet test TypeDTest\TypeDTest.csproj --filter FullyQualifiedName~FormatVersionTests
```