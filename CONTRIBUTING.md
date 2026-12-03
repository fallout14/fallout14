# Contributing to Fallout 14

Thanks for contributing to **Fallout 14**, a Fallout roleplay server for
[Space Station 14](https://spacestation14.com). The codebase started from
[Misfits: Nuclear Wasteland](https://github.com/Misfit-Sanctuary/nuclear-14),
which comes from [Nuclear 14](https://github.com/Vault-Overseers/nuclear-14)
and [Einstein Engines](https://github.com/Simple-Station/Einstein-Engines).

Bug reports and suggestions go in the [Discord](https://discord.gg/Fes5n9hUes).
Pull requests are welcome; talk to us in the Discord first if it is anything
big.

## Read these first

- **[CONVENTIONS.md](CONVENTIONS.md)** - the technical rules: C# and YAML style, components
  and systems, events, networking, prediction, prototypes, localization, database.
- **[AGENTS-FT14.md](AGENTS-FT14.md)** - the policy and (AI) workflow: change
  discipline, tagging policy, verification standards.
- **[Robust Book](https://docs.spacestation14.com/)** - engine-level questions. Verify
  against source: this fork's gameplay layer is Einstein Engines, so Wizden content pages
  about traits, loadouts, and job requirements do not apply.

They are also what automated coding agents in this repo follow. Using one? Add this line to
your personal `AGENTS.md`/`CLAUDE.md`:

```text
Before coding in this repository, read AGENTS-FT14.md and CONVENTIONS.md at the repo
root and follow them.
This file overrides both; below it, CONVENTIONS.md wins on technical rules and
AGENTS-FT14.md covers policy and workflow.
```

The last major guidelines update was on **December 3rd, 2026**.

### Why is this here?
GitHub remembers when you last read `CONTRIBUTING.md` and warns you on the pull-request
form if it has changed since then. Bump this date whenever the guidelines meaningfully
change.

## How the fork is layered

Fallout 14 inherits code from several upstream layers, and the tree marks which layer owns
what:

| Zone | Owner |
| ---- | ----- |
| `Content.FT14/` | Fallout 14: all fork-owned code and resources, including the `_Misfits` folders inside it |
| `_Nuclear14`, `_N14`, `_NC` | Nuclear 14 family: inherited |
| `_Goobstation`, `_Shitmed`, `_NF`, `_RMC14`, `_MultiZ`, `Corvax`, `DeltaV`, `Nyanotrasen`, and everything else | Inherited (Einstein Engines, its donors, and Space Station 14) |

- **New files and new prototypes go in `Content.FT14/`.** Never create files in inherited
  zones; modifying an existing inherited file in place is acceptable when the change stays
  limited. Maps are the exception: they stay in `Resources/Maps/Misfits/` and
  `Resources/Prototypes/Maps/Misfits/`.
- Prefer extension over modification (events and new systems over edits to inherited
  files, partial classes over inline blocks).
- If your branch predates the move to `Content.FT14/`, move any files it adds under the old
  `_Misfits` locations. A CI check rejects them there.

## The FT14 tag

Every deliberate change **outside** the fork zones is marked with a `FT14` tag so our
divergence from inherited code stays visible and reviewable.

Tweaks tag the changed line inline; new constructs get a kind marker on top:

```csharp
falloff = radius / strength; // FT14: guard divide-by-zero on zero strength
```
```csharp
// FT14 method
public void ApplyBurstDistortion(EntityUid uid, float radius)
```
```yaml
- type: SurgeryContaminable # FT14: sepsis applies to this species
```

- One tag per contiguous block of changed lines; separated additions get their own tag.
- Existing `#Misfits`, `#Cythisiax`, and other fork markers stay as they are. Do not
  rewrite them.
- **Deliberate removals in inherited files are commented out with the tag, not deleted.**

Syntax and placement: [CONVENTIONS.md](CONVENTIONS.md).

## Naming

New prototype IDs are PascalCase with a `FT14` prefix (`FT14CaravanLedger`); new
localization IDs are kebab-case with a `ft14-` prefix (`ft14-caravan-ledger-full`).
Do not retrofit prefixes onto inherited identifiers (`N14...`, `Misfits...`, `M14...`).

## House style essentials

The short list that catches most first PRs. Full detail in [CONVENTIONS.md](CONVENTIONS.md):

- **C#**: C# 12 only; file-scoped namespaces; boolean chains wrapped with leading
  `&&`/`||`; `sealed` by default; bare `[DataField]` unless the YAML key differs from the
  field name; inject with `[Dependency]`.
- **Round state**: every restart deletes all entities. Anything kept outside components
  must be reset on `RoundRestartCleanupEvent`.
- **Async**: after an `await`, re-check that the entity and session still exist before
  touching them.
- **YAML**: list items at the key's indent (`components:` and `- type:` flush); prototype
  key order `type > abstract > parent > id > categories > name > suffix > description >
  components`; one blank line between prototypes; entity names and descriptions are
  written in the YAML.
- **Localization**: every other player-facing string goes through Fluent under
  `Content.FT14/Resources/Locale/en-US/`. A line may not start with `[`.
- **Database**: a schema change needs a generated migration for both Sqlite and Postgres.
- **Do not change line endings or add BOMs.** Git normalizes text files.
- **Tests**: only for behavior that can break: regressions, edge conditions, invariants.
  Never lock balance values or mirror the implementation.
- **Changelogs**: a bot generates them from the `:cl:` block in your PR description
  (`add`, `remove`, `tweak`, `fix`). Never edit `Resources/Changelog/` yourself; write the
  entry as player-facing text.

## Building and testing locally

- You need Git and the .NET 10 SDK. After cloning, run
  `git submodule update --init --recursive`.
- Build: `dotnet build` at the repository root (uses `SpaceStation14.slnx`).
- Run the server: `dotnet run --project Content.Server`, the client:
  `dotnet run --project Content.Client` (Windows wrappers: `runserver.bat`, `runclient.bat`).
- Helper scripts live in `Scripts/bat` and `Scripts/sh`. Start the `.bat` files from
  inside `Scripts\bat`.
- Build configurations: `Debug`, `Release`, `Tools`, `DebugOpt`. Select with `-c`, e.g.
  `dotnet run --project Content.Server -c Release`.
- **A development server with the lobby disabled starts the Sandbox preset on
  `MercerIsland`.** To test the real game, set the `N14` preset and the `Wendover` map.
- Before working on maps, configure the map merge driver once - without it git falls
  back to line-based merging of map YAML:

  ```
  git config merge.mapping-merge-driver.name "SS14 map YAML merge driver"
  git config merge.mapping-merge-driver.driver "dotnet run --project ./Content.Tools -- %A %O %B %P"
  ```

- Validate YAML against the component definitions instead of trusting remembered field
  names: `dotnet run --project Content.YAMLLinter`.
- `.gitignore` ignores `Resources/Prototypes/Guidebook`, `Loadouts`, and `Catalog`. If
  you add a file there, check `git status` shows it.

## Pull requests

- **One PR per concern.** Features, bug fixes, and refactors never mix; mapping changes get
  one PR per map; file moves sit in their own commit.
- Do not open a PR from a branch named `master`, `main`, or `develop`; it is closed
  automatically.
- Fill in the PR template: About the PR, Why / Balance, Technical details, Media, Changelog.
- State honestly how the PR was tested and what was not verified. CI builds the game and
  runs unit tests and the YAML, RSI, and map validators. **It does not run integration
  tests**, so run the fixtures your change affects.

Before submitting, re-check the diff:

- every changed hunk outside the fork zones carries a tag, removals commented out;
- new files and prototypes are in the fork zone with `FT14`/`ft14-` identifiers;
- any tests assert behavior that can break, never locked-in values;
- every API and YAML key referenced exists in the source, not in memory;
- no build logs, patch dumps, or scratch files are included;
- the full diff was reviewed: no stray whitespace, unintended hunks, or line-ending changes.

Balance and gameplay decisions without an established precedent should be discussed on
Discord first. Don't guess through a high-impact ambiguity.

## Reviews

Findings are severity-ordered: bugs and regressions first, then unnecessary complexity and
missing edge cases, then the rest. Stylistic preference is not a finding unless it is
material to correctness, performance, or maintainability - `.editorconfig` and
[CONVENTIONS.md](CONVENTIONS.md) already decide most of it. Point at the rule instead of
rewriting the author's code; the author fixes their PR.

Review effort goes where behavior lives: system code gets read, changes to database and
persistence paths get read twice, bulk prototype YAML gets spot-checks (the linter covers
its shape).

A revert is routine maintenance, not a verdict. A change that breaks the game goes back
out fast and returns fixed. Iterate and PR again.

## AI-assisted contributions

You own what you submit: understand the change, be able to explain its behavior, and
follow the policy in [AGENTS-FT14.md](AGENTS-FT14.md). Changes bound for an
upstream project must satisfy that project's policies, which often prohibit AI
contributions.

## License

By submitting code you confirm you own it or may license it to us. Code is AGPLv3 unless
a file says otherwise; some inherited code is MIT. Assets carry their own licenses in the
`meta.json` next to them, and some are non-commercial. Details are in [LEGAL.md](LEGAL.md).
