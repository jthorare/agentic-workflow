# Platform Detection (shared)

Canonical web/iOS/desktop detection and dispatch contract for the 6 dispatcher skills: verify-app, design-analyze, design-evolve, design-mockup, design-implement, design-verify.
Referenced via: SHARED_DIR pattern (CD2).

## Detection

**iOS** — any hit from these glob patterns, ignoring `node_modules/`, `.build/`, `Pods/`, `vendor/`, `external-skills/`:
- `**/Package.swift`
- `**/*.xcodeproj`
- `**/*.xcworkspace`

**Web** — a `package.json` whose dependencies (or devDependencies) include any of: `next`, `react`, `vite`, `vue`, `@angular/core`.

**Desktop** — a desktop UI toolkit the evidence recipe can drive. Today: Avalonia, detected by any `**/*.axaml` file or a `*.csproj`/`Directory.Packages.props` referencing a package named `Avalonia` or `Avalonia.*`, ignoring `bin/`, `obj/`, `node_modules/`, `vendor/`, `external-skills/`. The list is open: another toolkit is added here as one more detection line, and the desktop sub-skills do not change. Desktop verification also needs `<repo>/.agentic-workflow/evidence.json` with a `desktop` section (`_shared/desktop-evidence.md`); a desktop project without it is detected but not verifiable, and the sub-skill stops on that.

Only the dispatchers that have a desktop sub-skill (verify-app → `verify-desktop`, design-verify → `design-verify-desktop`) act on desktop; the others (design-analyze, design-evolve, design-mockup, design-implement) ignore it and resolve web/iOS as before.

A change counts as a **desktop UI change** when its diff touches a detected desktop project's view, style or resource files (`*.axaml`, the code-behind and view-model files beside them, theme and resource dictionaries).

## UI-surface gate

Platform detection says what kind of project this is. The UI-surface gate says whether this change needs UI evidence at
all. Browser and desktop evidence runs only when the change touches a UI surface. `ui-evidence`, `verify-app`,
`verify-web` and `verify-desktop` run the gate first; any other skill that decides on UI evidence may run it too.

```bash
SHARED_DIR="${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_shared"
bash "$SHARED_DIR/ui-surface.sh" --base origin/main [--no-ui-evidence]   # or: gh pr diff <n> --name-only | bash "$SHARED_DIR/ui-surface.sh" -
```

The script reads changed paths only. Line 1 is the decision and its reason. Exit 0 means run the evidence. Exit 1 means
skip it. Exit 2 is a usage or git error: report it, and don't guess.

- **UI surface:** components, pages, routes, views, layouts, screens, styles and themes; markup and template files
  (`.tsx`, `.jsx`, `.vue`, `.svelte`, `.html`, `.erb`, `.razor`); stylesheets; `.axaml`, `.xaml` and their code-behind;
  view models; static images and fonts under `public/` or `assets/`.
- **Not a UI surface:** backend, `api/`, `server/` and `services/` trees; migrations and SQL; CLI code; scripts; docs and
  Markdown; tests, fixtures and snapshots; skills, evals and CI config; lock files and build config.

On exit 1, record line 1 as the skip reason (`ui-evidence: skipped: no UI file in 6 changed (...)`) and move on. Don't
ask, don't open a browser and don't start the app. `--no-ui-evidence` from the owner always skips, with the line
`skip: owner opted out (--no-ui-evidence)`. The gate only decides for diff-inferred runs: when the person names screens,
routes, a journey or criteria, run what they asked for.

## Platform Resolution

| Detected | Action |
|----------|--------|
| iOS only | Invoke the iOS sub-skill with original arguments |
| Web only | Invoke the web sub-skill with original arguments |
| Desktop only | Invoke the desktop sub-skill with original arguments |
| More than one present | If the diff touches exactly one platform's files, that platform. Otherwise **Ask the user**: "<detected platforms> project files detected. Which platform should I verify? (web / ios / desktop)" → invoke chosen (a change that spans platforms is verified once per platform) |
| None present | If the request names the platform, that platform. Otherwise **Ask the user**: "No iOS, web or desktop project files detected. Which platform should I verify? (web / ios / desktop)" → invoke chosen |

All user-supplied arguments are passed through to the sub-skill unchanged.

## Dispatch contract

1. Before dispatching, write `dispatch: <sub-skill> args=<args>` as its own line in the reply text (not a Bash `echo`)
2. Dispatch literally: **Invoke skill `<sub-skill>`** with args `"<original args verbatim>"`
3. If a required argument is empty, **stop** and ask — never dispatch with a blank required arg.
