# Phone pages

Pages of the phone app that need more than a line in [sindri-ui.md](sindri-ui.md).

## The Projects tab (`Projects/`)

`ProjectsViewModel` reads `GET /sindri/projects?all=true` and keeps one `PhoneProjectSheetViewModel` per project, so typed notes outlive a read, a fold and a dropped link.

The rules for views, groups and health words are the desktop's `ProjectRows`.

Adding a project, removing one and switching auto-triage go through `BiometricGate`. Notes and Hide don't: the version guards them, and `SND-PROJECT-409` shows the newer notes before a second save.

A triage action keeps its client id until Sindri took it, so a second tap never does it twice. `ProjectsTabRegistration` puts the page on the bar.

## The phone's accessibility settings

The phone follows Increase Contrast and Reduce Motion while the app runs. Increase Contrast changes the text, button and border colours.
Selected controls and focused text boxes use a separate edge colour so they stay visible when the button fill darkens.
The app still requests the dark theme. `PhoneSettingsFollowTests` checks both palettes with explicit theme variants.
The terminal, fixed colours in Fluent styles and text dimmed by opacity keep their own rendering.
Reduce Motion stops the switch animation through the `reduce-motion` class. The waiting bar still moves.
