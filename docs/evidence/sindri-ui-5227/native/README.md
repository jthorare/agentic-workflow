# Native Workflows window on macOS

A temporary .NET 10 harness launched SindriApp with Avalonia's desktop platform and a visible ShellWindow on macOS 27.2.1 Arm64. It supplied the same eight synthetic rows as WorkflowsListBoundsFramesTests through FakeSindriApi and opened Workflows. It checked the native window handle, client width, dark theme and visible row labels before capture.

Each PNG shows the live NSWindow's client content rendered at one pixel per logical pixel with RenderTargetBitmap. The display scale was 2. Each adjacent .png.txt contains the window dimensions, theme and SHA-256.

I inspected all four frames. The icons sit to the left of Name, and the headings align with the row values. No controls appear clipped and no text overlaps.

## Eight manual workflows

The failed workflow stays Active. Six rows say Never run. Not scheduled appears under Next run at 1728 px and beside By hand at 1000 px.

![Manual list at 1728 px](manual-1728.png)
![Manual list at 1000 px](manual-1000.png)

## Scheduled and manual workflows

Check build shows Every day, Failed 3m ago and Active. Its 12:30 next run moves beside Every day at 1000 px.

![Mixed list at 1728 px](mixed-1728.png)
![Mixed list at 1000 px](mixed-1000.png)
