# Keyboard focus in Work → Linear

The native run used product commit `09b12cff4491848abd830be87e10dbe039c93625` and the same UI assembly as the 19 passing layout, scroll and collapse cases. Its SHA-256 was `df303d57ad80ba778522091d5b35c2a289f9ceaf7eb4465f0ce90033d146ad63`. The original judge decision remains partial (`baccd26d-0328-4c11-81b2-caac58a88df1`).

With filters pinned above the updates, the viewport starts at y=299. The first button starts at y=300.

The harness focuses APP-1, sends 199 routed Tab presses and checks the focused button against the inner viewport after each press. APP-200 fits between y=699 and y=731 at both widths. Shift+Tab and Tab return to APP-200. An 80 px scroll leaves focus there and Tab advances to APP-201. The page offset stays at zero in the first group.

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

## Minimum window height

The same replay at [1000 × 600](keyboard-1000-600.png) and [1728 × 600](keyboard-1728-600.png) kept the scope and Mark all seen visible through APP-201. The first list had 277 px available below both headings. The page offset stayed at zero in the first group. The last inner offset was 11563 px.

To repeat, change the 960 px height constants in the harness to 600 and use a separate output folder. The short run also checked the focused button and each fixed control against the outer viewport on every key press.

## Second group

After scrolling Assigned to you through APP-320, the replay expands Other and focuses APP-321. It sends 40 Tab presses through APP-361. The card heading, action and scope stay above the Other heading. The first visible row can cross the scroll boundary. The focused row fits entirely within the viewport.

| Height | 1000 px wide | 1728 px wide | Page offset |
| --- | --- | --- | --- |
| 600 px | [APP-361](other-1000-600.png) | [APP-361](other-1728-600.png) | 309 px |
| 960 px | [APP-361](other-1000.png) | [APP-361](other-1728.png) | 259 px |
