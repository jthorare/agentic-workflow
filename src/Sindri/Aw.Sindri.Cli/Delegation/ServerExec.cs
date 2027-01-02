using Aw.Kernel;
using Aw.Sindri.Cli.Commands;
using Aw.Sindri.Core;

namespace Aw.Sindri.Cli.Delegation;

/// <summary>
/// Hands a command line to 'sindri-server' with execve, so the process keeps its pid, terminal, signals and environment: launchd and the app watch the pid they started, and a session's
/// AW_SINDRI_LAUNCH and AW_SINDRI_ONEOFF reach the verb that must refuse it. It returns only when the server can't run.
/// </summary>
/// <param name="sindri">This program's own path.</param>
/// <param name="environment">Reads an environment variable.</param>
/// <param name="exec">Replaces this process with a program and its arguments; returns the reason when it can't.</param>
internal sealed class ServerExec(string? sindri, Func<string, string?> environment, Func<string, string[], string> exec)
{
    /// <summary>The flag that makes the server run one verb in process and end.</summary>
    internal const string LocalFlag = "--local";

    /// <summary>Hands <paramref name="args"/> over.</summary>
    /// <param name="args">The command line.</param>
    /// <param name="route"><see cref="CliRoute.Daemon"/> or <see cref="CliRoute.Server"/>.</param>
    /// <returns>SND-CLI-004: the server isn't there, has no runtime, or couldn't be run.</returns>
    internal Error Run(string[] args, CliRoute route)
    {
        if (ServerBinary.Find(sindri) is not { } server)
        {
            var folder = sindri is null ? "its own folder" : Path.GetDirectoryName(RealPath.Of(sindri) ?? sindri);
            return SindriErrors.ServerMissing.With($"{ServerBinary.Name} isn't in {folder} (fix: run scripts/install-cs.sh again)");
        }

        if (DotnetRuntime.Problem(server, environment) is { } problem)
        {
            return SindriErrors.ServerMissing.With($"{server} can't start: {problem} (fix: install .NET 10, or set DOTNET_ROOT to the folder that holds it)");
        }

        var reason = exec(server, route == CliRoute.Server ? [LocalFlag, .. args] : args);
        return SindriErrors.ServerMissing.With($"{server} can't be run: {reason} (fix: run scripts/install-cs.sh again)");
    }
}
