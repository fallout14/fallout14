# Fallout 14 Conventions

Technical conventions for Fallout 14 code, resources, and tests. Agent
workflow and submission policy belong in
[AGENTS-FT14.md](AGENTS-FT14.md).

Use the current checkout's project imports and engine contracts.
`.editorconfig` governs formatting. Follow these conventions and nearby
working examples; use Einstein Engines and Wizden guidance to fill
remaining gaps.

## Engine and language baseline

- RobustToolbox v297.0.1 on `net10.0`. Modern engine contracts exist:
  `Entity<T>`, auto component state, field deltas, `ProtoId<T>`,
  `[AutoPausedField]`, `CreateWindow<T>()`.
- Content pins C# `LangVersion` 12 with nullable warnings as errors.
  C# 13 and 14 syntax does not compile here.
- The content layer descends from Einstein Engines. Traits, loadouts,
  `CharacterRequirement`s, languages, and mood are the EE systems, not
  their Wizden equivalents.
- There is no `Content.Analyzers` project and no `RSI.NET`. Only
  `Robust.Analyzers` runs (access, by-ref events, must-call-base).
- Absent in this checkout: predicted randomness helpers and
  `TrySetUiState` (use `SetUiState`).

## Repository layout

The fork zone is `Content.FT14/`:

- `Content.FT14/Shared/`: fork gameplay types and logic for both sides.
- `Content.FT14/Server/`: authoritative behavior and server services.
- `Content.FT14/Client/`: UI, presentation, client-specific behavior.
- `Content.FT14/Resources/`: fork prototypes, localization, and assets,
  mounted as a second resource root.
- `Content.FT14/IntegrationTests/`, `Content.FT14/Tests/`: fork tests,
  compiled into `Content.IntegrationTests` and `Content.Tests`.

The fork trees are imported by the existing content projects. There is no
`Content.FT14.csproj`.

Extend existing features where they live, including the inherited zones
(`_Nuclear14`, `_N14`, `_NC`, `_Goobstation`, `_Shitmed`, `_NF`, `_RMC14`,
`_MultiZ`, `Corvax`, `DeltaV`, `Nyanotrasen`, and the rest). Do not create
new files in inherited zones. Organize files by feature; add subfolders
when they improve navigation.

Paths under `Content.FT14/Resources/` must be unique across both
resource roots. On a collision the main `Resources/` file wins silently.
Keep fork resources under an inner `_FT14/` folder, which gives resource
paths such as `/Textures/_FT14/...`. When porting content from a Misfits
repository, change its `_Misfits/` resource paths to `_FT14/`.

Treat `RobustToolbox/` and its submodules as external dependencies.
Changes require authorization covering that dependency. A workflow rejects
unapproved submodule bumps.

`.gitignore` ignores `Resources/Prototypes/Guidebook`, `Loadouts`, and
`Catalog`, plus `*.slnx` and `*.py`. Confirm new files there are tracked.

## Naming and C#

- New prototype IDs use `FT14` plus PascalCase; new localization IDs
  use `ft14-` plus kebab-case. Preserve inherited identifiers
  (`N14...`, `Misfits...`, `M14...`, unprefixed job IDs). Do not rename
  them.
- Code inherited from Misfits keeps its namespace
  (`Content.<Side>._Misfits.<Feature>`), although its folder is `_FT14`.
  New fork code uses `Content.<Side>._FT14.<Feature>`.
- Use file-scoped namespaces. Follow `.editorconfig` for `var`,
  expression bodies, indentation, and Allman braces.
- Wrap long signatures and expressions for readability (120 columns);
  wrapped boolean expressions use leading `&&` and `||`.
- Prefer sealed classes. Use abstract classes or `[Virtual]` when the
  design requires inheritance.
- Prefix a shared type with `Shared` when it has corresponding client or
  server specializations.
- Give public APIs and data fields useful XML documentation where their
  purpose or contract needs explanation.
- Comments explain constraints and decisions. Do not keep dead code as
  block comments inside fork-owned files. Avoid restyling unrelated code.

## Fork extensions and markers

Prefer domain events, partials, and existing extension points. Partial
extensions retain the original namespace.

Use system inheritance when the engine's extension pattern requires it.
Check derived-system registration and inherited subscriptions before
adding an override. Preserve required base behavior.

Mark deliberate changes outside fork-owned zones using `FT14`.
Divergence, removal, and merge policy lives in the agent instructions.

For individual field, using, or expression changes, tag inline:

```csharp
[DataField]
public float Capacity = 10; // FT14: caravan storage capacity
```

New constructs use a marker such as `// FT14 method`,
`// FT14 class`, or `// FT14 event`. Larger contiguous changes
may use:

```csharp
// FT14 Storage Begin: caravan storage rules
...
// FT14 End
```

YAML and FTL use `# FT14`; XAML uses `<!-- FT14: ... -->`. A
whole prototype can mark its `type:` or `id:` line.

Existing markers stay as written: `#Misfits Add/Change/Fix/Tweak/Removed`,
`#Cythisiax ...`, and inherited `Shitmed Change`, `Corvax`, `DeltaV`,
`Goobstation`, `Frontier`, `WD EDIT`. Do not rewrite them. When editing a
block that already carries a `#Misfits` marker, keep that marker and add
no second one.

Two Harmony patches target engine internals
(`Content.FT14/Server/_FT14/Security/`). Do not add Harmony patches; re-check
both after any engine update.

## Components and data

Components store data; systems own behavior. Avoid behavior in property
setters and component inheritance used merely to split client/server data.

- Use `partial`, `[RegisterComponent]`, and the appropriate access,
  serialization, and networking attributes.
- Prefer public fields with `[Access]` restrictions where ownership matters.
- Use bare `[DataField]` when the field name naturally maps to the YAML key.
- Store tunables in component fields, prototypes, or CVars. New CVars
  extend `partial class CCVars` in the fork zone; do not add further
  standalone CVar holder classes.
- Keep shared contracts in Shared. A component that only the server reads
  belongs in Server.
- Follow established data-definition and serializer patterns.
  Serializers must not resolve services through `IoCManager.Resolve`;
  serialization may run off-thread.

## Entity systems and events

Group dependencies near the top, sorted alphabetically. Use concise field
names without a redundant `System` suffix. Use inherited entity-manager
access and helpers such as `TryComp`, `HasComp`, and `Transform`. Inject
systems with `[Dependency]`; avoid `IoCManager.Resolve` and
`EntityManager.System<T>()` inside systems.

Prefer events and targeted update sets over scanning large populations
each tick. Throttle any `Update` that queries entities. Use
`EntityQueryEnumerator`, not the legacy `EntityQuery<T>()` enumeration.

Public system methods take entity arguments first and resolve optional
components near entry. Expose behavior through system methods rather than
extension methods on entities, components, or systems.

For events:

- Prefer `[ByRefEvent]` record structs, raised by reference.
- Use readonly events for notifications and mutable fields such as
  `Cancelled` or `Handled` when handlers must affect the result.
- Preserve class-based contracts where inheritance or networking requires
  them.
- Use the `Event` suffix, `On...` handlers, and the `Entity<T>`
  subscription overloads.
- Prefer directed events for entity-local behavior. Declare `before` or
  `after` when a handler depends on another subscriber's result;
  `PlayerSpawnCompleteEvent` has many unordered subscribers.
- Unsubscribe ordinary C# events when their subscriber's lifetime ends.

Before adding a component/event subscription, search shared, server,
client, base classes, and subscription helpers for the same pair.
Duplicate directed subscriptions fail during system initialization.

Lifecycle and state hooks have one owner. This includes `ComponentStartup`,
`ComponentRemove`, `ComponentShutdown`, and `AfterAutoHandleStateEvent`.
Other systems should use the owner's public API or a domain event.

### Round flow

- Every round restart flushes all entities. State outside components
  (system fields, dictionaries, manager caches) must be reset on
  `RoundRestartCleanupEvent`. Prefer state on components.
- Hook the round with events instead of editing `GameTicker`:
  `PlayerBeforeSpawnEvent`, `IsJobAllowedEvent`, and
  `GetDisallowedJobsEvent` to gate spawns; `PlayerSpawnCompleteEvent` for
  per-character grants; `PostGameMapLoad` for maps;
  `RoundEndTextAppendEvent` for the scoreboard.
- End rounds through `RoundEndSystem`.
- Game rules derive from `GameRuleSystem<T>`. `Ended()` does not run on a
  round restart; clean up on `RoundRestartCleanupEvent`.
- The default preset is `N14` and runs no station event scheduler.

### Asynchronous work

Database and HTTP calls are asynchronous and complete on a later tick.

- After every `await`, re-check that the entity still exists
  (`TerminatingOrDeleted`) and that the session is still connected before
  touching simulation state.
- Mutate simulation state on the main thread only. Do not touch entities,
  sessions, or net messages from `Task.Run` continuations.
- Avoid new `async void`. Where an event handler must start async work,
  catch and log exceptions inside it.
- Do not fire-and-forget writes whose loss corrupts player data.

## Networking and prediction

Shared placement makes code available on both sides; prediction also
requires compatible state, dependencies, and execution paths. Most fork
features are server-authoritative with client display; predict only where
the interaction benefits from it.

A concrete shared system can run on both sides without empty client/server
subclasses. Add specializations when the shared base is abstract or
side-specific behavior requires them.

- Use `EntityUid` for local entity references and `EntityUid?` for optional
  references. Convert to `NetEntity` at network boundaries.
- Handle unresolved and deleted references according to the data contract.
- Use `[NetworkedComponent]`, `[AutoGenerateComponentState]`, and
  `[AutoNetworkedField]`. Do not write manual `ComponentGetState` /
  `ComponentHandleState` handlers in new fork code.
- Dirty changed networked state. Avoid dirtying unchanged values.
- Consider `fieldDeltas: true` with `DirtyField` when fields change
  independently.
- Do not replicate the same state twice (a networked component and a
  separate message). Pick one channel.
- Use `PopupPredicted`/`PopupClient` and `PlayPredicted` in predicted
  actions, supplying the user context.
- Keep prediction deterministic. No predicted randomness helper exists;
  keep random and secret outcomes server-side.
- Guard side effects during `_timing.ApplyingState` where the event
  contract requires it. Do not hide state divergence with
  `IsFirstTimePredicted`.
- Prefer component state or BUI messages over new raw network events for
  entity-bound features. Validate every client request on the server.

Respect PVS and component visibility. Use `SendOnlyToOwner` or session
restrictions for private state; add PVS overrides only when required.

## Time, coordinates, and performance

Use `TimeSpan` for durations and simulation `CurTime` for gameplay
deadlines. Follow `[AutoPausedField]` and `TimeOffsetSerializer` patterns
for absolute timestamps. Do not use `Timer.Spawn` for gameplay timing.

Choose whether periodic work catches up or skips missed intervals.
Advance from the previous deadline when preserving the schedule matters.

`EntityCoordinates` are parent-relative. Use transform-system conversions
for world-space calculations. The world spans several maps (Wendover and
its z-levels); do not assume one map, and do not identify the main map as
"the first map".

Avoid unnecessary allocations, LINQ, captures, and repeated lookups in hot
paths. Profile material performance changes.

## Content sandbox

A successful compile does not establish sandbox compatibility. Check
unfamiliar external APIs against:

`RobustToolbox/Robust.Shared/ContentPack/Sandbox.yml`

Client and shared code run sandboxed. Restrictions include
`System.FormatException`, native interop, and explicit-layout types with
fields.

## Prototypes and resources

Prototype instances are shared definitions. Never mutate them as runtime
state.

Use validated `ProtoId<T>` and `EntProtoId` references. For fixed C#
references, prefer `static readonly ProtoId<T>`; use data fields when
configurable. Do not hard-code job, faction, or user identifiers in C#.

Prefer components on entity prototypes over new prototype kinds. Reuse:

- `entityTable` for loot and fills (the fork tables under `Loot/`), not the
  older `entityLootTable`.
- `loadoutKit` for new faction gear; do not add a fourth loadout system.
- EE `CharacterRequirement`s in job YAML for timelocks and whitelists.
- Map prototype `availableJobs` for job slots.

Maps:

- A main map must be a map file with a grid whose `BecomesStation` id
  matches a key in the prototype's `stations:`.
- A z-level file needs exactly one grid or an explicit `BecomesStation`.
- Any job with `alwaysUseSpawner` needs a job spawn point on a station
  grid.
- Moving main-map coordinates orphans persistent world data.

Use `SoundSpecifier` and `SpriteSpecifier` where supported. Preserve asset
licenses and attribution; some inherited assets are non-commercial.

Keep RSI `meta.json` readable, with the order `version`, `license`,
`copyright`, `size`, `states`.

## YAML

Use the leading prototype field order:

`type`, `abstract`, `parent`, `id`, `categories`, `name`, `suffix`,
`description`, `components`.

```yaml
- type: entity
  parent: BaseItem
  id: FT14CaravanLedger
  name: caravan ledger
  description: A ledger of trade routes.
  components:
  - type: Sprite
  - type: Tag
    tags:
    - FT14Ledger
```

This example illustrates formatting; verify every referenced ID and field
against the checkout.

- List entries align with their key's indentation, at every nesting level.
- Use PascalCase IDs and component names, camelCase keys, and no dotted
  prototype IDs. New file names are snake_case.
- Separate prototypes with one blank line; keep component entries together.
- Entity `name` and `description` are written in YAML. Jobs, traits, and
  loadouts reference Fluent keys.
- Delete prototypes you remove from fork-owned files; do not leave them
  commented out.
- Follow nearby quoting conventions while preserving YAML scalar types.

Validate prototype changes with the YAML linter.

## Localization

Localize new player-facing text through Fluent. New entries belong under
`Content.FT14/Resources/Locale/en-US/`. Reuse cohesive files. Only `en-US` exists.

- Use `ft14-` IDs in kebab-case for new keys.
- Pass complete messages and dynamic variables; avoid concatenated
  sentence fragments.
- Do not redefine an inherited key in a second file; edit it in place with
  a tag.
- Never compare localized strings as identifiers or show raw enum names.
- Indent with spaces. Escape a literal leading `[` as `{"["}`.

## UI and appearance

Use XAML for layout. Keep `.xaml.cs` focused on presentation; behavior
belongs in BUIs, controllers, or systems. Fork XAML must declare `x:Class`;
without it the client does not build.

- Create BUI windows with `this.CreateWindow<T>()`.
- Prefer reading auto-networked component state and refreshing on
  `AfterAutoHandleStateEvent` (the Requisitions pattern) over `SetUiState`.
  BUI state is shared by everyone viewing the entity; never put per-user
  data in it.
- Use `FancyWindow` and named style classes. Colors come from the
  `misfitsUiTheme` palette in `StyleNano`; avoid new inline `Color.FromHex`
  and `StyleBoxFlat` literals.
- Unsubscribe from system events when a control is disposed.

The server sets appearance data; client visualizers update sprite layers.
Prefer `GenericVisualizer` when its mappings express the behavior.

## Services, database, and logging

Keep simulation behavior separate from database, Discord, HTTP, and other
services. Managers are registered in `Content.Server/IoC/ServerContentIoC.cs`.

- New persistence uses new tables linked to inherited tables by foreign
  key. Add a migration for **both** Sqlite and Postgres with
  `Content.Server.Database/add-migration.sh` or `.ps1`, and commit the
  generated designer and snapshot files. Do not hand-write migrations.
- An upsert writes only the columns its caller owns. Do not pass defaults
  for columns you did not load.
- Add admin logs for auditable gameplay actions, including currency,
  trade, rank, and persistence changes. Format entities with
  `ToPrettyString`.
- Log through `Log` in systems or an injected `ISawmill`. Do not use the
  static `Logger`. Name fork sawmills `ft14.<feature>`.

## Verification

Use the SDK selected by `global.json` (10.0.100) and run commands from the
repository root. The solution is `SpaceStation14.slnx`.

Build affected content projects; these are alternatives:

```powershell
dotnet build Content.Shared/Content.Shared.csproj --no-restore
dotnet build Content.Server/Content.Server.csproj --no-restore
dotnet build Content.Client/Content.Client.csproj --no-restore
```

Use `--no-restore` only with current restored dependencies. The helper
scripts in `Scripts/bat` must be started from inside that folder.

Run focused NUnit tests in the appropriate test project:

```powershell
dotnet test Content.IntegrationTests/Content.IntegrationTests.csproj --no-restore --filter 'FullyQualifiedName~ActualFixtureName'
```

Replace the placeholder with a real fixture and confirm tests executed.
Use `Content.Tests/Content.Tests.csproj` for unit tests.

For prototype changes:

```powershell
dotnet run --project Content.YAMLLinter/Content.YAMLLinter.csproj
```

Do not run builds, tests, or the linter concurrently against shared
checkout outputs.

Known limits of the test setup:

- CI runs `Content.Tests` and the YAML linter. Integration tests are
  disabled in CI; run the relevant fixtures locally.
- The pooled test server uses an `Empty` test map, a dummy ticker, and no
  lobby. Fork round flow needs explicit pool settings.
- `PostMapInitTest`'s map list is stale. Treat failures there as
  pre-existing unless your change touches maps.
- A development run with the lobby disabled starts the Sandbox preset on
  `MercerIsland`, not `N14` on Wendover. Set the preset and map explicitly
  to test production flow.

Tests should detect regressions and enforce behavior or stable contracts.
Avoid duplicating incidental balance values. Change or remove expectations
only with evidence that the contract changed. Fork fixtures use
`PoolManager.GetServerClient` with inline `[TestPrototypes]`.

Documentation-only changes need format and reference checks, not a game
build. Report commands, results, and material unverified behavior
accurately.
