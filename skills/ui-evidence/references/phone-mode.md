# Phone mode (iPhone Duo simulator)

On a Mac with Xcode, `ios-run` opens each screen of the repo's phone screens manifest folded and unfolded, checks the layout without a model and compares each frame with the approved one:

```bash
ui-evidence ios-run docs/sindri/ui-evidence/ios-screens.json <run-dir> [--device <name>] [--app-build $(git rev-parse HEAD)] [--poses closed,open] [--looks light,light-large,dark,dark-large] [--screens a,b]
```

A screen's manifest entry can ask for dark and large text (`looks`), the keyboard (`keyboard`) and a fold with the app running (`fold`).

Exit 0 only when every frame shows, breaks no layout rule and is `unchanged` or `looks-right`. Exit 2: `report.md` names each failed frame and why. Exit 4 is the Mac's problem, not the app's. Publish with `gh-publish` as usual; the comment shows closed beside open. Details: `docs/csharp/evidence-ios.md` in the agentic-workflow repo.
