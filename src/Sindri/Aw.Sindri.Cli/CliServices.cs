using System.Text.Json;
using Aw.Sindri.Cli.Adapters;
using Aw.Sindri.Cli.Delegation;
using Aw.Sindri.Client.Adapters;
using Aw.Sindri.Core.Auth;
using Aw.Sindri.Core.Control;
using Aw.Sindri.Core.Graph;
using Aw.Sindri.Core.Profile;

namespace Aw.Sindri.Cli;

/// <summary>Everything a verb may use, built by hand: no container, so a start costs only what the verb touches. Tests replace a member with a 'with' expression.</summary>
internal sealed record CliServices : IDisposable
{
    /// <summary>Gets the environment.</summary>
    public required Func<string, string?> Environment { get; init; }

    /// <summary>Gets the clock.</summary>
    public required TimeProvider Clock { get; init; }

    /// <summary>Gets the JSON options.</summary>
    public required JsonSerializerOptions Json { get; init; }

    /// <summary>Gets where Sindri's files are.</summary>
    public required ClientPaths Paths { get; init; }

    /// <summary>Gets the one HTTP handler the ping, the calls and the gateway share (<see cref="ControlPlaneHandler"/>).</summary>
    public required HttpMessageHandler Handler { get; init; }

    /// <summary>Gets the probe of the running control plane.</summary>
    public required IControlPlaneProbe Probe { get; init; }

    /// <summary>Gets the launcher of 'sindri-server serve'.</summary>
    public required IControlPlaneLauncher Launcher { get; init; }

    /// <summary>Gets the hand-over to 'sindri-server'.</summary>
    public required ServerExec Server { get; init; }

    /// <summary>Gets the per-start human token.</summary>
    public required IHumanTokenStore Tokens { get; init; }

    /// <summary>Gets the profile file.</summary>
    public required IProfileSource ProfileFile { get; init; }

    /// <summary>Gets the live profile.</summary>
    public required IApprovedProfile Profile { get; init; }

    /// <summary>Gets the repo of a directory.</summary>
    public required IRepoLocator Repos { get; init; }

    /// <summary>Gets the YAML reader of 'wf create|edit --file'.</summary>
    public required IYamlToJson Yaml { get; init; }

    /// <summary>Gets whether a process with that id runs, for 'restart'.</summary>
    public required Func<int, bool> Running { get; init; }

    /// <summary>Gets the launch marker files, for 'wf switch'.</summary>
    public required LaunchMarkers Launches { get; init; }

    /// <summary>Builds the real services.</summary>
    /// <param name="environment">Reads an environment variable.</param>
    /// <param name="clock">The clock.</param>
    /// <param name="server">The hand-over to 'sindri-server'.</param>
    /// <returns>The services; the caller disposes them.</returns>
    public static CliServices Create(Func<string, string?> environment, TimeProvider clock, ServerExec server)
    {
        var json = CliJson.CreateOptions();
        var paths = ClientPaths.From(environment);
        var handler = ControlPlaneHandler.Create();
        var source = new YamlProfileSource(paths, json, () => new BoxLimits(HeavySlots.Count(environment, paths.StateRoot)));
        return new CliServices
        {
            Environment = environment,
            Clock = clock,
            Json = json,
            Paths = paths,
            Handler = handler,
            Probe = new HttpControlPlaneProbe(new FileEndpoint(paths, json), json, handler: handler),
            Launcher = new ServeLauncher(paths, ServerBinary.Find(System.Environment.ProcessPath)),
            Server = server,
            Tokens = new FileHumanToken(paths),
            ProfileFile = source,
            Profile = new LiveApprovedProfile(source, paths.Profile),
            Repos = new GitRepoLocator(),
            Yaml = new YamlToJsonConverter(),
            Running = ProcessLook.Running,
            Launches = new LaunchMarkers(paths.Home),
        };
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        (Probe as IDisposable)?.Dispose();
        Handler.Dispose();
    }
}
