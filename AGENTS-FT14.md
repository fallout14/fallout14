# Fallout 14 Agent Instructions

Fallout 14 is a C# multiplayer game built on RobustToolbox. Its content
descends from Space Station 14 through Einstein Engines, Nuclear 14, and
Misfits: Nuclear Wasteland.
These are repository defaults. User instructions take precedence over
these defaults and skill guidance, subject to higher-priority instructions
and tool permissions.

Technical rules are in [CONVENTIONS.md](CONVENTIONS.md).

## Carry the task through

Complete requested work through appropriate verification. Resolve routine
choices from the repository and conversation. Ask when missing information
would materially change the outcome and cannot be inferred; continue
independent work while waiting.

Honor corrections and scope changes. A status question does not cancel the
task. Preserve unrelated edits, including work from other agents.

Skills provide relevant workflows, not additional approval gates. Reuse
authorization already given. If an instruction blocks progress, identify
its file, quote the relevant rule, and explain the remaining dependency.

## Ground changes in the source

Read the relevant implementation and callers before editing. Verify APIs,
YAML fields, and behavior against source. Trace prototypes by ID through
their components and systems.

This codebase mixes eras. The engine is current (v297, `net10.0`), content
compiles as C# 12, and gameplay systems come from Einstein Engines, not
current Wizden. Knowledge of either modern Wizden content or old engine
APIs can be wrong here; check the checkout. Many files hold commented-out
code, so confirm a match is live before relying on it.

Follow `.editorconfig`, relevant `CONVENTIONS.md` sections, and nearby
working examples. Consult engine documentation when source leaves a gap.

Components hold data; systems hold logic. Keep server authority, client
prediction, networking, and lifecycle ownership consistent with the
existing feature.

## Keep changes focused

Fix the cause at its source of truth. Reuse existing helpers and extension
points. Add abstractions, configuration, and defensive checks when the
actual requirements justify them.

Preserve behavior outside the requested change. Avoid unrelated refactors,
formatting, and file moves. Keep mechanical migrations distinguishable
from behavior changes. Do not grow the largest systems
(`FactionWarSystem`, `RequisitionsSystem`, `FactionRosterSystem`,
`ServerDbBase`) when a new system or partial fits.

Comments explain constraints, invariants, and non-obvious decisions.
Keep debugging history out of the code. Preserve useful errors and
diagnostics. Support performance claims with measurements.

Do not commit build logs, patch dumps, session notes, or other scratch
files.

## Respect fork boundaries

Place new code, prototypes, and assets in `Content.FT14/`, the only
fork-owned zone. Use `FT14`/`ft14-` identifiers for new work. Follow
existing feature lineage and avoid unrelated moves between fork and
inherited areas. A CI check rejects files under the old `_Misfits`
locations. Fork maps are the exception: they stay in
`Resources/Maps/Misfits/` and `Resources/Prototypes/Maps/Misfits/`.

Prefer events, partials, and supported overrides for inherited behavior.
Keep unavoidable edits to inherited files small. `GameTicker`,
`ServerDbBase`, `StyleNano`, and `ServerApi` already carry many fork
edits; add a hook or partial instead of another inline block.

Mark deliberate changes outside fork-owned zones with `FT14` tags
using the syntax in `CONVENTIONS.md`. Use one tag per contiguous block.
Leave existing `#Misfits`, `#Cythisiax`, and inherited fork markers as
written. Comment out deliberate removals with the tag unless the enclosing
construct is already fully tagged or rewritten.

Treat `RobustToolbox/` and its submodules as external dependencies.
Modify them only when explicitly included in the request.

Localize new player-facing strings and preserve asset license metadata.

## Take care with persistent data

Player currency, ranks, kits, and placed world objects live in the
database and survive rounds.

- Schema changes need migrations for both Sqlite and Postgres, generated
  by the `add-migration` script. Never edit a migration that has shipped.
- Re-validate entities and sessions after every `await`.
- Treat changes to save, load, and upsert paths as high-impact: state what
  existing rows will look like after the change.
- Ask before any change that rewrites or deletes stored player data.

## Verify and report

Choose checks for the changed behavior. For gameplay changes, build the
affected content projects and add or run focused regression coverage that
can detect the failure. Check multiplayer and prediction behavior when
the change depends on them.

CI does not run integration tests, and the development preset does not
start the production preset or map. Passing CI is not evidence that
round flow, spawning, or maps work; run the relevant fixture or state
that it was not verified.

For documentation and configuration, validate formats and references.
Change test expectations only with evidence that they are stale.

Review the final diff. Report the outcome, verification commands and
results, and material limitations in concise language. Distinguish
environment failures from code failures and completed checks from
unverified behavior.

## Prepare submissions

Keep each PR focused; mapping changes use one PR per map. Describe the
resulting behavior, rationale, and verification using the PR template.
Changelog entries go in the PR body's `:cl:` block; leave
`Resources/Changelog/` to the bot. Do not change a file's line endings or
add a BOM.

Do not open PRs from a branch named `master`, `main`, or `develop`; a
workflow closes them.

Code contributed here is AGPLv3 unless a file says otherwise
([LEGAL.md](LEGAL.md)). Contributions bound for an upstream project must
satisfy that project's contribution and AI-use policies.
