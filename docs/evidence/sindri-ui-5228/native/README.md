# Keyboard focus in Work → Linear

The native run used product commit `01b98d864c768ff17ea8f3ac678441e485a9ae0f` and the same UI assembly as the 15 passing layout, scroll and collapse cases. Its SHA-256 was `c7e8454d91619c439564588805cc1fe4ea83937243792f0f88220bad0b5131da`. The original judge decision remains partial (`baccd26d-0328-4c11-81b2-caac58a88df1`).

With filters pinned above the updates, the viewport starts at y=299. The first button starts at y=300.

The harness focuses APP-1, sends 199 routed Tab presses and checks the focused button against the inner viewport after each press. APP-200 fits between y=699 and y=731 at both widths. Shift+Tab and Tab return to APP-200. An 80 px scroll leaves focus there and Tab advances to APP-201. The page offset stays at zero.

| Window | First row | Row 200 |
| --- | --- | --- |
| 1000 × 960 | [APP-1](first-focus-1000.png) | [APP-200](keyboard-1000.png) |
| 1728 × 960 | [APP-1](first-focus-1728.png) | [APP-200](keyboard-1728.png) |

The images show the dark ShellWindow client area rendered on macOS with synthetic API responses. The ticket supplies the visual target because the manifest lacks this screen. The harness uses Avalonia events and scroll offsets. LinearUpdateScrollTests covers wheel input and the click that clears both groups.

## Reproduce on macOS

Run under the QA and heavy job locks from the repository root. The project template takes the checkout path as RepoRoot.

```bash
set -eu
out="$(mktemp -d)"
src=docs/evidence/sindri-ui-5228/native
cp "$src/Native.csproj.txt" "$out/Native.csproj"
cp "$src/Program.cs.txt" "$out/Program.cs"
export AW_UI_FRAMES=1 AW_SINDRI_HOME="$out/home"
dotnet test --project tests/Aw.Sindri.Ui.Tests/Aw.Sindri.Ui.Tests.csproj --filter-class Aw.Sindri.Ui.Tests.Linear.LinearUpdateLayoutTests Aw.Sindri.Ui.Tests.Linear.LinearUpdateScrollTests
dotnet build "$out/Native.csproj" -p:RepoRoot="$PWD"
cmp artifacts/bin/Aw.Sindri.Ui.Tests/debug/Aw.Sindri.Ui.dll "$out/bin/Debug/net10.0/Aw.Sindri.Ui.dll"
dotnet "$out/bin/Debug/net10.0/Aw.Sindri.Ui.Frames.Tests.dll" "$out"
```
