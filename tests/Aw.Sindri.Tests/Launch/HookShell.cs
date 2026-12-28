using System.Diagnostics;
using Aw.Sindri.Core.Launch;

namespace Aw.Sindri.Tests.Launch;

/// <summary>Runs a session's hook command in a real 'sh', as the agents do.</summary>
internal static class HookShell
{
    /// <summary>What the command prints; a command that doesn't exit 0 fails the test.</summary>
    public static async Task<string> Run(string command, string home, LaunchId launch, string? resultFile, string stdin, CancellationToken cancellationToken)
    {
        var start = new ProcessStartInfo("/bin/sh") { RedirectStandardInput = true, RedirectStandardOutput = true, UseShellExecute = false };
        start.ArgumentList.Add("-c");
        start.ArgumentList.Add(command);
        start.Environment["AW_SINDRI_HOME"] = home;
        start.Environment["AW_SINDRI_LAUNCH"] = launch.Value;
        start.Environment["AW_RESULT_FILE"] = resultFile;
        using var process = Process.Start(start) ?? throw new InvalidOperationException("sh did not start");
        try
        {
            await process.StandardInput.WriteAsync(stdin.AsMemory(), cancellationToken);
            process.StandardInput.Close();
        }
        catch (IOException)
        {
            // a hook that has nothing to say may exit before it reads
        }

        var said = await process.StandardOutput.ReadToEndAsync(cancellationToken);
        await process.WaitForExitAsync(cancellationToken);
        Assert.Equal(0, process.ExitCode);
        return said;
    }
}
