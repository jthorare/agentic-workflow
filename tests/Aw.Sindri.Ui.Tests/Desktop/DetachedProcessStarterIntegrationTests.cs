using System.Diagnostics;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Desktop;

namespace Aw.Sindri.Ui.Tests.Desktop;

/// <summary>Filesystem-backed integration tests for <see cref="DetachedProcessStarter"/> enrichment through <see cref="DetachedProcessStarter.Start"/>.</summary>
[Lane(TestLane.Integration)]
public sealed class DetachedProcessStarterIntegrationTests
{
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
