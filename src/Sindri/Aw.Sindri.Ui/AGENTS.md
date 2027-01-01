# Sindri app (Avalonia)

Views, view models and the typed client of Sindri's HTTP API. `src/Sindri/AGENTS.md` covers the rest of Sindri.

## Rules that fail the build or a test

- No reference to a `Sindri` project except the wire contract, `Aw.Sindri.Contracts`. The app uses the HTTP API and two files under `AW_SINDRI_HOME`: `control.json` and `auth/human.token`.
- The app decides nothing. Every check and state change happens in Sindri.
- View models (`ViewModels/`) use no `Avalonia.*` type. `ARCH-UI-001` checks it.
- Compiled bindings only: `x:DataType` on every view and template, no `ReflectionBinding`.
- A platform service is a port in `Platform/`. Its adapter lives in the head, `Aw.Sindri.Ui.Desktop` or the phone's.

## Where things are

| Folder | Holds |
|---|---|
| `Api/` | The typed HTTP client |
| `ViewModels/`, `Views/` | One folder per page |
| `Theme/` | Tokens (dark and light), type sizes, icons, motion |
| `Terminal/` | The terminal view |

Take colors and sizes from `Theme/`, never a literal. Reference: `docs/csharp/sindri-ui.md` and `docs/csharp/sindri-ui-design.md`. For the phone app, read `.agents/rules/iphone-duo.md` first; its board is in `docs/csharp/sindri-phone-board.md`.

## Tests

```bash
heavy --light dotnet test --project tests/Aw.Sindri.Ui.Tests --filter-class <Class>
heavy --light dotnet test --project tests/Aw.Sindri.Ui.Frames.<Group>.Tests   # rendered pages
bash src/Sindri/Aw.Sindri.Ui.AotSmoke/run.sh                                   # NativeAOT publish, zero warnings
```

A test that uses the headless Avalonia session goes in the `integration` lane. To drive the running app, use `aw-ui-driver` (`docs/csharp/ui-driver.md`).
