# Connections on macOS (#5223)

At [1728 x 900](connections-1728.png), all five cards share one action line. At [1000 x 900](connections-1000.png), Google and Spotify wrap together onto a second line.
In both frames, Custom connection sits beside the count. Replace token aligns with Add token, with "Not used yet" above them.
Both overflow buttons remain visible. Visual inspection found no clipped controls or overlapping text.

## Capture

A temporary .NET 10.0.14 harness used Avalonia 12.1.4 on macOS 27.2.1 arm64 with the UI from `52a508cd1d`.

1. Start `SindriApp` with `UsePlatformDetect()` and `WithInterFont()`. Use the in-memory ports from `FrameHost`.
2. Seed `FakeSindriApi` with synthetic REST accounts `github:work` and `linear:work` as in `ConnectionsLayoutFramesTests`.
3. Show the real `ShellWindow` in dark mode, navigate to Connections and wait for two accounts.
4. Set the client size to each size above. Verify the native handle reports `NSWindow`, dark mode is active and five tiles have rendered.
5. Check the visible text bounds within each tile for overlap. Save the client area with `RenderTargetBitmap.Render(window)` at 96 DPI.
