using Aw.Sindri.Core.Sandbox.Plan;
using Aw.Sindri.Infrastructure.Processes;
using Aw.Sindri.Infrastructure.Workflows.DevServer;

namespace Aw.Sindri.Tests.Ledger;

/// <summary>
/// A throwaway Sindri home under the temp directory, deleted on dispose. A Temporal dev server still running on its
/// database is killed first: the server runs detached (setsid), so a test that failed, timed out or never stopped it
/// would leave it running after the run, on a database that no longer exists.
/// </summary>
public sealed class TempHome : IDisposable
{
    public TempHome()
    {
        _ = Directory.CreateDirectory(Path);
    }

    public string Path { get; } = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "aw-sindri-" + System.IO.Path.GetRandomFileName());

    /// <summary>The same directory with no symlink in its path (macOS's temp root is under /var, a link to /private/var), for what compares real paths.</summary>
    public string RealPath => OperatingSystem.IsMacOS() && Path.StartsWith("/var/", StringComparison.Ordinal) ? "/private" + Path : Path;

    public void Dispose()
    {
        try
        {
            // why: Find runs 'ps' over every process on the box, and thousands of homes are disposed in one lane run; a home no server was started on has neither file (#5561)
            if (HadServer())
            {
                foreach (var server in new TemporalDevServer(ChildEnvironment.Start).Find(Path))
                {
                    DevServerProcesses.Signal(ChildEnvironment.Start, server.ProcessId, "KILL");
                }
            }
        }
        finally
        {
            DeleteHomes();
        }
    }

    // The start opens its log under the home before it runs the server, and the server creates the database, so one of the two is there once a server is.
    private bool HadServer() =>
        File.Exists(System.IO.Path.Combine(Path, "logs", SindriTemporal.LogFile)) || File.Exists(System.IO.Path.Combine(Path, SindriTemporal.DatabaseFile));

    private void DeleteHomes()
    {
        try
        {
            // why: a failed process scan must not leave the home on disk (#3262)
            if (Directory.Exists(Path))
            {
                Directory.Delete(Path, recursive: true);
            }
        }
        finally
        {
            // A launch's session home is a sibling of the home (<home>-sessions/<launch>), so deleting the home leaves it.
            var sessions = SessionHomePaths.Sessions(Path);
            if (Directory.Exists(sessions))
            {
                try
                {
                    Directory.Delete(sessions, recursive: true);
                }
                catch (IOException)
                {
                }
                catch (UnauthorizedAccessException)
                {
                }
            }
        }
    }
}
