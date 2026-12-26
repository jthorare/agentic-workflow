using Aw.Sindri.Host.Commands;

namespace Aw.Sindri.Tests.Commands;

public sealed class UiLauncherTests
{
    [Fact, Trait("Lane", "unit")]
    public void The_app_is_found_next_to_the_sindri_binary_by_default() =>
        Assert.Equal(Path.Combine("/opt/aw", "sindri-ui"), UiLauncher.Locate(_ => null, "/opt/aw"));

    [Fact, Trait("Lane", "unit")]
    public void AW_SINDRI_UI_names_another_app_binary() =>
        Assert.Equal("/elsewhere/sindri-ui", UiLauncher.Locate(n => n == UiLauncher.Variable ? "/elsewhere/sindri-ui" : null, "/opt/aw"));

    [Fact, Trait("Lane", "unit")]
    public void On_macos_the_sibling_app_bundle_executable_wins_over_bare_sindri_ui()
    {
        var bundled = Path.Combine("/opt/aw", "Sindri.app", "Contents", "MacOS", "sindri-ui");

        Assert.Equal(bundled, UiLauncher.Locate(_ => null, "/opt/aw", isMacOs: true, path => string.Equals(path, bundled, StringComparison.Ordinal)));
    }

    [Fact, Trait("Lane", "unit")]
    public void On_linux_the_bare_sindri_ui_is_chosen_even_if_an_app_bundle_exists() =>
        Assert.Equal(Path.Combine("/opt/aw", "sindri-ui"), UiLauncher.Locate(_ => null, "/opt/aw", isMacOs: false, _ => true));

    [Fact, Trait("Lane", "unit")]
    public void AW_SINDRI_UI_still_wins_over_a_sibling_app_bundle_on_macos() =>
        Assert.Equal("/custom/sindri-ui", UiLauncher.Locate(n => n == UiLauncher.Variable ? "/custom/sindri-ui" : null, "/opt/aw", isMacOs: true, _ => true));

    [Fact, Trait("Lane", "integration")]
    [System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
    public void On_macos_a_linked_current_build_prefers_the_installed_Sindri_app_and_honors_guards()
    {
        var temp = Directory.CreateTempSubdirectory("sindri-uilauncher-");
        try
        {
            var realState = Directory.CreateDirectory(Path.Combine(temp.FullName, "real-state")).FullName;
            var linkState = Path.Combine(temp.FullName, "link-state");
            _ = Directory.CreateSymbolicLink(linkState, realState);
            var stamp = Directory.CreateDirectory(Path.Combine(realState, "bin", "cs", "abc123")).FullName;
            var otherStamp = Directory.CreateDirectory(Path.Combine(realState, "bin", "cs", "other999")).FullName;
            _ = Directory.CreateSymbolicLink(Path.Combine(realState, "bin", "cs", "current"), stamp);

            var customApps = Path.Combine(temp.FullName, "apps");
            var customAppExe = Path.Combine(customApps, "Sindri.app", "Contents", "MacOS", "sindri-ui");
            var isolatedAppExe = Path.Combine(linkState, "Applications", "Sindri.app", "Contents", "MacOS", "sindri-ui");
            var systemAppExe = Path.Combine("/Applications", "Sindri.app", "Contents", "MacOS", "sindri-ui");
            var siblingExe = Path.Combine(stamp, "Sindri.app", "Contents", "MacOS", "sindri-ui");
            var otherSiblingExe = Path.Combine(otherStamp, "Sindri.app", "Contents", "MacOS", "sindri-ui");

            Assert.Equal(customAppExe, UiLauncher.Locate(EnvOf(linkState, customApps), stamp, isMacOs: true, ExistsOf(customAppExe, siblingExe), temp.FullName));
            Assert.Equal(siblingExe, UiLauncher.Locate(EnvOf(linkState, "none"), stamp, isMacOs: true, ExistsOf(systemAppExe, siblingExe), temp.FullName));
            Assert.Equal(otherSiblingExe, UiLauncher.Locate(EnvOf(linkState, customApps), otherStamp, isMacOs: true, ExistsOf(customAppExe, otherSiblingExe), temp.FullName));
            Assert.Equal(isolatedAppExe, UiLauncher.Locate(EnvOf(linkState, appDir: null), stamp, isMacOs: true, ExistsOf(systemAppExe, isolatedAppExe), temp.FullName));
            Assert.Equal(siblingExe, UiLauncher.Locate(EnvOf(linkState, appDir: null), stamp, isMacOs: true, ExistsOf(systemAppExe, siblingExe), temp.FullName));
        }
        finally
        {
            temp.Delete(recursive: true);
        }
    }

    private static Func<string, string?> EnvOf(string stateDir, string? appDir) => name => name switch
    {
        "AW_STATE_DIR" => stateDir,
        "AW_SINDRI_APP_DIR" => appDir,
        _ => null,
    };

    private static Func<string, bool> ExistsOf(params string[] paths) =>
        path => paths.Contains(path, StringComparer.Ordinal);

    [Fact, Trait("Lane", "integration")]
    [System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
    public void A_macos_app_bundle_path_with_a_trailing_slash_opens_its_executable()
    {
        if (!OperatingSystem.IsMacOS())
        {
            return;
        }

        var temp = Directory.CreateTempSubdirectory("sindri-bundle-open-");
        try
        {
            var macOs = Directory.CreateDirectory(Path.Combine(temp.FullName, "Sindri.app", "Contents", "MacOS")).FullName;
            var exe = Path.Combine(macOs, "sindri-ui");
            File.WriteAllText(exe, "#!/bin/sh\nexit 0\n");
            File.SetUnixFileMode(exe, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);

            var line = UiLauncher.Open(Path.Combine(temp.FullName, "Sindri.app") + Path.DirectorySeparatorChar);

            Assert.Matches(@"^opened \(sindri-ui, pid \d+\)$", line);
        }
        finally
        {
            temp.Delete(recursive: true);
        }
    }

    [Fact, Trait("Lane", "unit")]
    public void A_missing_app_says_where_it_looked_and_the_fix()
    {
        var line = UiLauncher.Open("/nonexistent/sindri-ui");

        Assert.Equal("not found at /nonexistent/sindri-ui (fix: publish Aw.Sindri.Ui.Desktop next to sindri, or set AW_SINDRI_UI); use sindri status", line);
    }

    [Fact, Trait("Lane", "integration")]
    public void An_app_that_exists_is_started_detached_and_named_with_its_pid()
    {
        var line = UiLauncher.Open("/usr/bin/true");

        Assert.Matches(@"^opened \(true, pid \d+\)$", line);
    }

    [Fact, Trait("Lane", "unit")]
    public void A_relative_path_is_resolved_against_the_working_directory_before_anything_runs()
    {
        var line = UiLauncher.Open("no-such-dir/sindri-ui");

        Assert.StartsWith($"not found at {Path.GetFullPath("no-such-dir/sindri-ui")} ", line, StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "integration")]
    [System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
    public void A_file_that_isnt_executable_is_named_with_the_fix()
    {
        var dir = Directory.CreateTempSubdirectory("sindri-ui-").FullName;
        try
        {
            var file = Path.Combine(dir, "sindri-ui");
            File.WriteAllText(file, "not a program");
            File.SetUnixFileMode(file, UnixFileMode.UserRead | UnixFileMode.UserWrite);

            var line = UiLauncher.Open(file);

            Assert.StartsWith($"not executable at {file} (fix: ", line, StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Fact, Trait("Lane", "unit")]
    public void Headless_has_no_opener_and_bare_sindri_opens_the_located_app()
    {
        Assert.Null(CommandTable.UiOpener(headless: true, _ => "/nonexistent/sindri-ui"));

        var open = CommandTable.UiOpener(headless: false, n => n == UiLauncher.Variable ? "/nonexistent/sindri-ui" : null);

        Assert.NotNull(open);
        Assert.StartsWith("not found at /nonexistent/sindri-ui ", open(), StringComparison.Ordinal);
    }
}
