# Context → Map on macOS

The first two lines of [native.txt](native.txt) identify the tested commit and its UI source tree. The DLL hash matched the copy loaded by the temporary harness. It opened the product ShellWindow with in-memory preferences and the synthetic ConceptColumnsFramesTests fixture. Avalonia rendered the live NSWindow at one pixel per logical unit, with a 2× display scale.

[1000 × 900](focused-1000.png) and [1728 × 900](focused-1728.png) show Refunds focused. [Before focus](context-1728.png) shows the same columns. Each row received Tab-style focus. The harness checked text layout, intersections and control bounds, then resized the focused row in both directions.

The original focus outline painted over the first antialiased pixels of the empty pin explanation at y=329. Four pixels of top padding leave y=330–332 clear. The lettering starts at y=333 and matches the unfocused render.

The harness opened each bound tooltip through ToolTip.SetIsOpen and rendered the popup separately. [Billing](tip-billing-1000.png), [Refunds](tip-refunds-1000.png), [the long name](tip-auth-1000.png) and [Alerts](tip-alerts-1000.png) produced identical PNGs at both widths. This checks displayed content and accessibility help. It does not measure physical hover timing or popup placement.
