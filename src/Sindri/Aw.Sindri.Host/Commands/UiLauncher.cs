using System.Diagnostics;
using System.Globalization;
using Aw.Kernel.Data;

namespace Aw.Sindri.Host.Commands;

/// <summary>
/// Bare 'sindri' opens the Sindri app (docs/csharp/sindri-ui.md): the 'sindri-ui' binary next to this one (or inside the
/// sibling Sindri.app bundle on macOS so AppKit loads its icon and Info.plist), or the one AW_SINDRI_UI names. It starts
/// through /bin/sh with exec and nohup, so it outlives this command and its terminal and keeps none of its pipes. What
/// happened is the summary's ui line; it never changes the exit code. 'sindri --headless' doesn't call it.
/// </summary>
internal static class UiLauncher
{
    internal const string Variable = "AW_SINDRI_UI";

    internal static string Locate(Func<string, string?> environment, string baseDirectory) =>
        Locate(environment, baseDirectory, OperatingSystem.IsMacOS(), File.Exists, Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));

    internal static string Locate(Func<string, string?> environment, string baseDirectory, bool isMacOs, Func<string, bool> fileExists, string? userHome = null)
    {
        if (environment(Variable) is { Length: > 0 } path)
        {
            return path;
        }

        if (isMacOs)
        {
            if (InstalledMacBundle(environment, baseDirectory, userHome, fileExists) is { } installed)
            {
                return installed;
            }

            var bundled = Path.Combine(baseDirectory, "Sindri.app", "Contents", "MacOS", "sindri-ui");
            if (fileExists(bundled))
            {
                return bundled;
            }
        }

        return Path.Combine(baseDirectory, "sindri-ui");
    }

    // When bare 'sindri' runs from the linked install (bin/cs/current), launch the signed installed Sindri.app so macOS keeps
    // one Dock icon that survives build prunes; a scratch/unlinked build still uses its own sibling Sindri.app.
    private static string? InstalledMacBundle(Func<string, string?> environment, string baseDirectory, string? userHome, Func<string, bool> fileExists)
    {
        var appDir = environment("AW_SINDRI_APP_DIR");
        if (string.Equals(appDir, "none", StringComparison.Ordinal))
        {
            return null;
        }

        if (StateDir(environment, userHome) is not { } state || !IsLinkedCurrentBuild(state, baseDirectory))
        {
            return null;
        }

        var roots = MacAppRoots(appDir, state, userHome);
        foreach (var root in roots)
        {
            var candidate = Path.Combine(root, "Sindri.app", "Contents", "MacOS", "sindri-ui");
            if (fileExists(candidate))
            {
                return candidate;
            }
        }

        return null;
    }

    private static string[] MacAppRoots(string? appDir, string state, string? userHome)
    {
        if (appDir is { Length: > 0 })
        {
            return [appDir];
        }

        var defaultState = userHome is { Length: > 0 } home ? Path.Combine(home, ".agentic-workflow") : null;
        var isCustomState = defaultState is null || !string.Equals(
            Path.TrimEndingDirectorySeparator(state),
            Path.TrimEndingDirectorySeparator(defaultState),
            StringComparison.Ordinal);
        if (isCustomState)
        {
            return [Path.Combine(state, "Applications")];
        }

        return userHome is { Length: > 0 } h ? ["/Applications", Path.Combine(h, "Applications")] : ["/Applications"];
    }

    private static string? StateDir(Func<string, string?> environment, string? userHome) =>
        environment("AW_STATE_DIR") is { Length: > 0 } custom ? custom
        : userHome is { Length: > 0 } home ? Path.Combine(home, ".agentic-workflow")
        : null;

    private static bool IsLinkedCurrentBuild(string state, string baseDirectory)
    {
        var current = Path.Combine(state, "bin", "cs", "current");
        try
        {
            var resolvedCurrent = ResolveRealDirectory(current);
            var resolvedBase = ResolveRealDirectory(baseDirectory);
            return resolvedCurrent is not null
                && resolvedBase is not null
                && string.Equals(resolvedBase, resolvedCurrent, StringComparison.Ordinal);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            return false;
        }
    }

    // Resolves symlinks across ancestor segments as well as the final segment (e.g. macOS /tmp -> /private/tmp).
    private static string? ResolveRealDirectory(string path)
    {
        var full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        if (!Directory.Exists(full))
        {
            return null;
        }

        var resolved = Directory.ResolveLinkTarget(full, returnFinalTarget: true)?.FullName ?? full;
        var stack = new Stack<string>();
        var cursor = Path.TrimEndingDirectorySeparator(Path.GetFullPath(resolved));
        while (Path.GetDirectoryName(cursor) is { Length: > 0 } parent && !string.Equals(parent, cursor, StringComparison.Ordinal))
        {
            var target = Directory.ResolveLinkTarget(cursor, returnFinalTarget: true)?.FullName;
            if (target is not null && !string.Equals(Path.TrimEndingDirectorySeparator(target), cursor, StringComparison.Ordinal))
            {
                cursor = Path.TrimEndingDirectorySeparator(Path.GetFullPath(target));
                continue;
            }

            stack.Push(Path.GetFileName(cursor));
            cursor = parent;
        }

        var result = cursor;
        while (stack.Count > 0)
        {
            result = Path.Combine(result, stack.Pop());
        }

        return Path.TrimEndingDirectorySeparator(result);
    }

    internal static string Open(string location)
    {
        // A relative path is resolved here, where it is checked: exec would otherwise search PATH for it.
        var path = Path.TrimEndingDirectorySeparator(Path.GetFullPath(location));
        if (OperatingSystem.IsMacOS() && path.EndsWith(".app", StringComparison.OrdinalIgnoreCase) && Directory.Exists(path))
        {
            var bundled = Path.Combine(path, "Contents", "MacOS", "sindri-ui");
            if (File.Exists(bundled))
            {
                path = bundled;
            }
        }

        if (!File.Exists(path))
        {
            return $"not found at {path} (fix: publish Aw.Sindri.Ui.Desktop next to sindri, or set {Variable}); use sindri status";
        }

        if (!ExecutableFiles.IsExecutable(path))
        {
            return $"not executable at {path} (fix: chmod +x it, or publish Aw.Sindri.Ui.Desktop next to sindri); use sindri status";
        }

        try
        {
            using var process = Process.Start(Composition.StartChild("/bin/sh", ["-c", "exec nohup \"$0\" </dev/null >/dev/null 2>&1", path]));
            return process is null
                ? "couldn't start /bin/sh; use sindri status"
                : string.Create(CultureInfo.InvariantCulture, $"opened ({Path.GetFileName(path)}, pid {process.Id})");
        }
        catch (System.ComponentModel.Win32Exception e)
        {
            return $"couldn't start {path}: {e.Message}; use sindri status";
        }
    }
}
