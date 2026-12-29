# Sindri UI (C#): the app shell

The Sindri app is an [Avalonia UI](https://avaloniaui.net/) desktop app (readiness spec §4a "UI", `.agents/rules/csharp.md`
"The UI package"). Stage S1b ships its shell: one window that shows the control plane's status, the same status
`sindri status` prints, kept live from the event stream, and that says "Not running" with the fix when the control plane
is down. It is its own package, `SindriUi` (tier 4 in `deps.yaml`), and it holds no logic: every verdict comes from
Sindri's handlers (factory addendum §17.27.1). `scripts/install-cs.sh` publishes it beside `sindri` and links nothing for it: bare `sindri` finds it.

## Shape

| Project | Holds |
|---|---|
| `src/Sindri/Aw.Sindri.Ui` | The views (`SindriApp`, the shell under `Views/Shell`), the view models, the typed client of Sindri's HTTP API, and the ports for platform services |
| `src/Sindri/Aw.Sindri.Ui.Desktop` | The thin desktop head: `Main`, the composition and one adapter per port. NativeAOT binary `sindri-ui`. No views or view models |

- **No Sindri project reference.** The app reaches Sindri only through its HTTP contract (`docs/csharp/sindri.md`
  "Command layer and API": `GET /sindri/ping`, `GET /sindri/status` and `GET /sindri/events`) and two files under
  Sindri's home ("Files"): the endpoint record it finds the API by (`control.json`) and the per-start human token
  (`auth/human.token`, API spec §6) it sends as `X-Sindri-Token`. `deps.yaml` declares them as the `SindriUi -> Sindri`
  **http** and **file** edges (one file edge covers both files); `node scripts/check-deps.mjs` finds them in the app's
  C# projects (a literal starting with Sindri's route prefix `/sindri/`; the literals `"sindri-app"` with
  `"control.json"`, and with `"auth"` and `"human.token"`) and fails on an undeclared or stale one. The head's path
  rule (`ControlFilePath.From` and `.TokenFrom`) follows the documented one in `docs/csharp/sindri.md` "Files".
- **Compiled bindings only.** `AvaloniaUseCompiledBindingsByDefault=true`, `x:DataType` on the window and every
  template, no `ReflectionBinding`, so the head publishes under NativeAOT.
- **View models carry no Avalonia types** (plain C#, `INotifyPropertyChanged`), so they test in the unit lane.
- **Hand composition, no container.** The app has a handful of view models and one client; the head builds its adapters
  and hands them to `SindriApp.Create(platform, clock)`, which builds the shell view model and the API client (a loopback
  `HttpClient` that never uses a proxy). A service locator outside a Host would fail `ARCH-DI-001`.
- **Packages.** MIT Avalonia packages only, all `[12.1.6]`: `Avalonia`, `Avalonia.Themes.Fluent`, `Avalonia.Fonts.Inter`
  (the library), `Avalonia.Desktop` (the head), `Avalonia.Headless` and `Avalonia.Skia` (tests).
  `Avalonia.Controls.WebView` `[12.1.2]` (the head, for the Workshop) has its own version numbers.

## U0: theme, ports and preferences (UI spec §14, §15, §18 U0)

U0 turns the S1b window into the shell of the UI spec (`docs/superpowers/specs/2026-10-11-sindri-ui-design.md`). Its
contract unit added:

| Part | Where | What |
|---|---|---|
| Tokens | `Aw.Sindri.Ui/Theme/Tokens.axaml`, `Tokens.Light.axaml` | Every §14.1 colour as `Color.<Key>` and `Brush.<Key>` (dark default in `Tokens.axaml`, light theme variant in `Tokens.Light.axaml`); the §14.2 ramp as `Type.<Step>.Size` and `.LineHeight` with one `Type.Scale`; `Space.*` (Double and `.Thickness`), `Radius.*`, `Size.*`, `Motion.*`, `Easing.Standard`; `Font.Text` (Inter) and `Font.Mono` |
| Type ramp | `Theme/Typography.axaml` | `TextBlock` classes `page-title`, `detail-title`, `body`, `body-strong`, `caption`, `eyebrow`, `button`, `mono`, `kbd` (a Styles file: a ResourceDictionary can't hold styles). `TextScale.Apply` scales them 0.9–1.3 from the token bases |
| Fluent | `Theme/FluentOverrides.axaml`, `FluentOverrides.Light.axaml` | The §14.4 dark and light palettes, theme-scoped button, combo box and tooltip brushes, `ControlCornerRadius` = `Radius.MD`, and the §11.1 focus ring: 2 px `PrimaryHover` at full opacity, 2 px outside the control, with the adorner layer's clip off (it clips an adorner to its control's bounds, which hid the ring); a full-width region (`focus-region`: the top bar, the page, the sheet) draws it 2 px inside instead. `Aw.Sindri.Ui.Rendering.Tests/Views/FocusRingTests` checks it as rendered (that project draws with Skia; the main test project does not) on each control the keyboard reaches. No shadows |
| Mono font | `Theme/Fonts/` | JetBrains Mono 2.304 Regular and Medium, unmodified, with `OFL.txt` (SIL OFL 1.1, no Reserved Font Name), embedded as `AvaloniaResource`. From the release asset `JetBrainsMono-2.304.zip` (SHA-256 `6f6376c6ed2960ea8a963cd7387ec9d76e3f629125bc33d1fdcd7eb7012f7bbf`) |

`SindriApp.axaml` merges the tokens and includes the two style files. **No hex colour outside `Theme/`**, and
`InkTertiary` only for disabled text: the unit lane checks both, recomputes every §11.1 contrast pair from the token
values, and holds every Fluent value equal to its token (`tests/Aw.Sindri.Ui.Tests/Theme/`). `docs/sindri/DESIGN.md`
takes the ring, the darker primary hover and pressed fills, and `semantic-error` (X22).

**Ports** (`Aw.Sindri.Ui/Platform`, public because heads implement them; each has a fake and a contract base in
`tests/Aw.Sindri.Ui.Testing` that the head's adapter binds to):

| Port | Desktop adapter (Unit B) | Contract base |
|---|---|---|
| `IMotionPreference` (`ReduceMotion`, `Changed`) | macOS `NSWorkspace`, Windows `SPI_GETCLIENTAREAANIMATION`, GNOME `enable-animations`; bound over a drivable OS seam | `MotionPreferenceContract` |
| `ISingleInstance` (`TryClaim`, `Send`, `Messages`, `Retire`, `HolderProcessId`; `InstanceMessages.Focus`, `MaxLength` 512) | A local channel only the user can open, under `$AW_SINDRI_HOME/ui/`. A message only navigates: the app reads it as a `DeepLink` and ignores anything else. `Send` is true only once the running instance has **handled** the message, never because a lock is held: a holder that doesn't read gives no answer, and the message isn't handed over later. Handling is one decision, `InstanceMessage.TryAct()`: the app claims it on the UI thread just before acting (or the reader coming back for the next message claims it), the first claim wins and is the sender's answer, and the message is withdrawn (`InstanceMessage.Withdrawn` cancelled, `TryAct()` false) as soon as the sender has been answered or has given up, so a message acted on is never answered "not handled" and one whose wait ended is never acted on late (`SingleInstanceContract.A_message_acted_on_is_acknowledged_and_then_withdrawn`) | `SingleInstanceContract` |
| `ITray` (`Show(TrayView)`, `Shown`, `OpenRequested`, `QuitRequested`; `TrayState` Neutral, NotRunning, Stale) | Avalonia `TrayIcon`; menu labels escape `_` | `TrayContract` |
| `IClipboard` (`SetText`: true once the platform holds it, false when it refused) | `Views/AvaloniaClipboard` over the window's `TopLevel.Clipboard`: one adapter every head shares (Avalonia's clipboard belongs to the window), so it is not in `SindriPlatform`; the view models take it as a required constructor argument (no null object) | `ClipboardContract` (fake; the adapter under headless, which accepts a write but keeps nothing, so only the acknowledgement and the refusal are checked there) |
| `IPreferencesStore` (`Location`, `Read`/`Write` of the bytes, like the endpoint record) | `$AW_SINDRI_HOME/ui/preferences.json`, 0600, temp file and rename | `PreferencesStoreContract` |

A head hands its adapters to `SindriApp.Create(SindriPlatform, TimeProvider)` (`SindriPlatform` bundles them, so a
new port doesn't change the signature).

**The desktop adapters** (`Aw.Sindri.Ui.Desktop`, Unit B) keep the app's own files in a `ui/` directory of Sindri's home
(the directory `ControlFilePath` resolves; `UiStatePaths`), created 0700, every file in it 0600 (`OwnerOnly`; on
Windows the profile's ACLs do it):

| Adapter | How |
|---|---|
| `FilePreferencesStore` | `ui/preferences.json`; a write goes to a new 0600 temp file beside it, flushed to disk, then renamed over it |
| `SocketSingleInstance` | The claim is an exclusive lock on `ui/instance.lock` (the OS drops it when the process dies, so a crash leaves no claim); its holder records its process id in `ui/instance.pid` (0600; removed on exit), then removes a crashed instance's `ui/instance.sock` and listens there (a Unix domain socket, 0600; AF_UNIX on Windows 10 and later too; when the path is longer than 100 bytes (under sun_path's 104 on macOS and 108 on Linux), as in a deep temp home, the socket goes to `$TMPDIR/sindri-ui-<hash of the path>/`, 0700). A later launch writes one UTF-8 message ending in a newline, keeps its side open and reads one byte back: 1 once the holder's reader has handled the message (`Views/InstanceListener` reads from the app's framework start-up on: before the window shows it answers `focus` at once and keeps the latest deep link; after, `AppLifetime.Receive` handles each on the UI thread before the next is read), 0 refused. The listener refuses an empty message, one over 512 characters, one that isn't UTF-8 or one without its newline; it waits 1.5 s from a message's arrival for the handling and the sender waits 2 s, so a holder that doesn't handle it (an app whose framework start-up failed or hangs, or a wedged one) gives no answer. A message nothing handled in time, or whose sender has gone, is dropped; one already handed to the app is withdrawn (`InstanceMessage.Withdrawn`), and `Views/InstanceListener` claims it with `InstanceMessage.TryAct()` on the UI thread and acts only when that returns true, so a busy UI thread never acts on it late and an acted-on message is never answered "not handled" |
| `SingleLaunch` | `Program` claims before Avalonia starts; a later launch sends `focus` (or its one argument when it is a deep link, `sindri://` optional) and exits 0 once the running app handled it. With no answer it claims again every 50 ms for up to 3 s (a quitting holder refuses at once and goes within about a second, review run 5): if the holder ended meanwhile, this launch runs the app; otherwise it exits 1 with `sindri-ui: Sindri app is running but not answering (pid N): quit it or kill it` on standard error. Exit codes: 0 handed over (or the app quit), 1 a holder that doesn't answer, 2 the app failed (SND-UI-004) |
| `AvaloniaTray` | Avalonia's `TrayIcon`, created on the first `Show` and registered with the app through `Views/AppTrayIcons` (Avalonia makes the native icon only for an icon in the Application's `TrayIcon.Icons`); `TrayMarks` draws Sindri's mark in the theme's Ink, filled (Neutral), hollow (Stale) and hollow struck through (NotRunning), as macOS template images; menu labels double each `_` |
| `PolledMotionPreference` | The OS reader at start and every 2 s on the injected `TimeProvider`: macOS `NSWorkspace.accessibilityDisplayShouldReduceMotion` through `objc_msgSend` (`MacMotion`), Windows `SPI_GETCLIENTAREAANIMATION` (`WindowsMotion`), GNOME `gsettings get org.gnome.desktop.interface enable-animations` (`GnomeMotion`; no gsettings, a failure or a hang past 3 s reads as off) |

`Views/AppLifetime` (in the app, so every desktop head shares it) is the window's life around these: closing the
window hides it (the app stays in the tray; an OS or app shutdown still closes it), the tray's Open brings it
forward, its `Add card` item (there while Sindri
answers, its Needs-you list has been read and the board is turned on) brings it forward at `board/add-card`, and Quit ends the app (`ShutdownMode.OnExplicitShutdown`) once the window's bounds are recorded and the
preferences queue is written (at most `AppLifetime.SettleWithin`, 1 s on the injected clock); when the OS ends the app
(⌘Q, the Dock, logging out) `ShutdownRequested` isn't cancelled, which would hold up a logout, but the bounds are
recorded and the UI thread waits up to the same second for the write. The tray follows `ShellState` (Normal: Neutral,
"Sindri · running"; NotRunning: NotRunning; every other state: Stale, "Sindri not responding"), and an instance message
is either `focus` (bring forward) or a `DeepLink` (bring forward, then the shell's `Navigate`); anything else is ignored,
and no message runs an action. `SindriApp` starts `Views/InstanceListener` in `OnFrameworkInitializationCompleted`; its
`ShellOpened` (`Views/SindriApp.Lifetime.cs`) builds the `AppLifetime` over the window, the tray, the shell's `Navigate`,
the shutdown and the settle step once the shell window shows, calls its `Start(desktop, shell)`, hands it the listener's messages (`Deliver`, which first applies a deep link kept from
start-up), and disposes it on exit.

**Preferences** (§12.3) are `UiPreferences`: `version` (1), `window` (x, y, width, height), `sheetWidth`, `lastPage`,
`seenIds`, `paletteHistory`, `textScale`, `reduceMotion`, camelCase JSON. A head's store only moves bytes; the app's
`ViewModels/Preferences` (`Load`, `Update`, `Flush`; one instance, built in `SindriApp.Create` and shared by the shell
and Settings, queues every read-change-write behind the one before) parses and writes them through `Api/PreferencesJson`, so clamping is the same
on every head: the window grows to 1,000 × 600 (bounds that
aren't finite are dropped), the sheet is 420–760, the scale 0.9–1.3, an unknown page reads as Home, and the id lists
drop blanks and repeats and keep their newest 500 and 20. A malformed file, or one of another version, reads as the
defaults.

**Copy** the app owns (§12.4) lives in `ViewModels/Labels.cs`. **Deep links** (§3.3) are `Navigation/DeepLink`.
**The caller headers** `X-Sindri-Caller: human`, `X-Sindri-Client: ui` and `X-Sindri-Token: <the per-start token>`
go on every request (§9.1, API spec §6); never `X-Sindri-Terminal` and never `Origin`. The token comes from the
`IHumanTokenSource` port (the desktop adapter `FileHumanToken` reads `auth/human.token` under the same home as
`control.json`), read at each call like the CLI's, so a restarted control plane's new token is sent with no app
restart. With no token file, or one the platform can't read, the call goes without it (the unreadable file is logged
with its path and the exception's type), and Sindri's 403 says why. The token goes only into its header: never into an
error, the log or the window. The status
carries `apiVersion` from API P1 (`SindriApiClient.AppApiVersion` is 1; absent means no mismatch).

**The shell** (UI spec §3.2, §4.1; `Views/Shell/ShellView`, a user control, over `ViewModels/Shell/ShellViewModel`; the desktop shows it in `Views/Shell/ShellWindow`, which keeps only the title, the size and the bounds, and a head with one view gets it from `SindriApp` under a single-view lifetime) replaces S1b's
window. `SindriApp.Create(SindriPlatform, TimeProvider)` builds the view model over the head's endpoint record and
preferences store, restores the preferences (window bounds, sheet width, last page), then shows the window and follows
the control plane; the platform wiring (tray, single instance, close-to-tray) receives the window through the partial
`ShellOpened` hook. The head's `Composition.Compose` passes its `SindriPlatform`; S1b's `Create(records, clock)` is
gone. Every view loads its XAML through the generated `InitializeComponent()` (never `AvaloniaXamlLoader.Load(this)`,
which leaves the `x:Name` fields null; `Views/NamedControlsTests` checks each view's), and `Views/StartupTests` drives
this start-up path the way the head does (`Create`, `Initialize`, `OnFrameworkInitializationCompleted` with a classic
desktop lifetime).

**The UI context.** The app factory (`SindriApp.Create`) installs Avalonia's synchronization context before it builds any view model, because `AppBuilder.Configure` runs it before Avalonia does; `UiContext` throws when it is posted to from another thread with no context, and a test that has pool-thread timers and no UI thread uses `InlineUiContext`.

**Start-up never fails silently.** The start-up and the following run as one task on the UI thread; when it throws,
the app logs `SND-UI-004` through `SindriPlatform.Log` (an `ILogger`; the desktop head's is `Aw.Kernel.Telemetry`'s,
JSON lines on standard error, `AW_LOG_LEVEL`) with the exception's type only (no message, no stack: they can carry paths
and payloads). The desktop app then ends with exit code 2 (`SindriApp.FailedExitCode`) instead of staying up without a window or tray.
An app with one view (a phone) can't end itself: it stays open and `StartFailedView` shows the code and the exception's type, with the focus on its title.
`SingleLaunch` then writes `sindri-ui: failed (SND-UI-004); the log names the cause unless AW_LOG_LEVEL is none`
on standard error. `SingleLaunch` is also the head's boundary: anything that throws before or around the app (composing the
platform, claiming the instance when `ui/` can't be made, a hand-over socket it can't use, ending the instance and the
motion poll after the app quits; `ui/` removed while the app ran counts as already cleaned up) is logged the same way (`SND-UI-004`, the type
only, never the message, which can name the home), with a line that names the exception's type (`sindri-ui: failed (SND-UI-004: IOException)`; neutral words, since the failure can come after a normal run), and exit 2; never an unhandled exception.

| Part | What it shows |
|---|---|
| Top bar (48 px) | Brand; the six tabs Home · Projects · Work · Context · Agents · System (counts empty until their routes); the ⌘K field, which opens the palette (U1); the health pill, which opens Health (while Sindri isn't running or is starting it is only the state: disabled, its word undimmed, since the card over the page is the health state and Health has nothing to show; the tabs stay clickable, the chosen one stays marked, and each shows the card. A click still answers, against the last known address, or says Sindri isn't running; what is on screen, a pull request link opened then, and a read that failed are read again once Sindri is back). When they don't all fit (the 1,000 px minimum, text scale up to 1.3) the bar steps down in `TopBar.axaml.cs`: the ⌘K field folds to its magnifier, then the pill's age drops (the pill's accessible name keeps it), then the brand keeps its mark alone. The pill's word always shows |
| Home panels' bodies | "not served yet", centred in the panel |
| Home | The page title, three frames (Needs you, Running · With you, Queued), each "not served yet", and the Sindri health strip: the health line (§4.8) over the fields the status carries today (`Running · pid · epoch · API v1 · N services · profile <state>`; "Not running" when it isn't), which opens Health on a click or Enter |
| Queue, Decisions, Services, Settings | The title and "not served yet"; Settings is the slot `Views/Settings*` fills (⌘, opens it) |
| Health | S1b's status card (`HealthViewModel`: lease, API, profile, services, last event) |
| Detail sheet | A deep link's subject over the page at the right, 520 px (420–760, dragged by its left edge and remembered); it belongs to the page it opened on, so another page doesn't draw it or read it, and coming back shows it again (a sheet that holds typed text is never replaced: it comes up on its page, with its discard question when it has one); Esc closes it and leaves an edge tab that reopens it; below 1100 px it covers the page with a Back button, focus moves to its heading, and the page (disabled under it) leaves the tab order and F6 until the sheet closes or stops covering |

The pre-API states (`ShellState`, highest first): **version mismatch** (the status's `apiVersion` differs from
`AppApiVersion`: a full-window panel with both versions and "quit both and run" around `sindri` in the command chip, no top bar), **not running**
(S1b's panel and reasons, closing with "Looks again every 2 s", the follower's retry wait), **connecting** (skeleton rows, first load only), **unreadable** (`SND-UI-003`, or Sindri's own 403 after the token retry with its code and detail: a banner with
the code and **Restart Sindri**, its parts in a wrap panel so a long reason wraps and the button moves to its own line
rather than past the window's edge at 900 px, as the not-responding banner's does. The button sends `POST /sindri/restart`
to the address that gave the unreadable answer, also when the app never read a status,
waits for the old process to end and starts the installed build; a refusal (runs still open) shows in the banner; the page keeps its last data and the pill reads "Unreadable · stale"), **stale** (30 s
without an event, a status or an answered ping, on the injected clock: the pill reads "⌛ stale · updated Ns ago" with
**Refresh** beside it; otherwise "✓ Running · updated Ns ago", re-worded every second). Refresh follows §4.1's command
lifecycle: while it is in flight it is disabled with its label kept and a spinner in its icon's place (still under
reduced motion), "Sending…" is announced after 300 ms through a polite live region (not shown), and a second click does
nothing. Its answer counts only when the follow decided no state while it was in flight, the views are still normal or
stale, and it came from the pid and epoch the follow checked with ping; otherwise it is dropped, so a late answer never
shows Running over Not running or Unreadable. After three failed refreshes the pill keeps "stale" and a banner under
the top bar reads "Sindri not responding" in full with **Refresh**, since the sentence doesn't fit the pill at
1,000 px. The view models carry no Avalonia types; views bind the app's copy through `ShellText` (compiled bindings
resolve public members only, and `Labels` is internal). F6 / Shift+F6 cycle top bar, page and sheet; on macOS ⌘⌥→ / ⌘⌥← do the same (owner decision, 2026-10-12;
UI spec §8), since with the default "Use F1, F2, etc. keys as standard function keys" off F6 is the Focus key there and
reaches the app only with fn held (fn+F6 and fn+Shift+F6). Ctrl+F6 isn't bound. The window's minimum is 1,000 × 600 (seven tabs fit; `Size.WindowMinWidth` in `Theme/Tokens.axaml` and `UiPreferences.MinWidth`).

**Focus never goes nowhere (§11.2).** When the focused control disappears, focus moves to a neighbour: Refresh keeps
focus through its in-flight phase and gets it back when the refresh fails; when Sindri answers and Refresh hides, the
health pill gets it. Reopening the sheet from its edge tab moves focus to the sheet's heading at every width (beside
the page the tab hides as the sheet opens), as opening a covering sheet does. Closing the sheet returns focus to the edge
tab when the tab reopened it, otherwise (a deep link) to the page region. Narrowing the window below 1100 px with the
sheet open moves focus on the page (now disabled under the sheet) to the sheet's heading. A state change that hides the focused control moves focus to its region's neighbour: the pill in
the top bar, the page region in the page (`ShellView.KeepFocus`, `TopBar.KeepRefreshFocus`).
The mechanics: the three regions (Page, Sheet, the top bar) are Borders with `AccessibilityView=Control` and
`ControlTypeOverride=Group` (the `focus-region` style) so they have a named peer; the modal cards (shortcuts, palette, create) are Window-typed; `SheetTitle` is a Border typed Text that wraps
the raw `SheetSubjectText`, so its name is the kind noun and the subject. **A page change by a navigation command** (a G-chord,
the palette's Go to, a pointer click on a nav tab) always lands focus on the new page's region wherever focus was (the pill, a nav item, a sheet
beside the page), and `ShellView.KeepFocusOrReannounce` does it: Avalonia 12.1.3 has no `ClearFocus`, so when the region
already has focus it pulses `Page.IsEnabled` false and true (focus drops) and focuses it again, which raises the fresh event
the screen reader speaks. From the palette, opened from the region, it raises two (the palette's close hands focus back, then the re-announce); the page changes before the palette closes, so both carry the new page's name. Over a
covering sheet the page is disabled and the usual keep-focus rule applies. ⌘, keeps its own rule (Settings' filter box,
once, via `_openingSettings`). The nav tabs are a tabs pattern with automatic activation: Right, Left, Home and End on a focused tab select the neighbouring
tab and focus stays on that tab (`ShellView.NoteNavigationKey`; only a pointer click on a tab moves focus to the region).
Other page changes that are not a navigation command (`LeaveSettings`, the Home health strip, the pill's `GoTo(System)`) take the
same path as a chord; any new one would too unless it says otherwise. Whether the OS screen reader speaks it is not provable headless.

### Settings and reduced motion (§3.3 ⌘,, §11.4, §14.2)

`Views/SettingsView` over `ViewModels/Settings/SettingsViewModel`: the in-app **Reduce motion** switch and **Text size**
(a slider, 90–130 % in 10 % steps, clamped by `UiPreferences.Clamp`). Both are kept in the preferences: a change is
written over whatever else the file holds (read, replace the two fields, write, through the app's one preferences queue, shared with the shell), and a write
the platform refuses leaves the change applied for the session. Motion is reduced when the OS asks
(`IMotionPreference`, re-read on `Changed`, posted back to the UI thread) **or** the switch is on; while the OS asks, the
page says "On in your system settings" and the switch can't turn it off. Settings is local preferences, so it stays
reachable while Sindri is not running: ⌘, shows it over the Not running card, and Esc returns to the card.

The theme is changed in one place each: `Theme/Motion.Apply(resources, reduce)` sets every `Motion.*` duration to 0, or
back to its token value, and `Theme/TextScale.Apply` scales the ramp. `Views/SettingsTheme.For(resources)` is the view
model's apply callback over both. **At start-up** `SindriApp` builds
`new SettingsViewModel(preferences, platform.Motion, SettingsTheme.For(Resources))` (the shared `Preferences` the shell also has) on the UI
thread, awaits `Load` once before the window shows (the stored scale and motion apply before the first frame; an
unreadable preferences file leaves the defaults), puts `new SettingsView { DataContext = settings }` in the shell's
`SettingsSlot`, and disposes it on exit. The shell and Settings each write only their own fields, through the one queue, so neither writes back what it read before the other's change. Stock Fluent controls'
own transitions don't read the `Motion.*` tokens: `SettingsTheme.Follow(window, settings)` keeps the window's
`reduce-motion` class in step with `IsMotionReduced`, and `Theme/FluentOverrides.axaml` turns those transitions off
under it (today the ToggleSwitch knob); another stock control with its own transitions gets its line there.

### Standing instructions in Settings

`Views/Instructions/StandingInstructionsSection` over `ViewModels/Instructions/StandingInstructionsViewModel`: the text for all agents and one for a chosen board, over `GET` and `POST /sindri/instructions` ([rules](sindri.md#standing-instructions)). The view model lives as long as the app, so typed text survives another page and another board. A removed board stays in the picker, read only, while it holds unsaved text.

### The Settings filter (#3362)

A filter box sits under the Settings title, 360 px wide and on the left. Below it a list of the sections stands on the left and the chosen section on the right. Typing shows every section whose text holds every word typed, lists only those, and names them on a "Found in:" line. Down from the box reaches the list, and Enter there or in the box opens the section with the keyboard in it. Esc clears the search, and without one goes from a section back to the list.
It matches whole sections, not single rows: "reset" keeps the section that has a Reset button.

The sections are the setup checklist, the model, label and product-surface
choices, Instructions, Sandbox, Library, Connections, Remote access, and This app. A section matches on the text it shows: headings, row labels, buttons and descriptions. The view reads that text from the page when the
filter changes. A few synonyms (zoom, font and animation for This app) match too.

`ViewModels/Settings/SettingsFilter` holds the rule and `SettingsViewModel.Filter` the text.

When no section matches, the page says "Nothing matches" and "Esc clears the filter."

Esc in the box clears it. Ctrl+, (⌘, on macOS) opens Settings with the cursor in the box. With Settings already open, Ctrl+, puts the cursor back in the box.
The page also scrolls to its top, because the box brings itself into view and would otherwise hide the title under the top bar. The box's placeholder names the shortcut for the OS.

### Leaving graph edit mode on a workflow (#3655)

Done leaves edit mode. With the step settings sheet open and a field changed, Done asks first: "Save your changes?" with Save, Discard and Keep editing.
Save leaves edit mode only when the save worked. A failed save keeps the sheet and its error. A save already in flight finishes first, and its result decides.

Escape follows the same rules. With the sheet open, Escape closes the sheet, as before. With the question showing, Escape answers Keep editing.
With the sheet shut in edit mode, Escape does what Done does. The page takes the key first, so the shell's own Escape never sees it.

### Model choice in Settings (model-pick spec 8)

Below the checklist, `SettingsView` has one read-only section over `ViewModels/Settings/ModelChoiceViewModel` (`SettingsViewModel.ModelChoice`, the shell's `Health.ModelChoice`, fed by every status): the line "Model choice: on", "Model choice: off. Steps use the agent's default model."; the sentence "The model picker reads each step's brief and files and picks the cheapest model that works. Change it in the profile; it takes effect on save. Retention is the provider's."; and a Copy button for three lines: the profile file's path (`profile.source`, left out when not known), `sindri profile validate`. The app derives nothing: on or off is `profile.modelPick`, which Sindri computes from the live profile's `workflow.agent.pick`, and there is no edit verb.

### The setup checklist in Settings (setup spec §2.4, F3 slice 2)

The first section of `SettingsView` is the five-step checklist over `ViewModels/Setup/SetupViewModel` (`Views/Setup/SetupChecklist`); the local preferences sit below it under "This app".
`SettingsViewModel.Setup` is the shell's `SetupViewModel` (an optional constructor argument: a host without setup shows only the preferences). There is **no Setup page and no card on Home**:
Home gets one 40 px line, "Finish setting up Sindri" with the count (`SetupHomeLink`), while any step is not done or skipped, and Home hides the `setup:*` rows of Needs you meanwhile (the line stands for
them; Needs you elsewhere and the tray keep them). Every way into Settings (the rail, ⌘,, the chord G U, the deep link `setup`, Home's line) goes through `ShellViewModel.GoTo`, which tells
the page where to start (`SetupViewModel.RevealChecklist`). The page starts at its top. G U, the link `setup` and Home's line name setup, so they bring the checklist into view (`AimAtChecklist`).

`GET /sindri/setup` is read on connect and with every event. The app owns the words: titles by step id (`Labels.SetupTitle`), the line under a title for the step/state pairs the spec has copy
for (else the served `why`; a done row shows the served `detail`), and the five state words To do, Working, Done, Failed, Needs you on `StateChipView` (a skipped step says Skipped; a state this
build doesn't know shows the To do chip with its own word). A row is an `Expander` (`SetupStepRow`): a step that needs the person or failed opens by itself, opening a row never closes another,
and the person's choice survives a read. The progress strip is one 4 px segment per step (`SegmentStrip`: done, working, to do). The row's one action lives in its body: the map shows **Retry** only when it failed, which sends `RefreshContextMap` (`POST /sindri/context/map/refresh`; the client is `ISindriApi.RefreshContextMap`). Retry sends once, the
row shows Working until the next read, and a 409 `SND-JOB-409` (the running job) shows as already building, not as an error. Fallbacks: a 404 says "Setup isn't available in this build yet."; no answer
says "Sindri isn't running" with a **Start Sindri** button (the shell's own start; the launcher command shows when the app can't start it, the program is missing or the start failed, with the install line or log path). The accounts step's button opens the Connections page, and an account connected there finishes the step. Not built here (slices 1, 3, 4): the typed and held confirmations in their rows, the per-agent list and the
repo form.

### LiveSetting on macOS (§11.4, §18.2; U0 spike)

**Finding: supported in Avalonia 12.1.3, for a `TextBlock` whose `Text` changes; unconfirmed by ear.** The owner's
VoiceOver pass below confirms or refutes it.

**Method:** read the source at tag `12.1.3` (commit `8eeda4f6`) and checked the shipped binary
(`~/.nuget/packages/avalonia.native/12.1.3/runtimes/osx/native/libAvaloniaNative.dylib`).

- `AutomationProperties.LiveSetting` (`src/Avalonia.Controls/Automation/AutomationProperties.cs`) is read by
  `ControlAutomationPeer.GetLiveSettingCore`. `TextBlockAutomationPeer` raises a Name change when `Text` changes;
  `ControlAutomationPeer` raises none when `AutomationProperties.Name` itself changes, so a bound name on a `Border` or
  panel is **not** announced.
- macOS (`native/Avalonia.Native/src/OSX/automation.mm`): the element reports `AXARIALive` (polite or assertive); on a
  Name change it posts `NSAccessibilityTitleChangedNotification` and, when the live setting isn't Off,
  `raiseLiveRegionChanged`: `AXLiveRegionChanged`, then `NSAccessibilityAnnouncementRequestedNotification` on the
  `AvnWindow` with the new name (Polite = `NSAccessibilityPriorityMedium`, Assertive = `High`). The same shape as
  Windows' UIA `LiveRegionChanged`.
- The dylib imports `_NSAccessibilityAnnouncementRequestedNotification`, `_NSAccessibilityAnnouncementKey` and
  `_NSAccessibilityPostNotificationWithUserInfo`, and holds `AXARIALive`, `AXLiveRegionChanged` and
  `raiseLiveRegionChanged`.
- History: PR #20473 (2026-01) added the attribute ("problems getting VoiceOver to actually handle the events");
  PR #21045 (2026-04) added the announcement. Issue #22312 (2026-09): up to 12.1.4, a live element's name set to `""`
  crashes the app (`NSInvalidArgumentException`) once VoiceOver or Accessibility Inspector has read the window.
  PR #22463 fixes it from 12.1.5: `raiseLiveRegionChanged` still posts `AXLiveRegionChanged`, but announces nothing
  for an empty name. No headless test can show it.

**Rules for later phases' announcements** ("N now need you", "<id> cleared", §12.4): a dedicated `TextBlock` with
`LiveSetting="Polite"` whose `Text` changes; an empty `Text` is safe and announces nothing; give it no separate
`AutomationProperties.Name` (the peer announces the name, and a second binding may lag the text); only in a top-level
window (popups aren't `AvnWindow`s). Two more from the source: once assistive tech has read the element, every `Text`
change is announced even while it is hidden, so a text that must not be spoken (a resting text, set so the next
announcement is a change again) is set only while `LiveSetting` is Off; and a hidden element has no native element, so
show it a moment before its text changes. Refresh's "Sending…" (`TopBar`'s `RefreshSending`) does both: the region is in
the tree from the click (`!Health.CanRefresh`), is live (`Polite`, through its `live` class) only while
`Health.IsSending`, which turns on before the text becomes "Sending…" and off before it goes back to its resting
"Refresh"; it is zero-width and transparent, so it takes no room and shows nothing. The Unreadable banner, the Not responding banner and the Not running card follow the same rules (WCAG 4.1.3; review run 2): `ShellView`'s `UnreadableLive`, `NotRespondingLive` and `NotRunningLive` sit outside the banners, zero-width and transparent, so each is in the tree before its state comes; each is live only while its state holds (`IsUnreadable`, `IsNotRespondingBanner`, `IsNotRunning`), and `ShellViewModel` changes that flag before its announcement ("Unreadable: " or "Not running: " and the reason, or the not-responding sentence), resting at "Sindri" while Off. Two more follow the same rules (review run 5): `MismatchLive` announces the version-mismatch card's sentence, and the card's heading (`VersionMismatchText`, focusable) takes focus when the state is entered, also mid-session, since the card hides the whole shell and leaves no neighbour for `KeepFocus`; `RunningLive` says "Running" (the pill's own label; spec §12 has no recovery sentence) when the state returns to Normal after trouble (Not running, Unreadable, stale or not responding, a mismatch), is silent at the first connect, and rests when trouble comes again (`ShellViewModel.IsRecovered`, `RecoveredAnnouncement`). `CommandOutcomeLive` (review run 5, K2) follows the same rules: it speaks a command the palette started and closed on before its outcome (see "A closed palette" under the palette), flag (`CommandOutcome.IsLive`) then text. If the pass finds it silent, the fallback is a head adapter posting
`NSAccessibilityAnnouncementRequestedNotification` through ObjC interop; no production seam is added before that.

**The owner's VoiceOver pass** (a throwaway probe window: a polite `TextBlock` changing every 3 s, an assertive one, a
`Border` with a bound name and `LiveSetting="Polite"`, and a focused `TextBox`):
1. With focus in the TextBox, VoiceOver speaks each polite change after the current speech, and the assertive one
   interrupts it.
2. With the VoiceOver cursor on the live TextBlock, it still speaks, and nothing is said twice.
3. The Border's name change stays silent (as the source predicts).
4. A change right after launch, before VoiceOver has walked the window, is or isn't spoken (the native element exists
   only once something has read the tree).
5. Accessibility Inspector shows `AXARIALive` on the element and the `AXLiveRegionChanged` and announcement events.
6. The app in the background: is the announcement still spoken?

**Linux (owner question, provisional owner default (2026-10-14 night)).** The Linux real-app proof found that Avalonia's
AT-SPI bridge exposes no live-region attribute and emits no announcement signal, only name changes, so Orca probably speaks
none of the announcements above. macOS VoiceOver is the primary accessibility target; on Linux the announcements are a
known platform limit, tracked for an Avalonia upstream fix or a later AT-SPI workaround. Nothing in U1 depends on it:
every outcome is also shown on screen.

## U1: catalog, headers and freshness (UI spec §18 U1)

U1 gives the app the API's catalog of actions, the headers and token every call carries, and the views' freshness.

**Requests (§9.1, API §6).** Every request sends `X-Sindri-Caller: human` and `X-Sindri-Client: ui`, and
`X-Sindri-Token` read from `<home>/auth/human.token` before each request (a restart mints a new one; a missing file
sends none, so the API answers `SND-AUTH-001`). Never `X-Sindri-Terminal` or `Origin`. After an accepted command the
next view query carries `X-Sindri-After: <sequence>` once (best effort, below). A refusal Sindri explains is that error: a 403 with a `title`,
or any other non-2xx whose ProblemDetails has an SND `title` and a `detail` (a command's 409 `SND-API-010`, for one),
shown as served; anything else stays `SND-UI-003`. The token comes through U0's port (`IHumanTokenSource`, above):
on `SND-AUTH-001` the call re-reads the token and retries once, then a status or ping refusal is the Unreadable banner
with Sindri's code and detail. Every such decision keys off the code, never the detail sentence. Only `SND-UI-002`
(nothing answered) is Not running.

| Route | Read when | Shown as |
|---|---|---|
| `GET /sindri/commands` | on connect and after every reconnect (a new epoch) | the controls, Health's ACTIONS card, the palette's Actions |
| `GET /sindri/status` | on connect and on each event | the pill (`health.word`, `health.problems`, `views.projectedAt`) |
| `GET /sindri/services` | on connect and on each event | the stalled / rebuilding banner (`asOf`, `empty`) |
| `POST /sindri/views/rebuild` | Rebuild views (banner, palette) | the command lifecycle |

**Controls (§7, `ViewModels/Controls/*`, `Views/Controls/CommandControl`).** One control per catalog row, keyed by
action id (labels in `Labels.Actions.cs`): `ready` is a button (it runs only when the app has a sender for it; U1 sends
`RebuildViews`), `pending:<phase>` a disabled button with a focusable `InkSubtle` line "arrives in <phase> · <cli>" and
Copy, `cli-only:<reason>` the copy block (the CLI and
Copy). A CLI with a control, bidi or invisible character is neither shown nor copied. Lifecycle (§4.1):
sending (enabled for the keyboard so focus stays on it, the view model refuses a second run; label kept, spinner; "Sending…" announced after 300 ms; a second click does nothing), accepted
("Rebuild views: done", 2 s), refused or failed (the code and `detail` inline, as served, and announced as "<code>: <detail>"; every run first rests the live region on the label so a repeat outcome is a change; a retry sets the phase to Sending before it clears the old outcome, so nothing reads half-cleared), Copy ("Copied", 1.5 s; a second Copy inside the 1.5 s rests the region and says it again). A send cancelled with its token (the window closing) leaves the phase Idle. The control's live region is dark (`IsMuted`) only for a run the command palette started and still announces; otherwise the control speaks its own lifecycle.
The clipboard is a port (`Platform/IClipboard`, `Views/AvaloniaClipboard`; see the ports table).

**Freshness (U10, E-14).** The pill reads `health.word` (Healthy, Degraded, Stalled, Rebuilding), its age from
`views.projectedAt`, then each `health.problems[].text`. Connection states win. While `views` or `health` is null (P1,
or P2 before unit E) it reads "Running" with the age from the last event or ping (Q1; the one decision point is
`HealthPill.Show`). A stalled services view shows the banner under the top bar with the view's own `empty` sentence and
**Rebuild views** (the catalog's row through the control renderer); rebuilding shows a progress banner. Each event
re-reads the status and the services view at most once per view per 250 ms (§9.2; `HealthViewModel.RefreshEvery`,
`ControlPlaneFollower.RefreshOnSignal`): the first event of a burst re-reads at once, the rest collapse into one
re-read when the window ends. A projection still behind the ledger (`cursor < ledgerHead`) or rebuilding is read again
on the same beat with no event needed (a stalled one waits for an event, it won't move by itself). `X-Sindri-After`
(the accepted command's sequence) is best effort and has one lifetime: it rides the view queries only (status, services;
never ping, the catalog, a command or the stream), goes on the stale-token retry too (the server waits up to 2 s when the views
are behind, well inside every call's 120 s deadline, and answers a stalled projection at once), and is used up by the first
answer of any kind, SND-API-011 included. A ping that shows another pid or epoch (another ledger) drops it unused. So
SND-API-011 ("views behind") is not trouble and never repeats: the follower reads the status once more at once, without
the header, and shows what Sindri says (stalled, rebuilding); only if that is behind too does the last data stay and the
next beat read again. On connect, a first status that is behind is read the same way, and the URL is followed once a
status was shown. A manual Refresh that hears SND-API-011 re-reads once more at once, without the header (two status calls: the first carries the sequence, the second does not), exactly as the follower does, and is not a failed refresh (it doesn't count toward "not responding"). A services read that fails for any reason but the
missing route before P2 (SND-UI-003) leaves the banner as it was; a catalog that failed on connect is read again with
the next refresh. The views banner has live regions (stalled sentence, "Rebuilding views", "Views are up to date"), flag
then text. E-15's `invalidates` waits for P5.

**The palette (§8, `ViewModels/Palette/*`, `Views/Palette/CommandPalette*`, `Views/Palette/ShortcutsSheet*`).** ⌘K (Ctrl+K off macOS), a click on the ⌘K field,
or Enter or Space on it opens it with focus in its field. Sections: **Actions**, every catalog row not in Sindri,
ready first, then pending (shown with "arrives in <phase>", never run), then cli-only ("Copy: sindri …"; Enter copies,
"Copied" for 1.5 s, the palette stays open); U1 has no selected row, so Actions lists the whole catalog (Q3). **Go to**:
Home G H, Work G Q, Context G C, Agents G A, System G ., Settings ⌘, (G D is a Home filter, so the palette has no entry for it). **Sindri**: Rebuild views, Stop Sindri
(Enter goes to Health, where it lives; never sent from the palette, its confirm is U4: Q4) and Health. Every catalog row
appears once. Typing filters by a fuzzy match (the query's letters in order, spaces ignored) on labels and ids; ↑/↓
move between entries that do something, Enter runs one, Esc or a click on the scrim closes it, and focus returns to
what had it (the ⌘K field when that is gone). Each entry run is remembered in `paletteHistory`, newest last.
**Your work (#6088).** **Cards** the board holds are found by number, key or pasted link (a pull request's address, an issue of the board's repository, a tracker issue), and by three or more letters of the title; a number or a link puts them first. **Agents**: with nothing typed, the live sessions that are working or waiting on you, listed after the commands, the waiting ones first; typed words find any live one by name or repository. The sessions are read once each time the palette opens and the actions show without waiting. **Pull requests** and **issues** come from `GET /sindri/search?q=` (three letters or a digit): the open pull requests and the Linear issues Sindri already keeps, never a call to git, GitHub or Linear; GitHub issues are not stored, so they are found only through their board card. An issue of the board's repository typed as `#number`, `owner/name#number` or its link, that no card and no found pull request has, shows one row, "Add a card for owner/name#number": Enter puts its link in the board's add box, which reads the title from GitHub and adds the card (or brings back one that was put away). Nothing is created or asked of GitHub before Enter. While the agents are still read (a link does not wait for them), or a source failed, the row is not selected by itself. A screen reader hears an offered row that is not selected, and that Enter does nothing while no row is chosen. Another repository's number offers no card. Enter opens the review page or the issue sheet. A work row has a state dot, its title with its number or key at the right, and under it the board or repository and the state in words. Ctrl+Enter (or ⌘Enter) shows on the board the card that is, or holds, the row (only the cards of the board in view are looked through; of several, the one whose agent is starting or at work, else the one with a session; with none, several idle ones or no board read yet, a line says so until the selection moves). The typed letters are bold in a title; a pull request that a card holds says how its tests went, only while the board is on screen and its last read worked; of several cards, a failure is said first, then a run. A lone link pasted outside a field, terminal, web page, menu, layer or open question opens the card of the board in view that holds it (not over 2,048 characters; a tracker issue link only on linear.app). The keys stand in one line at the bottom. An issue with exactly the typed key stands above the pull requests. An answer to a text typed past is thrown away, and the highlighted row stays when results arrive. A source that could not be read keeps its own group, which says so, while the rest shows. With nothing typed the live sessions stand under "Agents at work"; an agent a card holds says the board and, at work while the board is on screen and its last read worked, the step. Under found rows, typed words offer **Add a card** on the board in view, in a group of its own at the end that Enter runs only after the arrows chose it. While the sessions are read and nothing else is found, a line says **Still looking through the agents**. With nothing found, the button **Add a card with this title** shows once the sessions have been read, or after 2 s; when the read is still running or failed, only the arrows or a click choose it. It adds it to the first column of the board in view (not offered when a source failed; a draft in that column's form stays). The palette waits 80 ms for the next key and calls off the search before it. A session caller of the route gets titles and state names inside the untrusted fence. Up to 8 of each kind. A text over 500 characters is not searched and offers no card. The empty line says so.
It opens, and each refilter shows, at the top with the first heading in view and the first entry that does something
selected; only ↑/↓ scroll the list to follow the selection (`FollowsSelection`; U1 finding F1). Enter on a ready
command (Rebuild views) follows `CommandPaletteViewModel.RunPolicy`, the one place that decision lives (U1 finding F2,
provisional until the owner decides): by default (`StayOpen`) the palette stays open and the entry shows §4.1's
lifecycle in place, a spinner beside its kept label and "Sending…" (disabled, a second Enter does nothing), then
"<label>: done" for 2 s, or Sindri's code as its status with the detail as served under it (an accepted entry's accessible
name is the outcome alone: "Rebuild views: done"). Esc closes the palette at any point and the command keeps running.
`CloseFirst` closes, then sends. **Who speaks a run.** The palette never mutes controls as a whole. When it runs an entry it
mutes that entry's control only, for that run (`CommandPaletteViewModel.Runs.cs`), and it announces the lifecycle of every
entry it ran, whatever the selection or the query became meanwhile: "Sending…" after 300 ms, then the outcome or the
refusal; the selected entry is announced with its position ("Rebuild views: done, 3 of 14"), another ran entry by its name
alone. Nothing is said in a send's first 300 ms and nothing when the outcome settles back to ready. Each run says an entry's status once
(the outcome arrives through several property changes, and moving the selection off the entry after "Sending…" does not
say "Sending…" again), and a run says its outcome even when it equals the last run's (a retry's same refusal, an
accepted retry inside the 2 s, a second Copy inside the 1.5 s): the palette's region rests on a neutral text with its gate
(`IsAnnouncing`) dark, then says it, flag before text. The mute ends when the palette has announced the run's outcome
(accepted or refused) or, for a copy, when "Copied" clears. **A closed palette.** When the palette closes while a send is
still in flight (Esc, or the `CloseFirst` policy), the control stays muted and the shell's command-outcome region
(`ShellView`'s `CommandOutcomeLive`, `ShellViewModel.CommandOutcome`, a `CommandOutcomeRegion` in `ViewModels/Palette`; always in the tree, zero-width and transparent,
flag then text, never "") speaks the rest of the run once: "Sending…" if it was not said yet, then the outcome or the
refusal. Only a control whose own view is on show (the Rebuild views control of the stalled banner while the banner
shows) is handed back at the close and speaks itself; the Rebuild views control has no view otherwise, so its outcome
would be spoken by nobody. The decision is made at the close: a view that appears or goes away mid-send is not
re-decided. A cancelled send returns the control to Idle, so the palette lets go of it. Known limit: a catalog
replaced mid-run (a reconnect) releases every run, so a send that was already in flight is spoken by no live region.
A send that did not start from the palette is never muted: its control speaks the outcome even while the palette is
open, and the palette says nothing about it. A ready row the app has no sender for (the catalog's `IssueChallenge`) is shown as "not in the app yet" and skipped by Enter. U2's actions are not among them: `CreateItem`
runs (ready; Enter closes the palette and opens the Create item form, whose own control sends it), and `CloseItem:done` /
`CloseItem:cancelled` read "on the item's sheet" and are skipped, because they send the version the sheet shows. Every action id in the catalog has its own
label, and an id without one shows a humanised form of itself, never the raw `X:y`.

**The `?` sheet.** `?` (not while typing in a field, nor over the palette) opens §8's keys plus each catalog row's own
`shortcut` (none yet); it takes focus, Tab cycles inside it, Esc closes it and returns focus. The sheet lists §8's
table; the keys U1 serves are ⌘K, `?`, ⌘, and F6 (the G-chords, J/K, O, A and the rest arrive with their views).

**Proof fixture (§18.2): `scripts/sindri-ui-fixture.sh`.** Everything goes through `scripts/sindri-prove.sh`, whose
guard runs first (a temp or proof `AW_SINDRI_HOME` only). `up` writes the live profile (a 5 s heartbeat, port 0),
approves it as the owner and starts `sindri --headless`; `stall` inserts one `service.ran` row with an unparseable
payload into `ledger.db` (`STALL_TYPE` overrides the type); `unstall` deletes it; `drift` changes the heartbeat's
cadence so the approval no longer matches; `down` stops it; `--large` is reserved for U2/U3. Test:
`bash scripts/tests/sindri-ui-fixture.test.sh` (the guard, usage, the stall SQL on a temp ledger, a stub SINDRI).

```bash
H=$(mktemp -d "${TMPDIR:-/tmp}/sindri-u1.XXXXXX"); export AW_SINDRI_HOME=$H SINDRI=<built sindri>
scripts/sindri-ui-fixture.sh up
AW_SINDRI_HOME=$H <published sindri-ui> &      # bash src/Sindri/Aw.Sindri.Ui.AotSmoke/run.sh <dir>
scripts/sindri-ui-fixture.sh stall             # the stalled banner and Rebuild views
scripts/sindri-ui-fixture.sh unstall           # then click Rebuild views
sqlite3 -readonly $H/ledger.db "select type, actor from events where type in ('command.handled','views.rebuilt') order by seq desc limit 2"
scripts/sindri-ui-fixture.sh down
```

**Context page data (U9).** After `up`: `scripts/sindri-ui-fixture.sh context up` writes the tabs repo `aw-split-panes` under `$H/ui-fixture-context`, adds it to the profile, approves the profile when it is not approved, imports `map-tabs.json` through the typed `import map <hash6>` and prints only the repo name (the app's `repo=`). A repeat `up` imports the map only when the store has no map or the file changed. `context draft` runs `context map build` and builds the next draft version after the current map (v2 on a fresh home; the imported versions stay in `context.db` through `down`, so the number depends on earlier runs). `context down` removes the repo and the profile entry, approves again if needed, and is safe to repeat. The verbs always edit `$H/profile/profile.yaml`; an exported `AW_SINDRI_PROFILE` is ignored.

**Tests.** Unit lane: `Palette/*` (the palette and the sheet), `Controls/ControlViewModelTests`, `Shell/FreshnessTests`
(the pill, the banners, the catalog on connect, the 250 ms re-read), `Api/*` (headers, token, ProblemDetails, and
`GoldenContractTests`, which deserializes every golden through `SindriUiJsonContext`). Integration lane:
`Views/CommandPaletteTests` (⌘K, the field's click, arrows, Enter, Esc returning focus, `?` never while typing; frames
`palette`, `palette-filtered`, `palette-top`, `palette-sending`, `palette-done`, `palette-refused`, `shortcuts`) and `Views/CatalogFramesTests` (frames `u1-banner-stalled`,
`u1-banner-rebuilding`, `u1-control-sending`, `u1-control-accepted`, `u1-health-controls`). The fake serves P1's and
P2's goldens (`tests/Aw.Sindri.Tests/Golden/Api/**`) and U1's spec-shaped ones (`tests/Aw.Sindri.Ui.Tests/Golden/SpecShaped/**`, to be replaced by P2's as they land).

**Real-app runs (the Linux proof).** A run of the real app on Linux uses its own Xvfb display (for example `:99`) and a
private AT-SPI bus with a private `XDG_RUNTIME_DIR`. It never inherits `DISPLAY`, never uses the owner's desktop (`:0`,
`:1`) and never touches `/run/user/<uid>/at-spi`. The proof tools under
`~/.agentic-workflow/jthorare-agentic-workflow/proof/sindri-ui-u1/raw/tools` enforce this: `session-up.sh` brings the
session up, `env.sh` refuses to load unless the session is private, and `privsession.py` is the private-bus helper.

## U2: queue, item detail, timeline, Create and Close item (UI spec §18 U2)

Built against the fake `ISindriApi` because API P3 isn't built: every P3 route is served from a **spec-shaped
fixture** under `tests/Aw.Sindri.Ui.Tests/Golden/SpecShaped/` (listed below), each to be replaced by P3's golden
(E-17). The real catalog keeps `CreateItem`, `CloseItem:done` and `CloseItem:cancelled` at `pending:P3`, so against
today's control plane the Create button and the sheet's Close controls draw disabled with "arrives in P3"; the tests
use `commands/catalog` (P1's catalog with those three rows `ready`).

**Routes (API P3).** `GET /sindri/queue` (`QueueView`: `groups[]` of `{group, items, empty}` in the API's order,
every group present, E-18; the view's `empty`; `asOf`), `GET /sindri/items/{id}` (`ItemView`: the summary fields plus
`version`, `createdBy`, `waitingOn`, `instance`, `createdAt`, `updatedAt`, `asOf`), `GET /sindri/items/{id}/timeline?after=`
(`entries[]` of `{sequence, time, type, actor, line}`, `next`), `POST /sindri/items` (`{title, repo?, body?, link?}` →
`{accepted: {commandId, sequence}, itemId}`), `POST /sindri/items/{id}/close` (`{reason, itemVersion}` →
`{commandId, sequence}`). Field names the API spec leaves open are the U2-API edits in the PR description. The client
takes `X-Sindri-After` from `ItemCreated.accepted.sequence` as from every accepted command.

**Codes.** `SND-ITEM-404` (the sheet shows its `detail` with Back), `SND-ITEM-409` (the sheet re-reads the item; the
pressed control shows the `detail` inline while the item still allows it, else the sheet's own line does, §9.1).
Tests key off the code and the golden's `detail`, never a copy of the sentence.

**What the app shows.**
- **Queue page** (the Work tab, `G Q`; `Views/Queue/QueuePage`): the API's groups as collapsible sections with counts; empty groups
  hidden, a filtered group shows its own sentence; the view's `empty` when every group
  is empty; skeleton rows on the first load only. Rows (`ItemRow`; Home uses `CompactItemRow`): id, title, repo, the state as a word, step, age,
  and the API's `primaryAction` as the catalog's control (pending rows draw disabled with their phase). A row sends
  nothing itself: Enter or a title click opens its sheet.
- **Home** (`HomePage`): Running and With you (With you first, at most five, then "Show all N in Queue", which opens
  the Work page filtered to running) and Queued (five, then "Show all N"), each with its group's own sentence when empty (E-18), in a
  compact row. Needs you stays "not served yet" until U3. The Queue tab carries the queue's count.
- **Item sheet** (`Views/Item/ItemSheet`, in the shell's sheet when the subject is `item/<ItemId>`): title, repo, the
  state as a word, version, age, created by, waiting on, instance; the item's `actions` ∩ the catalog as controls
  (kept across refreshes so their lifecycle survives); `CloseItem:*` send the version shown; the timeline paged by
  `next` with **Load more** (a refresh re-reads the pages loaded so far).
- **Create item** (`C`, the Queue page's button; `Views/Item/CreateItemDialog`): title, repo, body, sent by the
  catalog's `CreateItem` control; accepted shows "Create item: done" for 2 s, then the form closes. The new row comes
  from the stream's re-query, never from the answer. The form is a modal dialog: counted as an overlay (F6, Ctrl+K,
  Ctrl+, and `?` do nothing), Tab cycles in the card, focus returns to the opener (else the Create button) on Esc, Cancel
  and auto-close. The title field is "Title (required)"; Create stays enabled, and a blank submit shows "Title is
  required" under the field, speaks it once, focuses the title and sends nothing. No second create while the outcome shows.
- **Destructive confirm** (E-8, all controls): a destructive row's press asks "<label> <subject>?" with **Confirm**
  and **Keep** (focused; Esc keeps). Controls on a subject are named with it ("Close item ITM-…", §11.2).
- **Refresh:** `HealthViewModel.Follow` registers the queue and the open item; the follower re-reads them after the
  status and services on connect and on every event (U1's 250 ms debounce). No payload is folded.
- **Rounds (#2775):** the status is read first, alone: it carries the event's sequence, so the views have reached the
  event before any view is read. Then every followed view starts at once (`HealthViewModel.RefreshViews`). The round
  ends when its reads have ended, or after 1 s (`RoundWait`). A view still reading is not started a second time: it
  reads once more when its answer is in. The map card, the reviews list, the sandbox check, the setup list and the
  Linear changes read two at a time (`InTurn`) unless their page is the one shown. `SlowFollow` reads the setup list
  after a setup, repo, profile, MCP or recipe-registration event or a job that waits or resumes, while Settings is
  shown, or every 5 minutes; it reads the Linear changes once a minute, and with every event while Work shows the list.
- **Keys** (`ShellViewModel.Keys`): the `G` chord is rev 8's (`ShellViewModel.Chords`: 1 s on the injected clock, "G …" while it waits; its keys are listed under "Rev 8 contract"), `J`/`K` rows, `Enter` opens the selected row, `C` create; never while typing
  in a field or over a layer. Esc closes the create form, then a confirm, then the sheet.

**Spec-shaped fixtures (replace with P3 goldens of the same names).** `queue/{fixture,empty,stalled,large}`,
`items-id/{new,after-close,not-found}`, `items-id-timeline/{fixture,page-2}` (the fixture a full page of 100),
`items/created`, `items-id-close/{accepted,stale-version}`, `commands/catalog` (P1's catalog with CreateItem and
CloseItem:* `ready`). Marked extras, not P3's: `queue/extra-p4-waiting` (a needs-decision row), `queue/extra-p11-parked`,
`queue/extra-p11-running`, `items-id/extra-p4-needs-decision`. In P3 every `primaryAction` is null, `waitingOn` and
`instance` are null, and `owner` is null (README X61: multiplayer later; the records accept it, no owner UI).

**Owner decisions (2026-10-12).** Four queue groups (API §3.6); a parked item (a state only an old ledger could produce; the recipe engine is removed) showed in Waiting on you with a "parked"
badge from its `state`. The sheet shows `body` (scrubbed, plain text) and `link`. The sheet stays open after Close.
The destructive confirm reads "<label> <id>?" with Confirm and Keep. Actors (`createdBy`, the timeline's `actor`) are
opaque strings shown exactly as served; the app maps no fixed set (README X61), and assumes nothing about where an
agent session runs. Running rows' agent, place and budget arrive with P11 (open for U5/P11).

**§8's guards and filter.** While the pointer is over the Queue panel or Home's queue panels, only rows the page does
not show yet wait behind the "N new" pill (spoken through the shell's gated queue region); removals and in-place
updates show at once. Leaving, or the pill, shows the held rows. For 500 ms after a refresh moved the selection because
its row cleared, single keys do nothing. `Y` copies the selected row's primary-action CLI (through its control:
"Copied"); `/` opens the Queue page's filter (id, title, repo; "Nothing matches"), the last Esc layer after the sheet;
Home's panels ignore it. The top bar shows "G …" while the chord waits: a visual cue only, with no live region and
not a control element for a screen reader.

**Focus rings on rows, and the page beside the sheet (proof B2, B7, B8, N9).** A sheet beside the page never covers page
content (WCAG 2.2 2.4.11 Focus Not Obscured; owner decision 2026-10-15, UI spec §3.2 "Page beside the sheet"): the page
region is the window minus the sheet, and the page adapts to the narrower width. The shell sets `PageLayout.Tier` (an
inherited view-side class, no view-model logic) on the page region from its width: Wide (1120 px and up) shows every column;
Mid (1000 to 1120) drops step and since; Narrow (790 to 1000) drops repo too and Home stacks its two panels into one column;
Tight (under 790) keeps id (100), title (at least 160) and the primary action (170). The queue's header and its rows use the
same widths so columns line up. The default focus ring is an adorner, drawn above the sheet, so a row and the buttons in it
(`Border.item-row`, `Views/Queue/QueueStyles.axaml`) have no adorner (`FocusAdorner` null) and draw the same 2 px
PrimaryHover ring inside their own template on `:focus-visible`: the row on its own border, a button on its content
presenter. Focusing never changes layout (N9): a title's presenter always has a transparent 2 px border inside the button, which gives the size back with a -2 margin (B9), a
command control's padding gives up the pixel its border gains, and the selected row's padding gives up its 2 px bar.

**Selection is focus (U2 review run 1).** A refresh reconciles in place: groups by name (so a collapsed group stays
collapsed), rows by id and timeline rows by sequence are updated, and the bound lists (`ObservableCollection`, via
`Patch`) change only where they differ, so the focused control keeps focus. One selection is the focus: J / K select
the next or previous row of the page they are pressed on (Home: Running and With you, then Queued, as drawn; the
Queue page: its visible, expanded groups) and focus that row's frame; a row, or a control in it, that gets focus
selects it; Enter and Y act on the selected row only while it is on the page, and J / K / Enter / Y belong to the sheet
while focus is inside it. A filter change that hides the selection clears it silently; a refresh compares against the
unfiltered view, so a row hidden by the filter is not "cleared". When the selected row clears, the selection moves to
the row now at its place, "<id> cleared" is spoken once through the gated queue region, and focus goes there if the
old row had it. The sheet's subject is set by every deep link (before the connection too: the first re-read loads it),
and Esc from the sheet returns focus to the row that opened it, by id.

**Focus and speech, review runs 2 and 3.** Every selection call names its `QueueScope` (`Page`, the Queue page's visible,
expanded groups; `Home`, the two panels as drawn); there is no default, so a caller cannot pick the wrong page. A
selected row that a refresh leaves off the page it was selected on (served in a group Home does not draw, pushed past
Home's cap of five, or in a group the Queue page's filter hides) is treated as cleared from that page: the selection
passes to the row now at its place, "<id> cleared" is spoken once, and focus follows if the old row had it. "N new" and
"<id> cleared" in one refresh are one sentence, spoken once. Pressing the "N new" pill hides it and moves focus once, onto
the first row it showed (the window's keep-focus fallback waits while a row request is pending). Esc from the sheet
returns focus to the opener row by id, else the edge tab that opened it, else the row the selection moved to, else the
page region. Load more is keyed to the item it was sent for (a page in flight for an item the sheet left blocks nothing
on the next); a page that fails is spoken once and the rows stay, and a page that lands for another item, or after a
refresh moved the cursor, is dropped. A Close that meets a 409 does not return until a read has settled the conflict
(the sheet speaks it when the item no longer allows the action, the control when it still does), so it is spoken once.

**The event stream (P5).** API P5 replaces `/events`' body with `PublicEvent`; the follower switches its event record
when P5 merges. U2 doesn't touch the stream: it only re-reads views on each event.

**Proof recipe (once P3 is on main).** Under `scripts/sindri-prove.sh`'s guard:

```bash
H=$(mktemp -d "${TMPDIR:-/tmp}/sindri-u2.XXXXXX"); export AW_SINDRI_HOME=$H SINDRI=<published sindri>
scripts/sindri-ui-fixture.sh up && scripts/sindri-ui-fixture.sh items      # items --large for the fold test
AW_SINDRI_HOME=$H <published sindri-ui> &                                  # bash src/Sindri/Aw.Sindri.Ui.AotSmoke/run.sh <dir>
scripts/sindri-prove.sh human item add "Proof: appears live"               # the row appears within 1 s, no click
scripts/sindri-ui-fixture.sh close <id>                                    # then Close in the app's sheet: SND-ITEM-409
scripts/sindri-prove.sh curl GET /sindri/queue | jq -r '.groups[] | "\(.group) \(.items|length)"'
scripts/sindri-ui-fixture.sh down
```

**Tests.** Unit lane: `Queue/QueueViewModelTests`, `Item/ItemSheetViewModelTests`, `Item/CreateItemViewModelTests`,
`Shell/ShellItemsTests` (a new item appears on the next event without a click; the item link; the keys), the confirm
facts in `Controls/ControlViewModelTests`, and the P3 facts in `SindriApiContract` (fake and client). Integration lane:
`Views/QueueFramesTests` (frames `u2-queue-populated`, `u2-queue-empty`, `u2-queue-loading`, `u2-home-panels`,
`u2-item-sheet`, `u2-item-timeline`, `u2-item-404`, `u2-item-409`, `u2-create`, `u2-close-confirm`).

## Rev 8 contract (UI spec rev 8, screens spec §3; PR #215)

The rev-8 contract unit gives the shell its screens' skeleton; the pages fill in with
U3'.

- **Navigation.** The top bar has six tabs, in order: Home, Projects, Work, Context, Agents, System. Settings is
  not a tab (⌘, opens it). `PageId` names the ten pages (Jobs is reached by G J, the palette and System's link; Workflows (PR 17: list, a workflow's runs, a run's detail) is a tab, third after Home and Projects (key W), and G W and the palette open it too; Projects shows only its heading until its content lands); a page with no screen yet shows a placeholder that says what it
  waits for. The last page is remembered in the preferences.
- **Chords.** `G`, then a page's key within `ShellViewModel.ChordWait` (1 s): `H` or `N` Home, `D` Home filtered to
  decisions (`HomeFilter.Decisions`), `P` Projects (link `sindri://projects`), `Q` Work, `C` Context, `A` Agents, `.` or `S` System.
  They carry no modifier, so they are the same on every platform. The wait is a delay on the shell's clock (no timer
  thread), and a generation says which chord a finished wait belongs to. A chord is gated like the other navigation
  (`IsNavigationEnabled` and `IsChromeVisible`, in `PressKey`), never fires while a text field has focus or an overlay
  is open, and any other unmodified key (Esc included) cancels a waiting chord. Any navigation but G D clears the Home
  filter. The top bar shows `G …` while one waits, in a keycap inside the bar over the ⌘K field's right end (drawn in the bar, not below it, where the page region would paint over it).
- **Deep links.** `node/<key>`, `session/<id>`
  and `system/<dependency>` go to Context, Agents and System; `item/`, `decision/`, `service/` and
  `job/` open their sheet over the page shown; `needs-you/<row>` (the row's item, decision, service or job) opens that row's sheet;
  `workflow-run/<run id>` opens that run's page on Workflows (a workflow's note and failed-run rows open it; a question row opens its run too, which shows the whole question with one button per choice, and the inbox card has the same button);
  `card/<board id>/<card id>` opens the board on that card and gives its terminal the keys (a waiting banner's click; a removed card or an archived board shows "That card is no longer on a board.");
  `home/needs-you` is Home. A link given to the first launch is followed once the window shows. `ShellViewModel.Navigate` routes them and the
  sheet and its subject live in `ShellViewModel.Sheet.cs`.

## Lane anchors (U3', U8, U9 and U11a)

Two lanes add to the same files, so each hotspot carries one marker per lane, `LANE ANCHOR U3'` and `LANE ANCHOR U8`
(a comment: `//` in C#, `<!-- -->` in XAML), adjacent: U3' first, U8 second. **One insertion rule:** U3' adds its lines
immediately above its own marker and U8 adds its lines immediately below its own, so the pair stays together and neither
lane inserts between the markers; every marker's text says so. Two merges then touch different lines. The sheet's switch and `SheetContent` keep only U3', U9 and U11a: the U8 and U10 markers went with the Workflow and Recipe kinds when those pages were removed (#2258). The files:
`Api/ISindriApi.cs`, `Api/SindriApiClient.cs` (a lane's routes go in a routes
class of its own), `Api/SindriUiJsonContext.cs`, `ViewModels/Shell/ShellViewModel.cs` and
`.Sheet.cs` (the markers sit inside the `IsSheetPlaceholderShown` switch), `Views/Shell/ShellView.axaml` (inside `SheetContent`, the content of the one sheet layer, chosen by the
sheet's link kind), and in `tests/Aw.Sindri.Ui.Testing`: `FakeSindriHandler.cs` (inside
`Route()`'s switch) and `SindriApiContract.cs`. This page has its own marker at the end of "Tests". A lane's new shell state goes in its
own `ShellViewModel.<Slice>.cs` partial (the file cap is 300 lines), and a lane's new window behavior goes in a
`ShellView.<Slice>.cs` partial (`ShellView.axaml.cs` is near the cap). The sheet keeps the **kind** of the link that opened it
(`SheetLink`: kind and subject; `SheetSubject` is derived), so `item/X` and `node/X` are two sheets and the edge tab
reopens the right one. The sheet's content is chosen by that kind: `ShellViewModel.IsSheetPlaceholderShown` is `SheetLink?.Kind switch { …, _ => true }`, and `SheetBody` ("not served yet") binds its `IsVisible` to it. Each lane claims its kinds with one `DeepLinkKind.X or … => false` arm at its own marker inside that switch (U3' above its marker), then adds its content inside `SheetContent`. The kinds follow screens spec §8, and each marker's text lists them as `(kinds: …)`, which a test parses: **U3'** claims `NeedsYou` and `Decision`. `Item` is U2's item sheet (#197): its arm, `DeepLinkKind.Item => false`, is written above both markers. `HomeNeedsYou` is a page link, not a sheet. **U9** has a marker of its own, below U3''s: it claims `Node` (`(kinds: Node)`, a test parses it) for the Context page's node card; the arm itself is written by U9b, and until then `Node` still shows the placeholder. **U11a** has a fifth marker, below U9's (`(kinds: Session)`, a test parses it); its arm is written with the session sheet, and its XAML marker sits after U9's. `System`, `Service` and `Job` are claimed later, at this switch, by the phase that renders them (screens spec §8). The sheet's accessible name carries the kind's noun (`SheetName`: "Node X", "Session X", "System X", "Service X") and the edge tab's follows it; an item, decision, job or needs-you row keeps its bare id, which names itself. The rev-8 links (`node/`, `session/`, `system/`) go to their page and open the
sheet on their subject. The desk-complete and nonce sends are **not declared** on `ISindriApi`: their shapes come with
API P11 (Q-API-7/8), and declaring them now would guess.

## How it finds the control plane

Every call carries this start's human token (`IHumanTokenSource`, read at each call; see the caller headers
above). A call Sindri refuses with 403 `SND-AUTH-001` (a missing or stale token) is retried exactly once with the token
read again from `auth/human.token`, since a restarted control plane has minted a new one; there is never a third call.
A follower call (ping, status, the stream) refused after that retry (or any other 403 with Sindri's ProblemDetails) is the **unreadable** banner with
Sindri's code and `detail` as they are ("SND-AUTH-001: A human caller needs this start's token in X-Sindri-Token (fix:
restart the app or rerun the command)"), never the token. The app keeps looking every 2 s and recovers on its own once
the token is good. A ping refused while following ends the follow, so the window names the refusal within one ping
beat (10 s). A refused Refresh click counts only as a failed refresh; the next ping beat shows the refusal.

1. The endpoint-record port (`IEndpointRecordSource`) reads `control.json`. The desktop adapter reads it from
   `AW_SINDRI_HOME`, else `$AW_STATE_DIR/sindri-app`, else `~/.agentic-workflow/sindri-app`, the same place the control
   plane writes it. No record means "Not running". A record whose URL isn't on this machine (loopback: 127.0.0.0/8, ::1
   or localhost) reads as Not running with "The endpoint record can't be read: … isn't on this machine" and the record's path; the app never calls that address.
2. `GET /sindri/ping` must answer the record's pid **and** epoch; otherwise the record is stale and reads as "Not running".
3. `GET /sindri/status` fills the window. A lower epoch than the last one means a new ledger, so the stream cursor
   starts over. Each `/sindri/events` event (server-sent events, resumed from the last
   sequence seen) triggers one status refresh; a burst of events triggers one. When the stream ends (the control
   plane stopped or was killed), a status refresh fails, or `control.json` changes (checked every 2 s; a stopping
   control plane can hold its stream open), the app looks again, every 2 s while nothing answers. A record the
   platform can't read, or one with a relative `url`, reads as "can't be read" with the reason, and the app keeps trying. The port
says why in its own terms, as a value and not an exception (`IEndpointRecordSource.Read` returns an `EndpointRecordRead`: the bytes, none, or an `EndpointRecordFailure`: `NoPermission`, `NotAFile`
or `Unreadable`; `EndpointRecordSourceContract` binds the desktop adapter to a real directory and a mode-000 file), since
.NET on macOS and Linux throws the same `UnauthorizedAccessException` for both; the desktop adapter checks for a
directory at the path first. The reason is the app's own words ("this user has no permission to read it", "it isn't a
file (something else, such as a directory, is in its place)", or "the platform couldn't read it"), never the platform's
message, which names the full path; the path shows shortened (`~/…`) on its own line, as every path in the window does.
4. While it follows, the app pings every 10 s (S1's stream sends no keep-alive, and a control plane with nothing
   scheduled sends no events). A ping answered with the followed pid and epoch keeps the views fresh; failed pings, or
   another process's answer, for 30 s read as stale.

## What the Health page shows

| Part | From the status record | Words |
|---|---|---|
| State pill | `running` | `Running`, `Not running` (with the reason and `sindri` as the fix), `Connecting…` |
| Lease | `pid`, `epoch` | `pid 4242 · epoch 7`, and the API's `127.0.0.1:<port>` |
| Profile | `profile.live`, `problem`, `source`, `modelPick`, `labelPick`, `surfacePick` | the live hash and file, or `unreadable` with the problem; the three picks (`off` when unset). Status sends no approval fields since #2258, so the app shows no profile fix |
| Services | `services[]` | `heartbeat · every 5s · last run 12:00:05Z` (`not run yet`) |
| Last event | the newest stream event | `service.heartbeat · 12:00:05Z · #42` |
| Code index (CI-10b) | `GET /sindri/code-index/status` (`repos[]`: `state`, `commit`, `builtAt`, `layers[]`) | One wrapped line per repo, read on connect and after each event: `repo @ abcdef0, 3 min old, structure ok · graph ok · embeddings pending 31%` (its accessible name starts "Code index: "), and a word at the heading: `needs a look` when the server flags any repo (`health[].needsLook`, doctor's rule; the app keeps no list of state words, #3430), else `building` while a build runs, else `build queued` while one is queued, else `ok`. The Context index card reads `sources[].needsLook` from `GET /sindri/index/status` the same way. The server counts each flagged source in `health` too (#4010): the source is one `health.problems[]` row with its code ("SND-CONTEXT-071 linear: Linear refused the key (401), retrying") and the word turns `degraded`, so the pill and the System headline say Degraded with the amber mark, the banner shows that one problem line, and the page never pairs a needs-a-look card with Healthy. By state: `missing` "no index yet" (paused, or off the default branch with no default-branch ref to build from: no build is coming), `damaged` "damaged, rebuilding on the next check", `stale` "(behind main)", `building`, `queued` "build queued" (no index yet, the head on the default branch or a default-branch tip to build from, and `code-index-main-move` not paused, so the build starts within about a minute; #3342, #3399, #3181; the heading reads `build queued` unless another repo needs a look or is building: a look wins over `building`, and `building` wins over `build queued`), `waiting` "waiting to retry"; while `code-index-main-move` is paused the server sets `health[].paused` (no index, behind main or in backoff; `queued` and `waiting` arrive as `missing` or `stale`) and the line ends "paused" (e.g. "no index yet · paused"), and the card's foot shows once, for every repo, "Index builds are paused for every repo:" with the doctor row's fix, `sindri services resume code-index-main-move`, under it (mono, selectable, no wrapping; #3561, #3576); the repo lines have Space.XS between them (#3577); a state the app doesn't know shows as served. A layer reads `ok`, `off`, `pending N%` (from "N of M embedded") or `unavailable (SND-CODEIDX-…)`; clones and deps show only when they need a look. A failed read says "The code index can't be read just now." |
| Sandbox (SB-6) | `GET /sindri/sandbox/status` (`checkedAt`, `ready`, `blockers[]`, `mechanism`, `groups`, `limits`, `learn[]`) | One row, `Sandbox: ready`, `Sandbox: <the first blocker's sentence>`, `Sandbox: learning, network open for <repo>, ends in <days> days` (a warning), `Sandbox: not checked yet` (`checkedAt` null) or, with Sindri down, a dimmed `Sandbox: unknown`. Read on connect and after each event; the route never probes, Check again does. States in `Golden/Sandbox/states.json` `healthRow` |
| Self-heal drafts (#5152) | `selfHeal` (`count`, `newestAt`, `folder`, `unreadable`); absent while there is no draft | One selectable line in a box of its own under the problem lines: `Self-heal couldn't fix 2 problems and wrote a draft of each · newest 2026-01-02 03:04 · <folder>` (local time; `1 problem and wrote a draft` for one), or `Sindri can't read the self-heal drafts folder · <folder>` when `unreadable`. No box while the field is absent, and none while the cards give way to a state box. A draft written while the app is open shows one toast, `Self-heal couldn't fix Sindri and wrote a draft. The System page shows where.` It waits behind a toast that has Undo and goes after every other waiting toast, so it never takes an Undo away; two waiting ones show as one. When an Undo fails, its `Couldn't undo` toast shows before the waiting plain toasts and the notice, and the notice waits for its full 10 s. Only a todo pick's toast goes before it, and shows even while the Undo runs, when it can still be undone: Sindri takes a pick's Undo for 10 s after the pick, so that toast can't wait. Behind another pick it does wait, and its countdown runs on: it shows with the seconds that are left. With less than 1 s left it shows for 10 s without Undo, after the picks that can still be undone and before every other toast (#5435). The app keeps the latest `newestAt` it has seen, starting at the time the app opened, and shows the toast when a status carries a later one (`HealthViewModel.SelfHeal.cs`). So a draft from before the app opened shows the line and no toast. The same draft read on every refresh shows one toast. A draft written while Sindri was down and the app was open shows its toast on the first status after Sindri is back |

**The Context map card (F1P-c, code index spec 6.4).** Up front under the actions, above Details: the section title `Context map`, the state as a glyph and a word at its right, and Sindri's sentences under it. It reads `GET /sindri/context/map/publish` (`ISindriApi.MapPublish`) with the other followed views, on connect and after every event, and shows nothing while the read is refused (no map yet, `SND-CONTEXT-030`).

| State id | Word | Glyph |
|---|---|---|
| `held` | `Held for the code index` | ⌛ |
| `overdue` | `Overdue` | ◇ |
| `published` | `Published` | ✓ |
| `published-without-waiting` | `Published without waiting` | ✓ |
| `published-stale` | `Published, code answers stale` | ◇ |
| `published-by-hand` | `Published by hand` | ✓ |

A state this build does not know shows the word Sindri sent. The sentences are Sindri's, shown as served ("Code answers are from abcdef0 (older than map v14, which is for 1234567)."; at most two repos, then "and N more"; a session would see only its own repos, but the app is the human). The card never changes the overall pill.

State is always a word, never colour alone; each status text carries an `AutomationProperties.Name`. The look follows
`docs/sindri/DESIGN.md`: the near-black canvas, charcoal cards with hairline borders, Inter, and the lavender accent only
on the brand mark and the state pill.

## Launching

Bare `sindri` opens the app after it starts (or finds) the control plane: the `sindri-ui` binary next to `sindri`, or
the one `AW_SINDRI_UI` names, started detached (`exec nohup`, no pipes to the terminal). The summary's `ui` line says
what happened: `opened (sindri-ui, pid N)`, or `not found at <path>` with the fix. `sindri --headless` opens nothing and
prints no `ui` line. A relative `AW_SINDRI_UI` is resolved against the working directory before it is checked, and a file
without an execute bit reads `not executable at <path>` with the fix. Opening the app never changes `sindri`'s exit
code. A second `sindri-ui` hands over to the running one (`focus`) and exits, so a bare `sindri` while the app runs brings its window forward.

**`sindri` goes framework-dependent; `sindri-ui` stays NativeAOT** (csharp.md "AOT scope", README X54, engine spec
rev 8). The Temporal .NET SDK can't be trimmed, so the Sindri host publishes framework-dependent once its Temporal
adapter lands (the host project still sets `PublishAot` until then, and `src/Sindri/aot-smoke/run.sh` still runs).
Either way `sindri` is the binary in a publish directory (framework-dependent: an apphost beside its assemblies), and
`AppContext.BaseDirectory`, where the launcher looks for `sindri-ui`, is that directory. Copy the NativeAOT `sindri-ui` there together with its native libraries (`libSkiaSharp`, `libHarfBuzzSharp`,
`libAvaloniaNative`; without them it exits 2 with `SND-UI-004: TypeInitializationException`):
`bash src/Sindri/Aw.Sindri.Ui.AotSmoke/run.sh <dir>` copies all of them. Or point
`AW_SINDRI_UI` at it; under `dotnet run` the base directory is the host's build output, so set `AW_SINDRI_UI`. The app
depends on nothing else about how `sindri` is built: it talks to the control plane only through the HTTP API and two files under its home, `control.json` and
`auth/human.token`.

**One command: `sindri`** (the wrapper `scripts/install-cs.sh --link` writes). `install-cs.sh` builds exactly that layout:
when the source changed (a content hash of the files the host build reads, committed or not, with the pinned SDK and
the platform), it publishes `sindri` framework-dependent and `sindri-ui` NativeAOT (through
`Aw.Sindri.Ui.AotSmoke/run.sh <dir>`) with the other binaries (`judge`, `aw-packets`, `bugfix-state`, `ui-evidence`,
`aw-readiness`) into `$AW_STATE_DIR/bin/cs/<stamp>/`, keeping the build before it. The `sindri` wrapper `exec`s the real
`sindri` with its arguments and `AW_SINDRI_JUDGE=<current>/judge` and `AW_PACKETS_BIN=<current>/aw-packets` (unless the
caller set them), so bare `sindri` starts the control plane and opens the app. `install-cs.sh` also installs the pinned
SDK into `~/.dotnet` and fetches the pinned `temporal` when either is missing. A control plane already running from an
earlier build keeps running it (bare `sindri` finds it); the installer says so and `sindri stop` then `sindri` moves to
the new build.

**`opened` is only "started".** `sindri` starts `sindri-ui` detached with its output to `/dev/null` and reports
`opened (sindri-ui, pid N)` as soon as the process starts, so the line can still claim success when that `sindri-ui`
then exits 1 (a running app that doesn't answer) or 2 (a failed start-up), and N is the launched process, not the
running app's. The UI package can't fix this: the line is `Aw.Sindri.Host`'s `UiLauncher`. Run `sindri-ui` directly to
see its exit code and standard error.

**A declared edge with a cycle exception (owner decision, 2026-10-12).** Starting `sindri-ui` from `sindri` is the
`Sindri -> SindriUi` cli edge in `deps.yaml`. It closes a cycle with the `SindriUi -> Sindri` http edge, so it carries a
`DEPS-CYCLE-001` exception that names that edge: the launch only spawns a separate process, shares no code or data,
and Sindri's HTTP API (with `control.json` and `auth/human.token`) stays the app's only contract. The edge is `status: planned` only because check-deps doesn't
scan C# for cli edges (a current edge its scan can't find fails `DEPS-STALE-001`).

### Drivable for desktop evidence

`Composition.Compose` ends with `.UseAwUiDriver(args)` (Aw.UiDriver.Avalonia, docs/csharp/ui-driver.md). It does nothing unless the run sets `AW_UI_DRIVER=1` or passes
`--ui-driver`, so a normal launch opens no port and writes no file. Desktop UI evidence (docs/csharp/evidence.md "Desktop evidence") starts the published `sindri-ui`
that way on the seeded fixture home and drives it through its tabs and rows with `aw-ui-driver`, taking each screen's picture with the driver's `screenshot` verb.
The driver clicks through automation peers, so a control the evidence must press needs an `AutomationProperties.Name` (the tabs and rows already have one).

## Errors

The app shows the first three as words in the window, never a dialog or a crash. A call Sindri refuses (a 403 with
its ProblemDetails, such as `SND-AUTH-001`, after the one retry) keeps Sindri's own code: the unreadable banner shows
that code and its detail as they are (API spec §3.6).

| Code | When |
|---|---|
| `SND-UI-001` | No usable endpoint record, or it names a process that isn't the one answering |
| `SND-UI-002` | Nothing answered at the recorded endpoint, or not within 2 s |
| `SND-UI-003` | The API answered, but not with the record this build reads (an error status other than a 403 with Sindri's ProblemDetails, or another body). The banner says it in words ("SND-UI-003: /sindri/status answered with something this build can't read", or "… answered 500"); a body's parser detail (record, JSON path, byte position) goes only to the log, as a `SND-UI-003` warning |
| `SND-UI-004` | The app's start-up, its following of the control plane, the launch before it (claiming the single instance, handing over) or ending the instance and the motion poll after it threw: logged (code and exception type). The desktop app exits 2 and shows nothing in a window: there may be none. An app with one view (a phone) stays open and shows the code (`StartFailedView`) |

## Tests

| Lane | What |
|---|---|
| unit | The view models (the shell, Health, and Settings against the in-memory preferences and a fake OS setting) against the in-memory API, endpoint record and human token; the `ISindriApi` contract for the fake and for the real client over a canned handler that writes Sindri's wire format by hand; Sindri's API goldens (UI spec E-17: `tests/Aw.Sindri.Tests/Golden/Api/{status,ping,events}`, linked into the test output and read through `GoldenFiles`) deserialized through the app's JSON context, the handler's hand-written bodies held to their shape, and the SND-AUTH-001 refusal goldens served verbatim (one retry, then their code and detail; `Api/GoldenContractTests`); the control.json path; the theme (tokens, contrast, Fluent values, no hex outside `Theme/`); the port contracts over their fakes; preferences, deep links, labels |
| integration | The shell window under Avalonia's headless platform (headless drawing, no Skia: building and laying out a window costs the lane's time, and `Aw.Sindri.Ui.Tests` runs with `TieredPGO` and the background GC off for the same reason; a test that reads pixels lives in `Aw.Sindri.Ui.Rendering.Tests`, which draws with Skia: the focus ring as drawn, the tray marks, the sheet Tab walk, and `RealFontTextFitTests`, the real-font canaries: headless drawing measures every glyph at the font size with Avalonia's stub shaper, knowing neither Inter nor the embedded mono face, so the text-fit assertions in `Aw.Sindri.Ui.Tests` (wrap, trimmed, clipped, baseline) check the layout's logic, not the app's fonts; the canaries repeat one assertion of each kind at 900 px and text scale 1.3 with the real fonts), one key frame per pre-API state plus Health, the sheet, its edge tab and its covering form, saved as `frames/shell-*.png` under the test output when `AW_UI_FRAMES=1` turns Skia on for the run (the project's default draws nothing, so `CaptureRenderedFrame` returns null and no PNG is written) (`artifacts/bin/Aw.Sindri.Ui.Tests/debug/frames/`); F6 (and ⌘⌥←/→ on macOS), Esc and ⌘,; the remembered bounds; Settings (frames `settings-motion-off`, `-on`, `settings-system-reduces-motion`, `settings-text-120`); `Motion.Apply` over a token dictionary; the theme as the app resolves it (palette, overrides, the embedded mono font, the text scale); the head's adapters against temp directories (the endpoint-record, human-token, preferences, single-instance and tray contracts, owner-only modes, a crashed instance's socket, the listener's checks), the OS motion readers read-only (GNOME over a stand-in gsettings, macOS against `defaults read com.apple.universalaccess reduceMotion`), and `AppLifetime` on a headless window |

`Avalonia.Headless.XUnit` 12.1.3 is compiled against xUnit v3 3.2.2 and fails discovery under the repo's xUnit v3 4.0.1
(`MissingMethodException` in `TestIntrospectionHelper.GetTestCaseDetails`). The view tests are plain xUnit v3 facts that
dispatch onto `HeadlessUnitTestSession.GetOrStartForAssembly(...)`, with the app builder in `[assembly:
AvaloniaTestApplication]`. Revisit when an `Avalonia.Headless.XUnit` built against xUnit v3 4 is 14 days old.

```bash
dotnet test --project tests/Aw.Sindri.Ui.Tests --filter-trait "Lane=unit"
dotnet test --project tests/Aw.Sindri.Ui.Tests --filter-trait "Lane=integration"
bash src/Sindri/Aw.Sindri.Ui.AotSmoke/run.sh [<dir>]   # NativeAOT sindri-ui on a copy (CI's AOT step); copies it to <dir> when given
```

## U3': Needs you, decisions and requests (UI spec rev 7 §18 U3, screens spec §8)

What needs the human, drawn from API P4's routes (`GET /sindri/needs-you`, `/decisions`, `/requests`, `POST /sindri/decisions/{id}`
and `/sindri/requests`). The app holds no logic of its own beyond the presentation rules listed below (the "Client presentation rules" bullet, with the live-region sentences): every row, label, option, refusal and "cleared" line is as the API served it,
and the tests read their expected values from the recorded goldens under `tests/Aw.Sindri.Tests/Golden/Api/`.

- **Needs you (Home).** Rows in the API's order, at most five (`NeedsYouViewModel.Cap`, four at large text), then "all N →" expands them in
  place. A row has one state chip (`StateChipView`), the served title, reason, repo and age, and its controls: the primary action first, then
  the rest. A control is ready, pending (the catalog's phase tag) or CLI-only, from `GET /sindri/commands` (the catalog; its `ui` word is read once, by `CatalogReadiness`, and a word this build does not know is CLI-only); a protected action
  shows the served CLI with Copy instead of running. New rows while the pointer is over the panel are held behind "N new" until you leave it.
  The summary line, `stalled` and `rebuilding` banners and the empty sentence are the served ones.
- **Order (issue 5814).** The API serves `pulse` rows first. Then come the open questions, newest first, the other `colour` rows, the failed
  runs, and the `calm` rows. Failed runs are grouped by workflow: the workflow that failed last comes first, its newest run first. Home heads
  each group with the workflow and its count, under the line that starts the group, and the Needs-you page groups them under "<workflow> · failed runs".
- **Notices (Home).** A workflow's plain notes are not rows of Needs you and are not in its count, the tray or the badge. They sit in their own
  panel under it (`NoticesViewModel`), newest first, five shown until "all N →". Each names its workflow under the title and has Dismiss. "Clear all N" says how many there are and clears
  every one of them, drawn or not, in one request (`POST /sindri/needs-you/notices/clear`); a note that arrives meanwhile stays. A clear that fails
  says why in the panel, and the notes that were not cleared stay listed.
- **Decide.** The decision sheet shows the served question, one button per option (the recommended one is the option the decision serves as
  `recommended`, and the one `A` runs), the note (with a caption saying it is sent with the choice) and what Decide answered. One
  `DecisionSender` serves the decision sheet and the item sheet: a decision is sent once and never retried by the app; the decision and its
  label are taken at the press; only an accepted Decide marks it sent; a refusal or a lost answer leaves it pressable. A refusal (decided
  elsewhere, voided: SND-ITEM-409; SND-DEC-404) shows inline as served and re-reads the rows. **Focus is never lost on a press**: the options
  are one list, replaced only when an option differs, so a re-read keeps the button the user tabbed to; an accepted decision disables the
  options and `DecisionSheet.RestoreFocus` moves focus to the sheet heading (the ring follows the way the press was made). An accepted outcome shows for 2 s. A row that clears under an
  open sheet disables the form and shows the cleared line from `GET /decisions?pending=false`, else "<id> cleared". A needs-you link whose row is a decision (the tray, a deep link) is canonicalized to `decision/<id>` in `Navigate`, so it opens the same sheet as a click.
- **One read.** Needs you is one `GET /needs-you` per refresh: a decision row carries its decision. The desktop sends the last ETag as `If-None-Match`; on a 304 the rows stay and only their ages move. The phone reads without it: it waits for the list's cursor, which a 304 does not move.
- **Requests.** The item sheet lists the item's pending decisions (option buttons) and the requests filed against it, or the served
  empty sentence. Filing a request from the UI is not built; the fixture's `request` verb files one as a session.
- **Failure and profile rows** open the sheets built by `FailureDetails` and `ProfileDetails` (static builders, computed when the row or its age changes): the served reason sentence (`reason`, as "Why" and "Changed"; the served `label` is the row's secondary line) and CLI, no action the app may
  not take. A profile row with a null subject keys on its own id.
- **The pulse and Mark all read.** A new pulse-urgency row tints its row and pulses the header once; a row is seen after 1 s on screen and
  focused (`HomePage` reports focus in a row to `Seen.Watch`; the tracker's timers hop to the UI thread before anything bound changes), and a row under the pointer
  holds new rows (`NeedsYou.PointerOver`). The pulse moves the row's background between `Brush.AttentionSoft` and `Brush.Surface1`, never its opacity (text
  contrast, WCAG 1.4.3); a failure keeps a steady attention tint, a calm row a subtle `Brush.Surface2` one; a stale row has a muted background; a row that
  arrives after the first list slides in over 180 ms (never under reduced motion). Mark all read (`Shift+A`) takes the word "new" off the rows on screen and offers Undo for 5 min (it waits while the
  Undo button has focus or the pointer): the panel header shows "N marked read · Undo" (the button is named "Undo mark all read", a plain
  tab stop; a polite live region, `NeedsYouSeenLive`, speaks the line once when it is offered; focus on Undo moves on when the offer goes).
  The button shows only while a row on screen says "new", and N counts the words that go. Failed runs and other colour rows never say "new": a list of only those has no button.
  No row leaves the list, and nothing is sent to Sindri. The words say "read" because "seen" is what takes a failed run off Home: `POST /sindri/workflow-runs/{run}/seen`, sent when its run page opens (#6591).
  The word "new" shows on any unseen pulse row, with motion or without (reduced motion replaces the pulse with a steady tint and an outline, and the word stays); Settings'
  switch reaches the rows through `ShellViewModel.ApplyAppearance` like the text scale.
- **A refresh never moves focus.** The Needs-you list holds one `ObservableCollection` that every re-read patches
  in place (`Patch.To`, as U2's queue): a row that stays keeps its view model, so the control with focus is not rebuilt; a row's buttons
  are rebuilt only when the served actions differ. A row that
  clears hands the selection to the next row, and focus follows only when it was in the cleared row or is lost: a refresh never takes focus from the
  search field, the top bar or Mark all read. There is one selection on Home: choosing a queue row (click, focus, `J`/`K`) clears the Needs-you
  selection, and the open-sheet marker (`SheetRowId`) goes when another sheet replaces the row's.
- **What the Needs-you live region says** (`NeedsYouLive`, one polite region; the flag goes off, the text to its resting word, the flag on, then the
  sentence, so a repeat is spoken again): "N now need you" for each rise in the count (a second rise to the same N speaks again; rows that were
  there before a reconnect do not; the first list at startup does, since its rows are new to the user), "<id> cleared" when the selected row leaves. Row names say the urgency, the chip, the title and the id ("needs you now, PARKED,
  Retry storm, ITM-01JC8, new"), controls and options say which row they act on ("Accept DEC-…").
- **Client presentation rules** (the only decisions the app makes; everything else is as served): `G D` shows the rows whose served subject kind is
  `decision` (the summary and the badge still count them all, and the seen state is kept against the whole feed);
  a row the API serves without a `chip` gets the word for its kind (`NeedsYouMapper.Derived`, a fallback tied to U3'-API-9); the strip's park lookup keys
  on the served kind `park`, never on a chip word.
- **Dock badge and tray.** The count of rows that need you goes to the badge through `IDockBadge`: `MacDockBadge` (NSDockTile),
  `WindowsDockBadge` (ITaskbarList3 overlay on the main window), `NullDockBadge` elsewhere. The tray menu lists at most five rows, then Open,
  the disabled Running line and Quit; picking a row only raises `RowRequested`, which opens that row's sheet. The Desktop head composes
  the adapters (`Composition.DockBadge`); it holds no views or view models (ARCH-UI-001).
- **Keys** (Home is shown and focus is not in the sheet; `Esc` is never held back, the other keys wait 500 ms after a refresh moved the selection on its own): `J`/`K` next and previous row, `A` primary action when the app may, `X` the option that turns a decision
  down, `Y` copy the row's command, `Enter` opens the sheet (again: moves into it; so does `Tab` from the row's last stop), `Esc` closes it and returns to the row (to the strip row when `Answer` opened it from there).
- **The item sheet's decisions.** Its option buttons follow the catalog's Decide readiness, read again when the catalog arrives or changes: a pending or cli-only Decide leaves them disabled with the reason as tooltip and help text, and one focusable line under the decision names the phase and the command (UI spec §7).
- **Deep links.** `needs-you/<row id>` and `decision/<DEC id>` open the sheet; the tray, the palette and the item sheet use them.
- **Focus is never lost**: closing a sheet returns to the row; a refused control keeps focus or, if its action is gone, moves to the sheet title.

Key frames (integration lane, saved under `frames/u3-*.png` only when `AW_UI_FRAMES=1` turns Skia on for the run; without it the project draws headless, no PNG is written and the first skipped frame prints an `aw-ui-frames:` line on stderr; a stage's owner check or an evidence run that expects these PNGs must set `AW_UI_FRAMES=1`): `NeedsYouFramesTests` (fixture, empty, stalled, rebuilding, pulse,
seen, reduced motion, show all, Home large) and `DecisionsFramesTests` (decision sheet, decided, 409 decided elsewhere, voided, cleared,
requests, failure and profile sheets). A decision-filing form is not in this PR, so there is no `u3-file-request` frame.

Fixture (`scripts/sindri-ui-fixture.sh`, guarded temp home only): `request [--item ID] [--repo R] <text>` (a session POST with no
caller header), `decide <DEC> <choice>` (as the owner), `fail` / `unfail` (add or remove a service the build cannot run, then approve),
`items --large` (34 items and 12 requests, all in `FIXTURE_REPO` when it is set and with no repo otherwise: the fixture profile has none, and the API refuses a repo the profile lacks). A request names its item with `item`. `decide` and `request` need #253's routes; `fail` assumes
`profile validate` accepts a profile naming a service the build lacks. Not yet run against a live P4 server.

Left: the CliText control/bidi backstop (`CliText` does not exist in this tree). `PublicAPI.Unshipped.txt` lists the public members U3' adds to the platform seam (`IDockBadge`, `NullDockBadge`, `SindriPlatform.DockBadge`, `TrayRow`, `TrayRowEventArgs`, `TrayView.Count`/`Rows`/`MenuRows`/`MaxRows`/`RunningLabel`, `ITray.RowRequested`, `TrayState.Attention`/`Calm`, `MainWindowHandle`); the view models are internal.

## Sandbox surfaces (sandbox spec §8; SB-0 goldens, SB-6 views)

The surfaces are built in SB-6 over goldens that SB-0 pins in `tests/Aw.Sindri.Tests/Golden/Sandbox/` (`copy.json`, `states.json`,
`accessibility.json`, `doctor.json`, the status lines, the banner). `Aw.Sindri.Ui.Tests` links that directory as `Golden/Sandbox`. The
vocabulary is "sandbox", "limit" and "blocked"; "scope", "plan", "canary" and "confined" never appear in an owner string. The accessibility
rows use this page's terms (polite zero-width live `TextBlock`, `KeepFocus`, the region resting on its label before a repeat outcome) and
each gets a test.

| Surface | Where it sits | States (`states.json`) | Accessibility (`accessibility.json`) |
|---|---|---|---|
| Park card | Needs you, a card for a Step parked on a sandbox code | `parkCard`: never checked (`Needs you: Step <x> can't start, <first clause>`), `Checked <age> ago`, `Checked just now` | A focus-region group (`ControlTypeOverride=Group`) with its fix text before its buttons; named by the sentence, never the code; focus goes to its heading when a user action shows it, and to its neighbour after "Ready. Resuming <n> Steps"; severity as a word and an icon |
| Check again | The park card and the Health row | `checkAgain`: idle, in flight (`Sending…` after 300 ms, a second click does nothing), still failing (`Still blocked: <n> things to fix`, every blocker listed), all clear, resumed, resumed partial | Enter and Space with the 2 px ring; a zero-width polite live `TextBlock` present before its state, its text never set to `""`; focus stays on the button; the region rests on the label before a repeat outcome |
| Resume list | Under Check again once nothing blocks | `Ready. Resume these <n> Steps?`, Resume and Not now, oldest first; then `Resumed <n> Steps` or `Resumed <n> of <m>: <item> has moved on` | The list is read before the buttons; Resume first; Not now returns focus to Check again |
| Sandbox line | The Agents sheet | `sandboxLine`: on, attended, details unavailable, status unavailable (dimmed); headroom `memory <used> of <max> GiB` | In the sheet's tab order; wraps; state as a word |
| Blocked list | The item sheet | `blockedList`: none, some, many (`top 5 of <n>`, See all blocked), host, path, permanent path (no button), tool (no button) | Reads by kind; each fix button reachable |
| Allow | A Blocked row | `allow`: idle, sending, needs approval, allowed, refused | The button keeps focus through every state; a polite live `TextBlock` says "Sending", then "Needs your approval: open the approval to allow <target>", then "Allowed" or "Refused" |
| Waiting for a slot | The run's row | `waiting`: `Waiting for a free session slot (<n> of <cap> running)`, then `Started` | A polite zero-width live `TextBlock` present before its state, once; takes no focus; a word, never red |
| Limit ending | The failure row of a Step | `limitEnding`: memory or time, with or without a kept branch | The whole sentence; in the failure row |
| Takeover banner | A taken-over sandboxed run | `takeover-banner.txt` | A polite zero-width live `TextBlock`, read once on appearance; takes no focus; dismissible once, back after reattach |
| Health row | Health page | `healthRow`: ready, blocked, learning (a warning), unknown (dimmed), not checked yet | Row name `Sandbox: <state>`; wraps; state as a word |
| Settings section | Settings | `settingsSection`: loaded (mechanism, groups, limits, learn mode), learning, details unavailable, status unavailable (dimmed) | Learn mode reads "learning, ends in <days> days" |

**Fixture and mockups.** `scripts/sindri-ui-fixture.sh sandbox <state>` seeds the states. `blocked` and `clear` restart the control plane (after
`sessions up`) with `AW_SANDBOX_BWRAP=/nonexistent` or with it unset, because `/sindri/sandbox/status` and `/check` need a live answer that ledger rows
can't fake (`clear` needs a working bubblewrap); `blocked` starts no run. `denials`, `denials-many`, `waiting`, `limit-memory`, `limit-wall`, `learning`, `takeover` and `attended` write ledger rows on an
existing item and instance,. The mockups are `sandbox-park.html`, `sandbox-sheet.html` and `sandbox-health.html` in the
screens mockups folder, with matching entries in `docs/sindri/ui-evidence/screens.json`.

<!-- LANE ANCHOR U3': document the Needs you screens. Insert immediately above this marker, never between the markers. -->
<!-- LANE ANCHOR U8: document the command sends. Insert immediately below this marker, never between the markers. -->
<!-- LANE ANCHOR U11a: document the Agents page, the session sheet and the tray line (U11a). Insert immediately below this marker, never between the markers. -->
<!-- LANE ANCHOR U9: document the Context page (U9a to U9e) under the U9 heading. Insert immediately below this marker, never between the markers. -->

## U9: the Context page (screens spec §4.4)

U9 builds the Context page in stages that run in parallel after U9a0: the lens stack (U9a), the node card and sources (U9b), the map review queue (U9c), the file map (U9d) and the pinned "as of the stop" mode (U9e, blocked on other lanes). The plan is `u9-plan.md`.

### U9a0: contract, seams and lane anchors (no visible change)

**Contract.** The context routes are served (context spec §8; Sindri's goldens `context-lenses`, `context-filemap`, `context-map`, `context-map-review`, `context-map-review-history`, `context-map-promote`, `context-node`). The app mirrors them in `Api/Context/` and reads them through `SindriUiJsonContext`. `ISindriApi` gains `Lenses`, `FileMap`, `ReviewQueue`, `ReviewDecision`, `ReviewHistory`, `MapStatus`, `Node` and `Sources` (the client's are in `SindriApiClient.Context.cs`, the paths in `ContextRoutes`). A key, an anchor or a path is only ever a query value, escaped, and each anchor of a set is a repeated `anchor=` value; the answers are reads of the context database, so none carries `X-Sindri-After`. `ReviewDecision` is a desk send, once and never retried; the protected verbs (apply-file, merge, add, delete, promote) are never sent, the page shows the catalog's `cli`.

**Words are strings.** Every served word (a group, a status, a conflict kind, a source state) is a string; `ContextWords` lists the ones this build knows and `ContextWords.Known` says whether a word is one of them, so a word added later reads and is drawn raw instead of making the page unreadable. `LensesView.Anchors` is the set in both schema 1 (`anchor`) and schema 2 (`anchors`); a band item belongs to the list it is in (`own`, `neighbors`, `affects`); `mapCommit` is absent when the map has none. A context refusal carries its extra members as `Error.Extensions` (`suggestedAnchors` of SND-CONTEXT-003, `candidates` of -037).

**Not served yet.** `GET /sindri/context/sources` has no golden, so the fake answers it as not served; the lenses have no `draft=true` success golden, so the fake answers 044 for a draft. Neighbors, path and query have no success goldens and are not in the contract.

**Seams.** `ContextPageViewModel` (U9a) holds four stage view models, `MapReviewViewModel` (U9c), `FileMapViewModel` (U9d), `NodeCardViewModel` and `SourcesPanelViewModel` (U9b), each created by an `Init*` partial named for its stage (`.Review.cs`, `.FileMap.cs`, `.Side.cs`) and each taking the page's one `ContextPorts` (`ViewModels/Context/ContextPorts.cs`: the API, its URL, the clipboard, the clock, the catalog and `Follow`, the shell's re-read-on-connect hook; U9a0 owns the record, append-only; it is a positional record, so a new port is a new member there plus a new argument in `InitContext` (`ShellViewModel.Context.cs`), and no stage edits the page's constructor; a stage registers its own refresh with `ports.Follow` from its own view model). `Views/Context/ContextPage.axaml` hosts each stage's seam view, bound to that stage's view model: `Views/Context/Review/MapReviewPanel` (`ReviewHost`), `FileMap/FileMapTree` (`FileMapHost`), `Node/NodeCard` (`NodeHost`) and `Sources/SourcesPanel` (`SourcesHost`); only `LensStackHost` is a bare panel, U9a's own. A stage fills its seam view and its view model and never edits the page. `ShellViewModel.Context.cs` (`InitContext`) builds the ports. The page is mounted in `ShellView.axaml` in place of the placeholder; it opens empty (an empty, hidden head: "no map" is for the served no-map case U9a wires) with focus in the anchor box, and reads nothing before an anchor.

**Tests.** `ContextGoldenTests`, `SindriApiClientContextTests`, the context cases of the API contract (`SindriApiContract.Context.cs`, fake and client), `ContextPageViewModelTests`, `LaneAnchorTests` (unit); `ContextPageWindowTests` (integration, one window).

**Search on the Concepts layer (#1699).** Enter in the anchor box at the concept layer keeps a concept card only when it matches: its name, summary or one of its glossary terms holds the typed text (case-insensitive), or it holds a node the question resolved to (`/sindri/context/query` returned real anchors, located through the whole map's `areas` read). A concept linked to a match is not a match. When the question finds no anchors, its suggested anchors are never matches, on this layer or on the whole map: the typed text is read as one anchor (a label), and the suggestions are offered as choices under "did you mean". No match shows no cards and the no-matches line; Clear search brings every card back. A newer search wins over an older one still in flight, and a background refresh does not redraw the cards while the search is on. Tests: `ConceptSearchTests`, `ContextConceptsTests`, `ContextQuestionTests`; the UI check `tests/ui-checks/concept-search.sh`.

**Pages and actions on a concept's Why drill (#1724, pages spec §3.4, §3.5).** Drilling into the Why band of an open concept shows the Pages and actions section on the right, under the node panel. It lists the concept's pages in the order the concept read's `pages` list gives (owner-named first, then suggested by number of actions), at most 20 until **Show all N** (focus goes to the first newly shown row). Each page shows its marks in words (`Set by a person` or `Suggested`; `Code found` or `No code found yet`, from an `implements` edge into the page or one of its actions), `From the map: GET /schedule/week` for a page that names a map page, and its actions: the name is a link that opens its node panel, then `· on <page> · also in <other concepts> · N decisions · code: <file>`. The section's status line (a polite live region) says `Loading pages…`, the failure line with **Try again** (focus goes to the section head), or the empty line. Accept all suggested, Add several pages and Pick another come in a later phase. Tests: `PagesSectionTests`.

**The page sheet (#1724 P2b-2, pages spec §3.6).** Each suggested row has **Name this page**, each owner row **Edit page**, and the section head **New page** (both sections; hidden when the host wired no `IPageWrites`, `ContextPorts.Pages`). The button opens the shell's one sheet (deep link kind `PageSheet`, `context/page`; the Context page builds the `PageSheetViewModel` and the shell mounts it as `ActivePageSheet`; `PageSheetView`, one column like the pin sheet, with the shell's title and close button): Name (focus starts here), a read-only `From the map: ...` line, then one row per action: a name box, **Remove**, and one check box per concept `Relates to <concept>` (the open concept first, then every concept any action links, in first-seen order; **Relate to another concept** adds a column to every action, unticked), then **Add an action**. `Another page is called <name>` warns, ignoring case, and doesn't block. The button reads **Save**; pressing it shows `Saving…`, writes the page (names trimmed, empty action rows dropped) with the hash `IPageWrites.Hashes()` read at open, and then closes and reads the section again on `Applied` (a save is the whole story: the profile applies when it lands, nothing approves it). A clash (`SND-PROFILE-003`) keeps every field, says `The profile changed since you opened this. Your changes are kept: Save again to apply them on top.` and takes the new hash; a refusal's sentence goes under the field its `index.pages[0].actions[N]...` path names (Name, an action row), else under the buttons; a failed write says `Couldn't save just now. Try again.`. Esc with changes asks `Discard your changes?` (focus on Keep editing; Esc there keeps editing); without changes it closes, and focus returns to the opening button (the section head when the section drew its rows again). **Remove page** (Edit page only, bottom left) asks `Remove the page <name>? ...` with focus on Cancel and Esc cancelling. No row waits for approval any more (#2258); the old mark is gone. Before that, a row carried it when its page id waited; then only an owner page whose key is `...owner-<id>` and a page this session saved can be matched (the section knows keys, not ids). Tests: `PageSheetTests`, `PageSheetViewTests`.

**Pages in no concept (#1724, pages spec §3.4).** The concepts read carries `pagesInNoConcept` (the pages no `expresses` edge reaches, directly or through an action on them), so the Context head shows **Pages in no concept (N)** next to the concept cards without reading the whole map; a count of 0, or a server that leaves it out, hides the link. Pressing it opens the same section (`PagesSectionView`) on the right over the concept cards, headed `Pages in no concept`, and reads `GET /sindri/context/map/whole?detail=nodes&pagesInNoConcept=true`; focus goes to its head. An action's name is plain text there until the action panel comes (no map is drawn under the list). The close button (focus returns to the link) and Esc close it. Tests: `PagesInNoConceptTests` (Ui), `ConceptsPagesInNoConceptTests` (Context).

## U11a: the Agents page, the session sheet and the tray line

The contract (T0): `GET /sindri/sessions` and `GET /sindri/sessions/{provider}/{id}` (`ISindriApi.Sessions`, `.Session`), the `Api/Sessions` records, the fake and the handler arms, and the `session/<provider>/<id>` deep link.

**Views.** `Views/Agents/AgentsPage` (the head "N live · M asking · K outside a workflow", the provider, state and repo filters, the problem lines, the groups and the "Recently ended" fold), `SessionGroup`, `SessionRow` (chip, provider and title as a button that opens the sheet, where it runs, how long, and the pending Focus with its copy line), `EndedSessionRow` (with "Last message", which opens what the agent said last as plain text in a popup, as Enter on the row does; beside an open terminal only Enter does. Then the resume command and Copy; the copied line starts with `cd <folder> &&` when the server names the session's folder, quoted for the shell) and `SessionSheetView` (the 520 px sheet: cwd, host, socket, state history, the pending Focus, and `LivePreviewHost`, the collapsed seam CO-7c fills). Rows are kept by ref across reads, so a refresh moves neither focus nor scroll. Every named line is a Border wrapper, and a row's name is provider, title, state, what it asks and host.

**Routes and codes.** The page reads `GET /sindri/sessions` every 5 s (`AgentsPageViewModel.PollEvery`) while it is shown and the window is not minimised; the sheet reads `GET /sindri/sessions/{provider}/{id}` and again on every event while open. `SND-SESSION-002` (the collector cannot see sessions on this system) is the page's one line, with no rows and the filters disabled; `SND-SESSION-404` is the sheet's "This session has ended." (the sheet stays open, Focus disabled); `SND-SESSION-001` and `-003` are problem lines above a list that still draws. None of them is a Not responding banner.

**Keys.** `G A` opens the page; `J` / `K` walk the rows; Enter or the title opens the sheet and Esc returns focus to the row that opened it; `O` moves focus to the row's copy line; `Y` copies it (an ended row's resume command); `E` opens or closes the fold.

**Counts.** The Agents tab shows `status.sessions.live`, and the tray tooltip adds "N agents · M asking". While Sindri isn't running, is stale or is unreadable, the Agents tab keeps its last live count marked stale (`NavEntry.IsCountStale`, a tooltip that says so, and `"N, stale"` name on the count's wrapper) until a fresh status returns; an empty Agents page offers a **Start an agent** button that shows its key, N. The page's live region says "N agents · M asking" once when the figures change, only while the page is shown and never for the first figures (`AgentsPageViewModel.ObserveCounts`, fed by the list and by the status). The sheet's name is "Session <provider> <title or id8>".

**Pending.** Focus is the catalog's `pending:CO-4a` control: disabled, with the CLI line `sindri agents focus <ref>` to copy; nothing is sent until U11a-f, after CO-4a serves its goldens. The live preview is CO-7c: `LivePreviewHost` exists, is silent, and nothing polls `/preview`. Recipe groups, Attach, Take over and budgets are U11.

**Proof.** The owner's proof row (collector spec CO section 11, U11a): Focus on a lane brings its Warp tab forward or shows the copy line, run on the real box in U11a-f. The app proof runs on a private Xvfb with `scripts/sindri-ui-fixture.sh up` then `sessions up|ask|end|back|disable|enable|down` and AT-SPI dumps; the journeys are in the verification plan (J1 to J15).

**Tests.** `Agents/Page` (view model, keys, poll: unit; `AgentsPageTests`: integration), `Agents/Sheet`, `Shell/AgentCountsTests`, `LaneAnchorTests`.

## Work → Linear: the Linear view and the since-you-looked strip

The list side of the Work page (the board side is the next section) has a **Sindri / Linear** switch above its content (Linear hub spec `2026-11-04-sindri-linear-hub-design.md` §3). It reuses the underline tabs of Projects' Add sheet (`add-tab` in `Views/Queue/QueueStyles.axaml`, loaded app-wide). `L` toggles it on Work's list (on the board `L` does nothing), Left/Right/Home/End move between the tabs, and the pick is kept in `PreferencesJson` (`workView`). The header's `C` hint names the active view: "C Create item" on Sindri, "C New issue" on Linear (New issue itself comes with the writes, so `C` does nothing on Linear yet). The Sindri view is unchanged, inside the `SindriWork` panel.

**The list** (`ViewModels/Linear/LinearWorkViewModel*`, `Views/Linear/LinearWorkView.axaml`) reads `GET /sindri/linear/issues` twice: `group=mine` ("Assigned to you", by priority then last updated) and `group=teams` ("Your teams"), 50 rows a page, "Show more" sends `after=<next>` and moves focus to the first new row. A "Show more" that a new list read overtakes waits for that read and loads its next page, once; after a filter change it loads nothing. The filter bar (team, project, cycle, state, assignee, priority, label) takes its choices from the rows and from `GET /sindri/linear/lookups/{team}` of each team in them; a change reloads, "Clear filters" resets. A row reads "ENG-12, title, state, assignee, priority, run state"; priority and state are text, never colour only, and a row whose run has a PR carries its review state ("PR #2071 waiting on you").

**Keys on the Linear view.** `J` / `K` select the next / previous row in display order (Assigned to you, then Your teams), stop at the first and last row, and with nothing selected pick the first row, as in the queue; the selected row gets the same 2 px bar as a queue row and focus moves onto it, and focus arriving on a row (a click, Tab) selects it. `Enter` raises `IssueRequested` for the selected issue (nothing with none selected). `/` focuses the first filter. `C` and `Y` do nothing there. Inside the sheet, `J`, `K` and `Enter` go to the sheet, and none of these keys touches the hidden Sindri queue's selection. A read that drops the selected issue clears the selection.

**States.** Skeleton rows on the first load; "Updating issues… 412 of 1,000" during a full re-read; no Linear source: the "Connect Linear" card, which opens Settings; the viewer not known yet: "Finding your issues…"; none assigned: "No open issues assigned to you"; filters with no match: "No issues match these filters" + Clear filters; feed failing: a banner with the last sync time and code, rows kept; a failed list read (a Linear outage is the feed banner above): the last rows and the picked filters stay, with "as of HH:mm", one line that says why and a Retry button (#5259). The line is "Sindri isn't answering" only when nothing answered (`SND-UI-001`, `SND-UI-002`). Any other failure reads "Couldn't load your issues." and why, with the code: an error inside Sindri (`SND-API-005`) reads "Sindri hit an error of its own, and Retry may help", a call past its deadline "Sindri took too long to answer", and any other refusal its own detail. A first read that fails puts "Couldn't load your issues" where the rows go, with no count; so does a later failed read when the list has no row, so it never says that none is assigned beside a failed full read; a failed "Show more" keeps the words of the good read above it. A card whose changes read failed and holds no change is named "Since you last looked", with no count. After a filter change there is no "Show more" until a read with that filter answers. Beside a failed list read the page never says "Nothing new" or "No issues match these filters". A "Show more" that works takes the line of a failed "Show more" away. A failed "Show more" moves focus to the line's Retry, which scrolls it into view; a Retry that works moves focus to the first row. A stalled projector doesn't stop these two reads, because they don't read the views.

**The strip** is a card under the filter row, on the Linear view only. It reads `GET /sindri/linear/since?after=<marker>` on start and on every follow event, whichever page is shown, so the Linear tab says "Linear · 3 new" even on the Sindri view. It is a region named "Since you last looked, N items"; each row (assigned, mentioned, a teammate's state move) asks to open the issue. **Dismiss** is the only thing that stores the answer's marker (`linearSince` in `PreferencesJson`): leaving the view or a reload asks with the stored marker again, so nothing new is lost unseen. A failed read shows "Couldn't load what changed" with Retry, and the list stays.

**Each issue once (#3094).** The list leaves out the issues the open card shows, and each group says how many of its rows are above. The card row carries the pull request and the run state the list row had. When a row with the keyboard focus moves between the list and the card, the focus follows its issue. A selection that neither draws any more is dropped.

**Pinned filters and the fold (#5256).** The filter row is the first thing under the Sindri / Linear tabs, and it does not scroll. `ShellViewModel.IsFixedPage` is true on Projects, on Work's board and on Work's Linear view: the shell's `Pages` scroller then stands still and the page gets the window's room. `QueuePage` is a two-row grid: the title with the Board / List switcher, then the board or the list. The list is a two-row grid of its own (tabs, view), and `LinearWorkView` puts `LinearFilterBar` in its first row and the scroller `LinearScroll` in the second, with the strip, the feed's states, the issue rows and Show more inside. The Sindri view scrolls with the page as before. The drop-downs sit in a `WrapPanel`, so a narrow window wraps them onto more lines and never clips a picked value; "Clear filters" keeps the right end of the row. Column 0 of the row is empty: My work and its scope picker go there (#5258). The strip's header is a fold button (`LinearStripToggle`, "▾" open, "▸" folded) with the count, next to "Mark all seen". A fold hides the strip's rows only: the count, "Mark all seen" and a failed read's reason with its button stay. The fold is kept in `PreferencesJson` (`linearUpdatesCollapsed`). With nothing new the card has no fold button. Opening and closing an issue leaves the picks, the scroll position and the fold as they were.

**The issue sheet** (`ViewModels/Linear/LinearIssueSheetViewModel*`, `Views/Linear/LinearIssueSheetView.axaml`) is a sheet kind of its own, `DeepLinkKind.Issue`, opened by `sindri://linear/ENG-12` (the text `linear/ENG-12`; the subject is a team key, a dash and digits). A Work → Linear row, a strip row and a review header's issue chip (`ReviewPageViewModel.OpenIssue`) all open it; Back closes it (or returns along the trail when it was stacked). Its accessible name is "Issue ENG-12" and its edge tab "Reopen issue ENG-12". It reads `GET /sindri/linear/issues/{key}` the moment it opens, from the local store, and again on every event Work → Linear re-reads on. It shows the key, the title, a two-column field grid (state, priority, assignee, cycle, labels, project; a missing value reads "–", an unassigned issue "Unassigned"; state and priority are words), the PR chip ("PR #2071 waiting on you", which opens that PR's review page when the PR is on github.com and is plain text otherwise), the description, the comment box, then the comments as threads. When the read says `write.allowed`, the title, the grid and the description are one form with one Save; otherwise they are text. "Add to board" lists the boards that take a card by hand, and a pick puts the ticket in that board's To Do, or says which column already holds it. There is no parent field: the read does not carry one.

Description and comments are plain text (`LinearText`). Only an http(s) address with a host and no user name is a link, and it opens in the system browser: a bare address shows as written, a named one (`[name](url)`) shows "name (host)" so a name cannot hide where it goes. The host always shows as its punycode (`Uri.IdnHost`), in a bare address too, so a lookalike such as Cyrillic "аpple.com" reads "xn--pple-43d.com". A picture (`![alt](url)`) is never fetched or linked and reads "[image alt from host]". `sindri://` text, `javascript:`, `file:` and other schemes stay as written. A refused launch shows the usual "Couldn't open the link" line.

Every name and comment from Linear is drawn without escape sequences, control characters and bidi marks (`UntrustedText`): the title, the field values, the entries of the State, Assignee, Cycle and Labels pickers, the project, and a comment's author and body. Only the title and description boxes of the form hold Linear's text as it is, because Save sends it back.

**Comment threads** (`ThreadedCommentPanelViewModel`, `CommentThreadViewModel`, `Views/Linear/ThreadedCommentPanel.axaml`; boards spec D5). Each top-level comment is a card with its replies under it, oldest first; the cards are newest first. A comment shows its author, "30m ago", and a "Sindri" mark when Sindri wrote it. A reply to a reply joins the same card. Replies whose first comment isn't among the 50 that were read get a card that says "Replies to an earlier comment".

**Reply** on a card opens that card's own box. The button posts, and so does ⌘Enter (Ctrl+Enter elsewhere); Cancel closes the box and drops the text. The reply goes out with the card's first comment as `parentId`. With no write access there is no Reply button. A typed reply counts as unsaved, so leaving the sheet asks first. A re-read of the issue adds, removes and moves single cards, so the box being typed in keeps its text and its focus.

**A send with no answer.** When Linear doesn't confirm a reply or a comment, it may have landed. The box locks, and the line says "Linear didn't confirm the reply. Retry?". **Retry** sends the same client id and text, so Linear never takes it twice. A refused or rate-limited Retry shows its reason and leaves the box locked. **Discard reply** (or **Discard comment**) is the only other way out, next to "Your reply may already be in Linear. Discard only clears it here." The sheet's discard question says the same. The text stays locked on screen also when the write access goes away.

**Focus after an answer.** A posted reply gives focus back to its Reply button, a posted comment to the comment box, and an applied save to the title. It moves only when focus is still in that card, comment box or form, or nowhere (`LinearFocus`). An owner who is typing somewhere else by then stays there.

**Issue sheet states.** The key shows at once with "Loading…"; the read is local, so there is no skeleton. A key Sindri has not stored (404 `SND-LINEAR-005`: never synced, or outside the teams Sindri reads) reads "ENG-99 isn't synced yet" with **Open in Linear** at the address the 404's `url` names (`https://linear.app/<workspace>/issue/ENG-99`, Ph3 reads contract (e)). With no `url`, or one that isn't https on linear.app or a subdomain of it (judged by the punycode host, so a lookalike fails) with no user name, there is no button: the sheet never guesses an address. An issue Linear no longer serves (`removed: true`) shows its last stored copy with "ENG-9 is no longer served by Linear. This is the last copy Sindri stored." A bare 404 says the running Sindri is older and names the restart, with no Retry. Nothing answering (`SND-UI-001`, `SND-UI-002`) reads "Sindri isn't answering" with **Retry**; any other refusal or unreadable body shows its own reason and code with **Retry** (#5305). A failing re-read of a shown issue keeps the issue and adds that line as a note, with **Retry** unless the running Sindri is older.

**Home and the tray.** Under Home's "N PRs waiting on you" line sits "N new on your Linear issues", N being the strip's count (`ShellViewModel.LinearNewLine`); it is hidden at 0, and clicking it opens Work on the Linear view. The tray's tooltip gets the same text as one more line (`AttentionSummary.WithLinearNew`), only while Sindri answers. The count is the strip's, read on start and on every follow event whichever page is shown, so both lines are right without opening Work.

**Not yet.** ⌘K "Go to issue…". Y has no action on the Linear view.

**Tests.** `tests/Aw.Sindri.Ui.Tests/Linear/` on `FakeSindriApi.Linear.cs`, which answers from the hand-written goldens `tests/Aw.Sindri.Tests/Golden/Api/linear-*` (pending in `ApiGoldenTests` until the routes are served).

## Work → Board: the board and the PR radar

Beside the Work title sits a **Board / List** switcher (`ViewModels/Board/BoardHubViewModel*`, `Views/Board/BoardView.axaml`). List is everything in the section above. `G B` opens Work on the board and `V` switches sides; Left, Right, Home and End work on the switcher. On the board the list's keys (`J`, `K`, `Enter`, `/`, `Y`, `L`) do nothing. `PreferencesJson` keeps the pick as `workLayout` (`list` by default). `boardHubEnabled: false` is the rollback: no switcher, the list only, and `G B` does nothing.

**Reads.** `GET /sindri/boards` lists the boards and `GET /sindri/boards/{board}` gives one with its cards. The board reads when it is shown and on every event while it is shown, and it has no timer. Only the answer to the newest read is drawn. A re-read changes the cards and columns in place, so focus, scroll position, an open popover and a card's note stay.

**The sidebar and picker.** At 1200 px and wider a left sidebar (`BoardSidebar`) lists every board (active highlight, amber Needs-you badge, card count, inline `+ Add board` posting `POST /sindri/boards`) above a **Live Agents (Rex)** list of active sessions bound to the board. Under 1200 px the sidebar collapses and a compact picker sits left of the strip. The page starts on the oldest board; the picked board stays through re-reads and falls back to the oldest when removed. Boards with the same name also show their repo.

**The top line** (#6076) is one row at every width. A title and why it waits each count as at most 240 px wide in this, so a long title or question is cut before anything goes; the tooltip holds the whole sentence. When the line is still too narrow, the counts go first, with the board's name when the picker shows it, then the filter (a typed filter stays), then `Settings` (the menu's Workflows opens the same panel) while "n more" becomes "+n", then the card's title is cut, and only then why it waits; the named card's button, "n more" and the menu stay. The menu's `Filter cards` puts the box back and focuses it at any width; leaving it moves nothing, so a press on the line lands, and an empty box leaves when the line is next fitted, at a new width or new words (#6689). "Answer" for a question whose choices are on the card brings that card into view with its first choice focused, and opens no panel; the Enter that pressed it chooses nothing while it is held. A card that a filter hides is shown again for it: the filter is cleared. A card without choices opens its panel. It holds the board's name, then the card that waits first: its title, why it waits, its button ("Answer" for a question, else "Open") and "n more", which opens the next waiting card. A question stands first (newest first), then what has waited longest, then failures (newest first), then pull requests that are only left behind. With nobody waiting it says "Nothing needs you" and, without a GitHub source Sindri can use, "Connect GitHub for PR Radar". Right of it stand "n running · n open" (its tooltip holds the pull-request counts, the repo, the Linear project and auto-move), a live `Filter` box that filters every column as you type, a `Settings` button that opens and closes the board settings panel, and the menu: connect GitHub, "PRs left behind (N)", Workflows, Make Rex Wall, Restore Rex windows, Sync Linear and the removed cards. Under the line, only when there is something to say: the radar's pill and buckets while its filter is on, the GitHub sync failure and the circle of bindings.

**Reading a repo's pull requests** (#6287). Once GitHub is connected and `context.sources.github.repos` doesn't hold the board's repo, the strip's call to action says "Read pull requests of owner/name". One press adds the repo to the profile (`POST /sindri/reviews/repos`). The line beside it then says "Reading pull requests of owner/name" until the GitHub source has synced or says why it can't; a first read that runs out of time keeps the line. After a repo is added in this window, or while a read has run out of time, no board asks to connect GitHub unless the token was refused. Reviews gives the same reason in its empty state, with one such button per repo.

**Columns and cards.** The five Clawban columns carry colored top accents and header dots (Backlog grey, To Do blue, In Progress amber, In Review violet, Done green), a per-column collapse toggle (`→|←`), and an inline `+ Add card` input at the top, under the column's name; it stays while the cards scroll (`POST /sindri/board-cards`). Every card takes focus, draws inline `KEY Title`, priority/label/due/PR chips, a 4-stage lifecycle rail (`Todo · Agent · PR · Merged`), a live status line, and blue/amber/red state borders. When a card's linked pull request isn't open, the card shows its reference and a link to GitHub. With no record of it, the chip `PR state unknown` says so, except in a Done column. The strip does not count it as an open PR. Titles, names and authors lose escape sequences, control characters and hidden characters (`BoardText.Clean`). Stored cards move between columns by drag/drop or the `Move` menu (`POST /sindri/board-cards/move`); PR-only cards stay pinned.

**The steps show what is known.** A card's column never fills a step, except that a card in Done has left `Todo`. `Agent` is reached when a session is linked to the card, or when one of its workflow runs started an agent (`hadAgent`). It stays filled after that run ended. `PR` is reached when the card is bound to a pull request; an open one draws its state, and a draft draws an empty ring. `Merged` follows `prMerged`, which the server fills from the stored pull request records once the pull request is no longer open. True fills the step, and the status line says `Merged · PR #42`, whatever the card's status word is. False leaves it empty, and the chip says `PR closed, not merged`. With no record the step draws `? Merged`. Its tip, its accessible name and the card's own name give the reason.

**Advancing into Done.** When the next column is a done one and the bound pull request isn't known to be merged, `Advance` asks once in the card and in its detail panel (`BoardAdvanceQuestion`). The question says that the pull request is open, is a draft, was closed without a merge, or isn't known to be merged. While a card asks, `Move to Done` is its only filled button. It moves the card, and the focus follows the card. `Keep` leaves the card where it is. `Esc` does the same for the card that has the focus or whose panel is open, and for no other. The next `Esc` closes the peek or the panel. The answers are off while a move of the card is under way. A drag, the `Move` menu and the panel's Status picker name the column, so they move at once.

**Done cards.** A card in Done draws nothing in red. A failed run that started before the card entered Done reads `○ Stopped <step>`. A failed run that Done itself started, such as a merge gate, reads `✕ Failed <step>`. The CI word stays, without the red. An open pull request still counts in **PRs left behind**. The [cleanup](sindri.md#cleanup-of-finished-cards) archives the card after a day without activity.

**How a run ended.** A run that succeeded and says `stopped`, `nothing` or a word the app doesn't know is not drawn as done. The card's status line says which, with the run's sentence, and the panel shows the whole sentence. Skipped steps don't count, the card offers no next column until it is moved, and where Auto-move would have moved it, it records `not-done` and leaves it. A run that says nothing itself is also held by a called workflow that says `stopped`. The run page shows the same word as a neutral chip with the sentence under it, and the Workflows list shows it in the Last run cell. The runs table says the word in the Result cell, in front of any outputs, and Compare heads the run with it. The history bar of such a run is lower than a succeeded one and grey, and its tooltip says the word.

**Why Auto-move left a card.** When Auto-move could not move a card or stopped a chain, the card and its detail panel show the reason in amber (`AutoMoveNote`). The [reasons](sindri.md#auto-move) come from the server as one sentence. The note goes with the card's next move.

**Card actions and detail panel.** Every card button is live: `Start` in the side rail asks Sindri for an agent on the card (`POST /sindri/agents/wake`) with no text, so nothing is typed into the agent; it makes no work item and moves no card. On a card with no agent and no pull request, outside Done, the card's main button is also `Start`: it makes the same call, opens the card and shows its terminal. A button that only moves a card is named `Move to <column>`. The panel's header never shows `Start` or `Resume`, so the one under the terminal is the only one there. With no primary button in the header, its menu button says `More`. Once the rail learns that the agent ended, the card says `Ended` and its one action is `Resume`. A started session that is not there yet shows `Starting agent...` and is dialled again; after 60 s the rail says so and offers `Try again`. When the card's seat reads free because the launch failed, the rail shows `Start` or `Resume` again. Each card waits for its own session. An ended agent whose conversation is lost offers `Start`. The panel says that the agent is starting, what became of it, or why none started. After a lost answer, the next press sends the same request again. The blue `Review` button opens Sindri's review page of the card's pull request. Back and Esc lead to the card. A card linked to several pull requests asks first which one. The button also says what the newest `pr-review` run found: `running`, `failed` or the number of findings, with `older commit` when the pull request has moved on since. The card's `↗` opens GitHub (https links only), `Open in Rex` sends `POST /sindri/rex/focus`, and `>_ Peek` opens an inline `EmbeddedTerminalPane` preview. A card with a linked pull request offers no `▶ Start`, unless that pull request was closed without a merge. Clicking or pressing `Enter` on a card opens the right Card Detail Panel (`BoardCardDetailPanel`) with editable Status, Priority, Due, Labels, a live Hands-off toggle (`POST /sindri/board-cards/hands-off`), Notes, and the `AGENT · REX` section (status, branch, Pull requests list, `Open in Rex`, `>_ Peek`). `Esc` closes Peek, the detail panel, or inline forms.

**Linking a pull request by hand (issue 6316).** A stored card with no pull request shows `Link pull request` in its panel. The field takes `owner/name#42` or a GitHub pull request address. On a board with a repo it also takes `42` or `#42`. Enter or the button sends `POST /sindri/board-cards/link` with `primary: true`, so the card draws the pull request at once and the focus goes to its `Open` button. Text that names no pull request sends nothing, and a sentence at the field says so. A refusal shows the server's sentence there. The text stays in both cases. When the link succeeds and the next board read fails, the row still says that the link was made. While a link is sent, the field can't be edited and the button is off. The app sends the card's version with the link. When somebody else changed the card, Sindri refuses with `SND-CARD-409`, the app reads the board again and says that nothing was linked. A refusal that the row can't show, because another card is open or the row is gone, is told on the card. That includes a refusal already in the row when a later read takes the row away. The panel says nothing when the card already shows the pull request that the link named.

Both link rows send through one step, `SendLink`. A second press on the same card sends nothing. A late answer changes nothing when the person has opened another card.

**A question on the card (issue 6351).** When a card's newest run waits on a question with choices, the card offers one button per choice and a box for an optional note. The recommended choice says so. A press sends the choice and the note to `POST /sindri/workflow-runs/{run}/nodes/{node}/answer`. Sindri starts whatever runs next, and the app starts no run. The buttons stay off while the answer travels, and they go when Sindri takes it. A refusal shows its text and keeps the note. While the question is open, the card offers no move as its main button, and the menu keeps the moves. The whole question and what was seen are drawn above the buttons. When the run asks two questions at once, with choices or not, they are answered on the run's page. A failed read of the run is tried again every 5 seconds.

**A failed run on the card (issue 5976).** When a card's newest run failed, the detail panel offers `Run again`, which starts a new run from the failed step (`POST /sindri/workflow-runs/{run}/rerun`). When the step's session was lost or interrupted, the panel also offers `Continue`, which sends the same call with `continue: true`, so the step picks up on its saved branch. The reason then names the question the step was waiting on, when one was saved. The buttons stay off until the board shows the new run. A refusal shows its text on the panel and turns them back on. A step inside a `for_each` and its `collect` run again from the `for_each`. A Done card offers neither.

When the failed step is a code step, the button says `Run again from the start` and the new run starts at the run's first step. A code step often only reports what an earlier step found, such as a card with no pull request. A re-run from that step would restore the old finding and fail the same way. Finished steps run again too, so an agent step before the code step starts a new session.

**States.** "Reading the board…" before the first answer, "No board yet" with no board, the reason with Try again when there are no cards of that board to show, and the last cards with the reason above them when a later read fails.

**Tests.** `tests/Aw.Sindri.Ui.Tests/Board/`.

## Home as rows: decisions, filters and sources (issue 5250)

The rows page (`Views/Home/HomeRowsPage`) shows while Settings' "Home as rows" is on. The default panels and the Needs you inbox are unchanged.

**Decision rows.** A row with `decision` shows its next action after the title, then its project when a source knows one. The why cell says "3 places ask" when more than one place asks. The object cell names the repo when the row has one. The app has no board card page, so a row with `card` has no link yet.

**Filters.** A 40 px bar under the tabs holds three drop-downs: repo, project and urgency. Each offers only values the open rows have, and one that could not hide a row is left out. The app filters the rows it already holds (it reads every page of `/sindri/home`), so a pick shows at once. The tab counts and the top bar's count stay whole. While a filter is on, the bar says "2 of 6 shown" and shows Clear filters. A picked value stays picked when its last row leaves. Urgency is the `urgency` each row is served with. Only for an older Sindri that sends none does the app work it out: a decision's own word, else Blocking when something waits behind the row, else Waiting.

**The quiet line.** A source that is `stale` or `unavailable` is named over the list in plain words (`Labels.HomeSource`) with its last good read. So is one in a state the app does not know. An `unavailable` source also says why, in the server's words: "reviews (last read 08:52): your GitHub login is not set (review.login in the profile)". Sources with the same reason share one entry. Two or more entries go on a line each. A source with no reason (`stale`, or a read by an agent session) shows only its time, or "(not read yet)". A source that is `not-set-up` (a box without aw-meta) is left out, and an empty list then says "Nothing needs you." The three empty lists read differently:

| The list is empty because | Its line |
|---|---|
| nothing is there | "Nothing needs you." on All, "Nothing in Work" on a tab |
| the filters hide every row | "No match: the filters hide 4 rows" |
| a source could not be read | "Nothing waiting in what Sindri could read" |

A Sindri that serves no `sources` and no `decision` gets the page as it was: no quiet line, no next action.

**Keys.** `/` focuses the first filter. J or K focuses the first row; in the list, the list's own keys walk it. Esc clears the filters, as the last Esc layer, after an open sheet. Focus stays on the same row when a refresh reorders the list.

**Moving.** Folded, the head names what moves ("Moving: 4 agents, 2 CI runs"); open, it says "Moving" and the count. It shows up to 8 lines, oldest start first, then "Show all N in Agents", which a click or Enter opens. The row with the keyboard focus stays past the cap. A screen reader counts every line.

**A read changes only what differs.** The same tabs, group heads and rows stay, so the focus, the scroll offset and a folded group stay too. Needs you and Minion unfold when a row is new, comes back or comes from Moving, when you pick another tab, and each time you go to Home (Sindri stopping and coming back keeps the folds). Moving starts folded and keeps the person's fold over a restart (`homeMovingExpanded` in preferences.json); a tab change unfolds it, without remembering that, only when it holds the tab's only rows. J from outside the list goes to the first row of a group that is not folded. In the list, J, K, the arrows, Home and End also stop at the head of a folded group, where Right unfolds it. Enter and Space on a group head fold and unfold its group. To a screen reader a head is one element whose name ends in "expanded" or "collapsed"; a fold while it has the focus is announced (the head is a polite live element). A focused head whose group left hands the focus to the head or row now at its place. A focused Minion tab that left hands it to All. A screen reader hears nothing for a row whose words did not change. The panels' row keys (A, X, Y, Enter) do nothing while the rows show, so they never act on a hidden row. A tab counts the rows of its kinds that need you, never a Moving line, so All is what needs you; the Minion tab counts all it holds. The top bar's Home, Reviews, Work and Agents counts follow these tabs, so they leave Moving out too. `[` and `]` step through the tabs and go round, 1 to 5 jump from All to Agents, and Left and Right on a tab switch too; a focused tab takes the focus along, and the keys are the drop-down's while a filter is open.

## PR 18a: the Connections and Memory pages

Two list pages whose rows and actions are what the `connection_*` and `memory_*` MCP tools return and do: nothing on them that an agent can't do. Toolkits and Resources, the card's other two pages, wait on their API PRs and ship in a later part.

**Navigation.** Connections is a tab, the last one (after Reviews), on `G O`. Memory is not a tab: `G M`, the palette's "Memory", System's "Memory stores" link and a `memory/<name>` link open it, as `G J` opens Jobs. `connection/<name>` opens the connection sheet over the page shown. A `memory/<name>` link opens the page but does not scroll to that store yet (`ShellViewModel.RequestedMemoryStore` is kept for it).

**Connections.** `Views/Connections/ConnectionsPage`: each row is name, kind, the status chip (`connected`, `needs-sign-in`, `error`), last refresh, and Test, "Sign in again" (oauth and mcp only) and Remove (asks first; the row goes only after the API confirms). Add opens a form: a preset (github, linear, google, spotify) or a kind (`rest`, `cli`, `mcp`), then the fields that kind needs. An oauth add or "Sign in again" opens the consent URL through `Platform.ILauncher` and reads the connection every 2 s (`ConnectionActions.PollEvery`) until it is `connected`, reads `error`, answers a `lastSignInFailure` (a connected row whose sign-in again failed: the note names the code and the chip stays connected), or 5 minutes pass (`SignInTimeout`), which ends with a note. A row action (Test, Sign in again, Remove) runs under its owner's open token (`ConnectionActions.Closing`): leaving the page or closing the sheet cancels it, so a browser wait stops there and the row is free again; the next read shows where the sign-in got to. A pasted key goes through `SecretField`: it is sent once in the POST body and cleared after the send or a refusal; it never reaches `Preferences`, view-model state or a frame (`AddConnectionTests.A_pasted_key_is_sent_once_and_never_reaches_preferences_logs_or_view_model_state`). `ConnectionView` has no secret field. The preset list is fixed in `Labels.Connections.cs` because the API serves none.

**Memory.** `Views/Memory/MemoryPage`: the stores with their fact counts, a create form, and per open store a search (a match level and "Show up to" 10, 25 or 50 facts, memory_search's `limit`; 10 is the API's default and is not sent; the chip says `semantic` or `keyword`, with the API's note when it fell back), a write form (text, tags, optional expiry; a past expiry is refused before sending), and forget by fact, by tag, or the expired ones. A forget removes rows only after the API confirms; a forget that deleted nothing keeps the rows and says so. No edit of a fact and no delete of a store: the memory tools have neither.

**Reads.** Both pages read while they are the page shown and again on every event (`Health.Follow`); the connection sheet re-reads on every event while it is open.

**Routes.** `GET|POST /sindri/connections`, `GET|DELETE /sindri/connections/{name}`, `POST /sindri/connections/{name}/test|signin`; `GET|POST /sindri/memories`, `GET /sindri/memories/{name}/search`, `POST|DELETE /sindri/memories/{name}/facts`. Their served goldens are in `tests/Aw.Sindri.Tests/Golden/Api/connections*` and `memories*`. `AddConnectionBody` writes every required field, null ones too (`ConnectionsClientTests.AddConnection_writes_every_required_field_even_when_null`); without them the server answers `SND-CLI-003`.

**Not yet.** The `Connection` Needs-you row's "Sign in again" (no such row kind on main yet), Slack in the preset list and desktop evidence screens for these pages. Fixture seeding: `scripts/sindri-ui-fixture.sh connections empty|typical|error|down` writes the connection rows the page reads.

**Tests.** Unit: `tests/Aw.Sindri.Ui.Tests/Connections/` (page, add form, sheet, shell wiring), `Memory/` (page, view), `Api/ConnectionsClientTests`, `Api/MemoryClientTests`. Integration: `Views/ConnectionsFramesTests`, `Views/MemoryFramesTests` (Frames.Tests), `ConnectionsApiGoldenTests`, `MemoriesApiGoldenTests` (Sindri.Tests).

## Projects: sheet links and grouped PRs (#2971)

Opening a project row opens `ProjectSheetView` (`ViewModels/Projects/ProjectSheetViewModel.Counts.cs`, `Views/Projects/ProjectSheetView.axaml`). When `Truth` carries items, the sheet shows `Sindri work items: done of total done` under the issue count (Sindri's items, not the Linear issues counted above). Its open PRs are grouped in `ProjectRows.PrStateOrder` (`CI red`, `Waiting on review`, `CI not checked`, `Ready`, `Draft`) and patched in place (`Patch.To`) across refreshes so unchanged rows keep focus. The issue count links to Work → Linear filtered to that project (`LinearWorkViewModel.FilterByProject`) for Linear-led projects, or opens the project's Linear link for attached projects, and is plain text while counting. The PR count scrolls to the grouped list and focuses its first PR; with no listed PR it opens the pull list of the project's one repo, and with several repos it is plain text. Each PR row opens its own review page.

## Projects: search (#2965)

**Search (`/`).** `ProjectsPageViewModel.Search.cs` filters rows and folds by name, lead, state (display word and raw value), led Linear key (the suffix after `linear:project/`, never `prj_` ids; only from 8 typed characters, because no row shows the key), and note; rows matched only by note keep the `matched in note` marker. `ProjectFoldViewModel.SetSearchOpen` opens `Finished` and `Hidden` folds that have matches while filtering, keeps a fold the person toggles as it is across refreshes, opens it again when the words change, and once search clears restores every fold not toggled since it was last opened by the search. The count's total on the Projects view is every row, the folds' included. `Down` from the search box focuses the first matching row (`FocusFirstMatch`); `Esc` clears the query first and then returns focus to the row selected before filtering (`LeaveSearch`).

## Phone: the screens over the ssh link

`src/Sindri/Aw.Sindri.Ui.Phone` holds the phone's screens. A head shows `PhoneApp`'s view in its single-view lifetime. `src/Sindri/Aw.Sindri.Ui.iOS.Host` is the iPhone head. It builds with Xcode 27.1 and runs in the iPhone Duo simulator. No real phone has run it yet. The layout rules are in `.agents/rules/iphone-duo.md`.
The view models use no Avalonia type (`The_phones_view_models_use_no_avalonia_type`). The package reaches the link library through `Aw.RemoteLink.Core` only.

- **Screens**: Computers, Add and Edit computer, Sign in with a key, Fingerprint, Connecting, one failure screen for each `LinkFailure`, Home, Lock and Lock settings. The five tabs of Home say that they are not here yet.
- **Ports a head fills** (`Platform/`): `IAppLock` asks for the owner, `IPhoneStore` saves the computers and the lock's settings, `IPhoneSystem` opens Settings and says whether the phone asks before an app may use the local network. `PhonePorts` carries them with the link's ports and the clipboard.
- **The password** lives in `LinkSession.Password`, in memory. The form reads and writes it there. These exits empty it: the key is installed, the sign-in failed, Cancel, "Doesn't match: stop", the app goes to the background, the app locks, and "use a key". `PasswordFlowTests` has a test for each one.
- **This phone's key** on a computer is remembered as `SavedComputer.KeyMayBeThere`. The app saves it before the key is written and before the key line is shown. Only the computer's own word that the line is gone ends it. The remove screen offers the key removal while it is set.
- **Another place with this phone's key** is kept in `SavedComputer.KeysElsewhere`: the old machine after a new fingerprint, the old account after a new login name, and an install that answered or was replaced. A computer with such a place leaves the list only after the remove screen named it.
- **Another install**: the screen says what that computer got. `SavedComputer.PasswordWentOut` is saved before a password is sent, and ends when the phone connects.
- **A card's page** (Boards tab): the closed phone shows the column as rows, and a tap opens the card over them. The open phone shows it beside the rows. `CardTalk` keeps the typed text until Sindri took it. A text keeps its reply id while nobody knows what became of it, so a second Send never delivers it twice. The app never sends again by itself. A send of unknown fate is released only after a second yes. The shown card is read again every 5 seconds, because an agent's message writes no ledger event. Only that card is read. Under the chips it says how many of the issue's subtasks are done and which issue it is part of, in the desktop's words; the list of subtasks is on the desktop only. The chips end with the saved priority, due date and labels, to read: three labels and "+N more", and a date that has passed starts with "Overdue:". A card's row in the list says the hands-off mark, the priority and an overdue date, not the labels or another date. A done card's row leaves the mark out.
- **A card's links and terminal**: a reference becomes a link only as `https`, or as `owner/name#42` on GitHub. A session that Sindri lists as running gets a button: "Open chat" for Claude Code and Codex, to the session's page with chat and terminal, else "Open terminal". The terminal streams only while it is seen. A waiting message says since when it waits, and why when Sindri tells. A question of the card's run is answered in Needs You: "Answer in Needs You" goes to its row.
- **The lock** is on by default. It asks when the app opens and after 5 minutes in the background. While it is locked, no link is open and no screen is drawn behind it. A phone with no passcode has no lock.
- **The head's part**: call `PhoneApp.Leave` when the app enters the background, not when it only becomes inactive. The Touch ID or Face ID sheet makes the app inactive too. An iPhone head also covers its windows there with a plain view (`ICoverSurface`), because the app draws no frame before iOS takes the app switcher's picture. `SwitcherCover` takes the view down after a return, when the returned page has been drawn.
- **Dark only.**

`tests/Aw.Sindri.Ui.Phone.Tests` draws each screen at the iPhone Duo's sizes (closed, open, upright) and at the narrowest iPhone width, at normal and at 1.5x text. `ScreenTests` fails on text that is cut, a control outside the screen, a small tap target and a control with no name. `AW_UI_FRAMES=1` writes the pictures.

On the Wall, each pane keeps one line between the session's name and its terminal. It says what a waiting session waits for, then the repo ("Approve Bash? · shop"), from the same `GET /sindri/sessions` read, and is empty otherwise: when nothing waits, when the computer doesn't say what for, after a failed read and on a picture kept while the computer is away. The line is always there, so "Fit to phone" asks the computer for the same rows with and without a question.

### The phone's Accessibility settings

The app follows these while it runs: text size, VoiceOver, light or dark, Increase Contrast (`Tokens.Contrast.axaml` and `Tokens.Light.Contrast.axaml` go over the two
looks: text holds 7:1) and Reduce Motion (the view takes the `reduce-motion` class, which stops a switch's slide; the waiting bar still moves). It does not read Bold Text,
Button Shapes or Reduce Transparency. A selected or typed-in edge is `Brush.SelectedEdge`, the primary colour until Increase Contrast lightens it in dark (`PhoneEdges*.axaml`).
Increase Contrast doesn't reach the terminal, the colours written in `FluentOverrides*.axaml`, or words dimmed by opacity.

### The iPhone head

`src/Sindri/Aw.Sindri.Ui.iOS.Host` starts `PhoneApp` and fills its ports with the iPhone's own parts. It needs a Mac with Xcode and the `ios` workload, so `AgenticWorkflow.slnx` doesn't hold it and a Linux build never sees it. The owner builds it on their own Mac. No GitHub workflow builds it.

```bash
dotnet build src/Sindri/Aw.Sindri.Ui.iOS.Host/Aw.Sindri.Ui.iOS.Host.csproj -c Debug -p:RuntimeIdentifier=iossimulator-arm64
```

- **The key** (`EnclaveKey`): a P-256 key in the Secure Enclave, one for each computer. The app can sign with it and can't read it. The simulator has no Secure Enclave, so there the keychain holds the key.
- **The secrets** (`KeychainLinks`): the trusted fingerprint, the device credential and the install id, one keychain entry for each computer. They stay on this phone. Removing a computer deletes its entry and its key.
- **The computers** (`PhoneFile`): one JSON file without secrets, outside the backup.
- **The lock** (`OwnerCheck`): Face ID, Touch ID or the passcode.
- **Local network**: iOS has no call that says whether it blocks the app, so the "Can't reach" screen names it as one possible cause and opens Settings.
- **Formats with Linux tests** (`Aw.Sindri.Ui.Phone/Storage`): the file, the keychain entry, the ssh form of the public key and of a signature.
- **Public repo**: the bundle id is the placeholder `com.example.sindri`. A release passes `-p:ApplicationId=...`. The repo names no team, certificate or profile.
- **One screen with made-up data**: in a Debug build, `AW_PHONE_FIXTURE=5.1-wrong-password` shows that screen. The names are in `Fixtures/PhoneFixtures.cs`. A name that no screen has leaves the app as it is. `AW_UI_DRIVER=1` starts the UI driver. A Release build compiles neither (`scripts/tests/ios-project.test.sh`).
- **How fast typing is**: `scripts/phone-key-times.sh` taps one key 100 times in the `sindri-mac Duo` simulator, into a pane that runs `cat`. It prints p50 and p95 from the key to the picture and to the paint. It uses the desktop app's probe (`AW_SINDRI_TERMINAL_LATENCY`, `TerminalLatency`). The phone adds a second file, `<file>.frame`, with the times to the picture (`KeyTimes`). Neither file holds the typed text.

### Centralized Mate drawer (Boards PR 8)

`Cmd+Shift+M` (`Ctrl+Shift+M` off macOS) opens and closes the Centralized Mate's drawer from any page, also from inside its own terminal. On macOS the chord is also a native menu item (Mate, Centralized Mate), so AppKit hands it to Sindri. The drawer (`MateDrawerViewModel`, `MateDrawer`, layer `MateLayer` in `ShellView.axaml`) reads `GET /sindri/mate` when it opens: a running Mate shows one live terminal on `claude-code/snd-mate`, a stopped one shows a status card with **Start the Mate** (`POST /sindri/mate/restart`). Closing the drawer cancels its read and its stream (never `CancellationToken.None`) and leaves the Mate running. While the drawer is open, page keys are off (it counts as a layer) and Esc belongs to the terminal. Tests: `MateDrawerTests`.

### Reviews: the Files pane and the updated flags (#5525 R2)

**Files pane.** The review page's diff pane has a folder tree on the left (`ViewModels/Reviews/ReviewFileTree*`: folders first, each A to Z, a folder that holds only one folder runs together with it, a folder folds from its row) and the one scrolling diff on the right. Each file card has a fold button and a Viewed box. A file past the budget starts folded (`ReviewAutoFold`: a file starts open while the files before it hold fewer than 1,500 diff lines; the first file is always open; files in a collapsed group count, a deleted file whose contents are hidden counts 0) and the line above the diff says how many. A Viewed file starts folded and does not count toward the budget. Ticking Viewed folds the card; clearing it leaves the card as it is. A Viewed mark keeps a stamp of the file's status, counts and patch, so a changed file un-checks, including a binary or too-large one. A toggle never deletes the marks of files the diff does not list, and a page whose stored marks could not be read writes none. A folder row's box marks every file under it, or clears them all when they are all marked already; it shows "2/5" while some are. A click on a file row opens its group and the file and moves focus to its header. The diff is still the flat row list of #2776 (`ReviewDiffRows`), so a fold or an unfold replaces only that file's rows. A file's patch is read into hunks only when its lines are first shown (#3802): at open, the files that start open in an expanded group; a folded file when it is unfolded.

**Viewed marks are the viewer's own.** They are the preference `reviewsViewed` in `$AW_SINDRI_HOME/ui/preferences.json`: per PR (`owner/name#N`), each Viewed path with a twelve-character stamp of the file's diff (`ReviewFileFingerprint`). A file whose diff has another stamp the next time the page opens (the author changed that file) reads as not Viewed; a push that leaves the file's diff alone keeps the mark. The newest 200 PRs are kept, 3,000 files each. Sindri holds nothing of them: no ledger or views change.

**Updated flags.** Each Reviews row carries the head commit (`headSha`). The preference `reviewsSeenHeads` holds, per PR, the head the review page last showed (a cached page does not count). A PR the viewer opened whose head differs from that gets a dot on its row and counts in "n updated" on its repo heading; opening the PR at the current head clears both. A PR the viewer never opened is never flagged.

### Reviews: the chat pane, citations and custom buttons (#5525 R3)

**Chat pane.** A right pane beside the review page (`Views/Reviews/ReviewChatPane`, `ViewModels/Reviews/ReviewChatViewModel*`). Its left edge is a drag grip: the width (default 380, 280 to 720) is saved on release in the `reviewsChat.width` preference, and a double-click puts it back to 380. "Start review chat" starts one agent for the PR through the existing `POST /sindri/sessions` (`StartAgentRequest`, repo = the profile repo that matches the PR's repo, prompt = the PR's link and title) and shows that agent's terminal in an `EmbeddedTerminalPane`; there is no new launcher. A PR whose repo is not in the profile says so and starts nothing. The input below the terminal pastes its text and Enter into that terminal.

**Citations.** Cmd+click (Ctrl+click off macOS) on the PR title, a tree file, a file header, a diff line, a CI check or a conversation line adds one bracketed line to the chat input (`ReviewCitations`: `[file src/Sync.cs]`, `[src/Sync.cs:42 new` + "`return x;`" + `]`, `[check ci/build: failing]`, `[comment by sam: "..."]`, `[PR acme/api#7 "Title"]`), text cut to 120 characters. `ReviewCitationTargets.Of` picks the nearest citable data context from the clicked element up.

**Ask another board.** "Ask another board" lists the live agents on the boards (`ListBoards`/`GetBoard`, a card's sessions), pastes the question into the picked agent's terminal and shows the tail of its screen. Asking the Centralized Mate waits on #5656.

**Custom buttons.** The review bar shows the viewer's own buttons (label, shell command or workflow slug), kept in `reviewsChat.actions` (at most 12). "Edit buttons" adds and removes them. A shell button posts to `POST /sindri/reviews/{owner}/{repo}/{number}/action`; Sindri substitutes `{url}`, `{number}`, `{repo}`, `{head}` and `{base}`, each in single quotes, and runs it. A workflow button starts the workflow with those five values as its payload. The result line and the last output lines show under the bar.

**A PR seen before (#6004).** Opening the shown PR again keeps the page. Another PR the server has cached shows at once. Either way a note says it may be old and the newer copy is read behind it. Approve, Request changes, fix tasks, the custom buttons and the chat's Start and Send stay off until a read gives the current head, also while another PR loads and when GitHub can't be reached. A newer read that fails, or that leaving Reviews stopped, keeps the page and offers Reload. A newer read of the same head keeps the chat draft, the folds and the focused line.

**Linear links.** The header's issue chips now also name keys found in the PR title, body and head branch (see `GET /sindri/reviews/{owner}/{repo}/{number}`); each chip opens the issue's sheet.

### The Workshop: a local app's page inside Sindri (#7046)

The palette and System's Workshop link open the page. You type an address, and the app's page shows under it.

- **Addresses.** `LocalAddress` allows `http` and `https` on `localhost`, `127.0.0.1` and `[::1]`. A port alone means `localhost`. The page
  asks it before every navigation: a link, a redirect, a frame and a new window. It cancels any other address and names the site in one line.
  Sindri's own address does not open in the Workshop.
- **Ports.** `IWebEngine` says what to install and opens an `IWebPage`. The tests use `FakeWebEngine`. The desktop head has `SystemWebEngine`,
  the only code that uses `Avalonia.Controls.WebView`. What the page's scripts send is never read.
- **Offscreen.** On Linux the engine draws into a picture, so sheets and the palette lie over the page. `aw-ui-driver screenshot` shows that
  picture black. Use a screen grab for proof.
- **Failures.** The package reports every load on Linux as a success. `GtkPageSignals` listens to WebKitGTK's own `load-failed` signal.
- **Threads.** The UI thread waits for GTK's thread at each pointer move and key, inside the package. So GTK's thread must never wait for the UI
  thread. `GtkPageSignals` answers `decide-policy` on GTK's thread. On Linux nothing subscribes to the package's `NavigationStarted` and
  `NewWindowRequested`: those wait. `tests/ui-checks/workshop-freeze.sh` goes red when they come back.
- **Message boxes.** `alert`, `confirm` and `prompt` get the answer Cancel, and one line says so. `window.open` from a script does
  nothing; a link with a target opens in the same page. A file field opens the computer's file window.
- **End.** The web page leaves the window when you go to another page, hide the window or quit. Then the engine's processes end. A page still
  in the window when it closes can crash the app. When you come back, the last address loads again. Cookies and stored data don't survive this.
- **Needs.** Linux needs WebKitGTK (`libwebkit2gtk-4.1-0` on Ubuntu). Without it the page says so, and the rest of the app works.

### Desktop app bundle and Linux launcher (#6829)

`scripts/install-cs.sh` (via `scripts/lib/install-desktop-app.sh`) packages and installs Sindri as a native desktop application on macOS and Linux:

- **macOS (`Sindri.app`)**: `--publish` builds `<build>/Sindri.app` containing `Contents/Info.plist` (bundle id `dev.sindri.app`, `sindri://` URL scheme), `Contents/PkgInfo`, `Contents/Resources/Sindri.icns`, and `Contents/MacOS/sindri-ui` alongside its native Avalonia/Skia `.dylib` files. `--link` installs `Sindri.app` atomically into `/Applications/Sindri.app` (falling back to `~/Applications/Sindri.app` when `/Applications` isn't writable), writes `LSEnvironment` (`DOTNET_ROOT` and `PATH`) so GUI launches from Spotlight, Finder, or the Dock can start the framework-dependent `sindri` control plane, ad-hoc signs the bundle, and registers it with LaunchServices. Bare `sindri` (`UiLauncher`) launches the sibling `Sindri.app/Contents/MacOS/sindri-ui` on macOS so AppKit loads the bundle's icon and metadata. Clicking the Dock icon or opening a `sindri://` URL while closed-to-tray triggers `AppLifetime.HandleActivation` (`ActivationKind.Reopen` / `ProtocolActivatedEventArgs`) to bring the window back and navigate.
- **Linux (FreeDesktop `.desktop` + hicolor icons)**: `--publish` stages `desktop/{sindri.svg,sindri-128.png,sindri-256.png,sindri-512.png}`. `--link` writes `$AW_STATE_DIR/bin/cs/sindri-desktop` (which exports `DOTNET_ROOT`, `PATH`, and sibling binary env vars and execs `current/sindri-ui`), installs `dev.sindri.app.desktop` under `${XDG_DATA_HOME:-~/.local/share}/applications/` with `StartupWMClass=dev.sindri.app` (matching `X11PlatformOptions.WmClass` in `Composition.Compose`) and `MimeType=x-scheme-handler/sindri;`, and installs the icons under `icons/hicolor/`.
- **Window icon & environment**: `ShellWindow` embeds `Assets/sindri-icon.png` as its `WindowIcon`. `DetachedProcessStarter.Enrich` ensures `DOTNET_ROOT`, `AW_SINDRI_JUDGE`, `AW_PACKETS_BIN`, `AW_UI_EVIDENCE_BIN`, and standard tool directories on `PATH` are present when the GUI app starts `sindri --headless`.
- **Overrides and isolation**: `AW_SINDRI_APP_DIR` overrides the target folder (`AW_SINDRI_APP_DIR=none` skips desktop install). When `AW_STATE_DIR` is set to a scratch location other than `~/.agentic-workflow` and `AW_SINDRI_APP_DIR` is unset, desktop files stay isolated inside `$AW_STATE_DIR` and never touch `/Applications` or `~/.local/share`.

## The Workshop: marking a fault on the running page (issue 7048)

A person presses "Mark a fault", clicks a part of the running app and writes one sentence. The fault becomes a card, or it goes to the agent of a card.

How it is joined to the Workshop's page:

1. `SystemWebPage` implements `Platform/IMarkablePage`: `Run` runs a script and gives its text, `Picture` gives a PNG with a frame round the marked part. An engine that can't answer gives null.
2. The shell makes one `FaultMarkViewModel`, which asks for the page that is open now. `WorkshopPageViewModel.CanMark` is true once the page has arrived.
3. `MarkLayer` lies over the web view. `FaultForm` opens beside the page, so the page gets narrower while a person marks.
4. `WorkshopPageViewModel` calls `End` with one line when the page goes on, loads again, fails, crashes or closes. A page that gives no answer in 2 seconds ends the marking too.

On Linux `GtkPageReads` asks WebKitGTK itself, on GTK's thread, and nothing waits for that thread. The script runs in a script world of its own, so the page's
scripts can't see it or change what it calls. The picture is `webkit_web_view_get_snapshot`, because Avalonia's own render shows the page black.
On macOS and Windows the script goes through the package, and there is no picture yet: macOS needs `takeSnapshot` of WKWebView. Nobody has tried marking there.
The layer needs a web view that draws inside the window. A native child window would cover the layer.

The keyboard marks too. Tab goes to the next part in view, Shift+Tab goes back, Enter takes the part and Esc stops. The form names the part the keyboard is at. When the page puts another part there, the form names that one, and Enter never takes a part that the form didn't name.
Only the parts of the page itself that are in view have a turn: buttons, links, fields, headings, pictures and parts with a test id. A frame counts as no part, and the script looks at the first 2000.

A page can show another view without a load, and the engine says nothing of it. So `FaultMarkViewModel.Follow.cs` asks the page again once a second. Another path or
`#` part ends the marking with the same line as a load. A part that moved takes its outline along. The script looks for the part's id and test id. When it has neither, or another part has the same ones, the point decides. When something else stands there, the outline goes and the form stays.

`PartFrame` draws the frame into the pixels before `PngFile` writes them. It measures in shares of the page, so a display with more pixels gets a wider line at the same
place. A part that is only partly in view has all four sides in the picture. `PagePicture.Of` first asks if the picture shows anything, because a frame would hide a black page.

What keeps the page as it was: the layer takes the pointer, so the page gets no event, and a link leads nowhere. `page-part.js` only reads. It climbs from the
point to the nearest button, link or field, looks into open shadow roots and frames of the same origin, and finds disabled controls too. It never reads the value of a field.

Before the send, the form shows everything that goes along with the sentence:

- The text: the page's path without its query, the part, its text and the window's size. The person can change it.
- The picture, with a button that leaves it out. A picture that is one colour or almost all black is dropped, and the form says so. A press on the picture shows it large over the page.

A text that the person changed stays until it is sent or undone (`FaultMarkViewModel.Draft.cs`). A click on another part keeps it and says so. After Stop,
or when the page goes, the next "Mark a fault" brings it back with its part and picture.

`PageText` takes secrets out before it shortens a text, because half a secret matches no rule. Words from the
page stay short and on their own labelled line.

A second press after a failure makes no second card and tells the agent once: `FaultSender` keeps the card's local key, the kept picture and the request id. A new mark
starts a new one. While a fault is on its way, no other one starts: the pressed button shows it, and the other one is off.
When the agent can't start, the card stays and the form says why. The link of an issue makes that issue's card, as in the add box, and the fault goes under the notes that are there.

`scripts/tests/workshop-page-part.test.sh` runs the script on a small model of a page, without a browser. `tests/ui-checks/workshop-mark.sh` does the whole task on a
real page in a scratch Sindri, with real mouse presses. Its agent is a fake `claude`, and its tmux server is its own. It goes red when the page notices anything, when the picture is not the page, or when a made-up key reaches the card.
