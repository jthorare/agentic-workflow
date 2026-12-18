# Workflows on macOS

The native run used commit f76b814d9d4eed9d6065fc0e8f4305450d38f701, src tree 745558a6714c0dcd2c69cd9975ce5c76d07b016a.
The temporary harness referenced Aw.Sindri.Ui.Testing from that checkout. It opened SindriApp and ShellWindow with FakeSindriApi, an in-memory store and a fixed clock.
RenderTargetBitmap captured the visible dark NSWindow content at logical size. The desktop manifest has no Workflows mockup. The visual target was issue #5227.

- Manual shows one failure, one success and six workflows with empty history.
- Mixed makes the failed workflow scheduled and drops recent history from the last row. Both lists leave lastRun null.
- Runs opens morning-check with the list-three API fixture and scrolls RunRows into view. Duration has an empty cell in this fixture. The measurement uses its control origin and the leading glyph for Result.

At both widths the headings matched every row origin. The list checks cover visible controls with positive bounds, clipping ancestors, sibling overlap and text fit. Run checks cover the three rows, text fit and overlap, clipping ancestors and all five column origins. Visual inspection found no clipped controls or overlapping labels in either table.

See [geometry.txt](geometry.txt) for the native log extract in manual, mixed and runs order. Each pair starts at 1728 px. SHA256SUMS covers all six frames.
