using System.Diagnostics;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Desktop;

namespace Aw.Sindri.Ui.Tests.Desktop;

/// <summary>What the detached start hands the child and what it does when the OS refuses (#3643, ideas review).</summary>
[Lane(TestLane.Unit)]
public sealed class DetachedProcessStarterTests
{
    [Fact]
    public void Scrub_drops_the_UI_driver_variables_and_keeps_the_rest()
    {
        var info = new ProcessStartInfo("/bin/sh");
        info.Environment["AW_UI_DRIVER"] = "1";
        info.Environment["AW_UI_DRIVER_DIR"] = "/x";
        info.Environment["AW_STATE_DIR"] = "/s";

        var scrubbed = DetachedProcessStarter.Scrub(info);

        Assert.DoesNotContain(scrubbed.Environment.Keys, static key => key.StartsWith("AW_UI_DRIVER", StringComparison.Ordinal));
        Assert.Equal("/s", scrubbed.Environment["AW_STATE_DIR"]);
    }

    [Fact]
    public void The_log_path_goes_to_the_child_as_AW_START_LOG()
    {
        var info = DetachedProcessStarter.Info(new ProcessLaunch("/x/sindri", ["--headless"], "/h/logs/serve.log", Number: 1));

        Assert.Equal("/h/logs/serve.log", info.Environment["AW_START_LOG"]);
        Assert.Contains("\"$AW_START_LOG\"", info.ArgumentList[1], StringComparison.Ordinal);
        Assert.DoesNotContain("\"$LOG\"", info.ArgumentList[1], StringComparison.Ordinal);
    }

    [Fact]
    public void A_spawn_that_throws_InvalidOperationException_is_a_failed_start_not_a_crash()
    {
        var starter = new DetachedProcessStarter(static _ => throw new InvalidOperationException("the process is gone"));

        var home = Directory.CreateTempSubdirectory("sindri-start-test-").FullName;
        try
        {
            var result = starter.Start(new ProcessLaunch("/x/sindri", ["--headless"], Path.Combine(home, "logs", "serve.log")));

            Assert.True(result.IsError);
        }
        finally
        {
            Directory.Delete(home, recursive: true);
        }
    }

    [Fact]
    public void Enrich_fills_DOTNET_ROOT_sibling_binaries_and_tool_PATH_when_missing()
    {
        var info = new ProcessStartInfo("/bin/sh");
        _ = info.Environment.Remove("DOTNET_ROOT");
        _ = info.Environment.Remove("AW_SINDRI_JUDGE");
        _ = info.Environment.Remove("AW_PACKETS_BIN");
        _ = info.Environment.Remove("AW_UI_EVIDENCE_BIN");
        info.Environment["PATH"] = "/usr/bin:/bin";

        var home = "/users/demo";
        var build = "/users/demo/.agentic-workflow/bin/cs/abc";
        var dirs = new HashSet<string>(StringComparer.Ordinal) { "/users/demo/.dotnet", "/users/demo/.local/bin", "/opt/homebrew/bin" };
        var files = new HashSet<string>(StringComparer.Ordinal)
        {
            "/users/demo/.dotnet/dotnet",
            Path.Combine(build, "judge"),
            Path.Combine(build, "aw-packets"),
            Path.Combine(build, "ui-evidence"),
        };

        var enriched = DetachedProcessStarter.Enrich(info, Path.Combine(build, "sindri"), home, dirs.Contains, files.Contains);

        Assert.Equal("/users/demo/.dotnet", enriched.Environment["DOTNET_ROOT"]);
        Assert.Equal(Path.Combine(build, "judge"), enriched.Environment["AW_SINDRI_JUDGE"]);
        Assert.Equal(Path.Combine(build, "aw-packets"), enriched.Environment["AW_PACKETS_BIN"]);
        Assert.Equal(Path.Combine(build, "ui-evidence"), enriched.Environment["AW_UI_EVIDENCE_BIN"]);
        var pathEntries = enriched.Environment["PATH"]!.Split(Path.PathSeparator);
        Assert.Contains("/users/demo/.local/bin", pathEntries, StringComparer.Ordinal);
        Assert.Contains("/opt/homebrew/bin", pathEntries, StringComparer.Ordinal);
        Assert.Contains("/users/demo/.dotnet", pathEntries, StringComparer.Ordinal);
    }

    [Fact]
    public void Enrich_skips_a_sentinel_only_home_dotnet_dir_and_picks_real_runtime()
    {
        var info = new ProcessStartInfo("/bin/sh");
        _ = info.Environment.Remove("DOTNET_ROOT");
        var home = "/users/demo";
        var dirs = new HashSet<string>(StringComparer.Ordinal) { "/users/demo/.dotnet", "/opt/homebrew/opt/dotnet/libexec/host/fxr" };
        var files = new HashSet<string>(StringComparer.Ordinal) { "/opt/homebrew/opt/dotnet/libexec/dotnet" };

        var enriched = DetachedProcessStarter.Enrich(info, "/opt/build/sindri", home, dirs.Contains, files.Contains);

        Assert.Equal("/opt/homebrew/opt/dotnet/libexec", enriched.Environment["DOTNET_ROOT"]);
    }

    [Fact]
    public void Enrich_never_overwrites_existing_DOTNET_ROOT_or_sibling_variables()
    {
        var info = new ProcessStartInfo("/bin/sh");
        info.Environment["DOTNET_ROOT"] = "/custom/dotnet";
        info.Environment["AW_SINDRI_JUDGE"] = "/custom/judge";
        info.Environment["AW_PACKETS_BIN"] = "/custom/packets";
        info.Environment["AW_UI_EVIDENCE_BIN"] = "/custom/evidence";

        var enriched = DetachedProcessStarter.Enrich(info, "/opt/build/sindri", "/users/demo", static _ => true, static _ => true);

        Assert.Equal("/custom/dotnet", enriched.Environment["DOTNET_ROOT"]);
        Assert.Equal("/custom/judge", enriched.Environment["AW_SINDRI_JUDGE"]);
        Assert.Equal("/custom/packets", enriched.Environment["AW_PACKETS_BIN"]);
        Assert.Equal("/custom/evidence", enriched.Environment["AW_UI_EVIDENCE_BIN"]);
    }

    [Fact]
    [System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
    public void Start_enriches_sibling_binaries_through_a_symlinked_current_build_dir()
    {
        var temp = Directory.CreateTempSubdirectory("sindri-enrich-start-");
        try
        {
            var stamp = Directory.CreateDirectory(Path.Combine(temp.FullName, "bin", "cs", "abc123")).FullName;
            File.WriteAllText(Path.Combine(stamp, "sindri"), "");
            File.WriteAllText(Path.Combine(stamp, "judge"), "");
            File.WriteAllText(Path.Combine(stamp, "aw-packets"), "");
            File.WriteAllText(Path.Combine(stamp, "ui-evidence"), "");
            var current = Path.Combine(temp.FullName, "bin", "cs", "current");
            _ = Directory.CreateSymbolicLink(current, stamp);

            ProcessStartInfo? captured = null;
            var starter = new DetachedProcessStarter(info =>
            {
                captured = info;
                return null;
            });

            _ = starter.Start(new ProcessLaunch(Path.Combine(current, "sindri"), ["--headless"], Path.Combine(temp.FullName, "logs", "serve.log")));

            Assert.NotNull(captured);
            foreach (var (name, file) in new[] { ("AW_SINDRI_JUDGE", "judge"), ("AW_PACKETS_BIN", "aw-packets"), ("AW_UI_EVIDENCE_BIN", "ui-evidence") })
            {
                if (Environment.GetEnvironmentVariable(name) is not { Length: > 0 })
                {
                    Assert.Equal(Path.Combine(stamp, file), captured.Environment[name]);
                }
            }
        }
        finally
        {
            temp.Delete(recursive: true);
        }
    }
}
