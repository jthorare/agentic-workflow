using Aw.Sindri.Cli;
using Aw.Sindri.Cli.Commands;
using Aw.Sindri.Cli.Delegation;
using Aw.Sindri.Client;
using Aw.Sindri.Client.Adapters;
using Aw.Sindri.Host.Commands;
using Aw.Sindri.Infrastructure;
using Microsoft.Extensions.DependencyInjection;

namespace Aw.Sindri.Tests.Commands;

/// <summary>'sindri' as a person runs it: the command line, and the server's verbs where the command line hands over. The hand-over itself (execve) is ServerExecTests'.</summary>
internal static class SindriProgram
{
    /// <summary>Runs one command line through both programs' verb tables.</summary>
    /// <param name="args">The command line.</param>
    /// <param name="environment">Reads an environment variable.</param>
    /// <param name="clock">The clock.</param>
    /// <param name="server">Changes the server's registrations.</param>
    /// <param name="cli">Changes the command line's services.</param>
    /// <returns>The exit code.</returns>
    internal static Task<int> Run(string[] args, Func<string, string?> environment, TimeProvider clock, Action<IServiceCollection>? server = null, Func<CliServices, CliServices>? cli = null) =>
        CliRoutes.Of(args) == CliRoute.Server
            ? LocalCommandTable.Run([VerbArguments.LocalFlag, .. args], environment, clock, server)
            : CommandTable.Run(args, environment, clock, cli, NoServer(environment));

    /// <summary>The command line's real services over <paramref name="environment"/>, with no server beside them.</summary>
    /// <param name="environment">Reads an environment variable.</param>
    /// <returns>The services.</returns>
    internal static CliServices Services(Func<string, string?> environment) => CliServices.Create(environment, TimeProvider.System, NoServer(environment));

    /// <summary>A hand-over that finds no server.</summary>
    /// <param name="environment">Reads an environment variable.</param>
    /// <returns>The hand-over.</returns>
    internal static ServerExec NoServer(Func<string, string?> environment) => new(sindri: null, environment, static (_, _) => "no server in this test");

    /// <summary>The client's view of the server's settings.</summary>
    /// <param name="settings">The settings.</param>
    /// <returns>The same paths.</returns>
    internal static ClientPaths Paths(this SindriSettings settings) => new(settings.Home, settings.ProfilePath, settings.StateDirectory);
}
