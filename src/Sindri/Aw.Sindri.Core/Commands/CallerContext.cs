using Aw.Kernel.Ids;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Remote;

namespace Aw.Sindri.Core.Commands;

/// <summary>
/// Who is calling, for the command chain and every event the call records (API spec §2.1, §6). The Host fills it from
/// the request's headers; in-process callers (the host, the scheduler, the engine) fill it themselves. The actor is
/// composed here from the class and the client label, never taken from a header.
/// </summary>
/// <param name="Class">The caller class.</param>
/// <param name="Terminal">True only for a human at an interactive terminal.</param>
/// <param name="Actor">The envelope's actor: 'human:cli', 'session:mcp', 'service:host' and the like.</param>
/// <param name="CommandId">This attempt's id; for a service caller, the run's (each command attempt under it gets its
/// own).</param>
/// <param name="CorrelationId">The correlation every event of this call carries.</param>
/// <param name="Repo">The repo a session caller is scoped to (X-Sindri-Repo), or null.</param>
/// <param name="Launch">The launch of the session Sindri itself started (X-Sindri-Launch), or null for an owner-started session, a human or a service.</param>
public sealed record CallerContext(CallerClass Class, bool Terminal, string Actor, CommandId CommandId, CorrelationId CorrelationId, RepoName? Repo, LaunchId? Launch = null)
{
    /// <summary>The Mate's actor: it has the owner's authority and is an agent.</summary>
    public const string MateActor = "human:mate";

    /// <summary>What every human actor starts with ('human:cli', 'human:ui').</summary>
    internal const string HumanPrefix = "human:";

    /// <summary>What every remote actor starts with ('remote:dev_…').</summary>
    internal const string RemotePrefix = "remote:";

    /// <summary>What a paired device's actor starts with; 'remote:pairing', a caller with no device yet, doesn't.</summary>
    internal const string RemoteDevicePrefix = RemotePrefix + DeviceId.Prefix;

    /// <summary>Gets the paired device behind a <see cref="CallerClass.RemoteHuman"/> caller; null for every other caller and for a pairing attempt.</summary>
    public DeviceId? RemoteDevice { get; init; }

    /// <summary>True only when Host.Auth verified this request as the Centralized Mate on <c lang="text">/sindri/mate/mcp</c>; never set from a header. Grants full owner capabilities across repos without <c lang="text">X-Sindri-Repo</c>.</summary>
    public bool IsMate { get; init; }

    /// <summary>True when the request carried this start's token: its sender can read Sindri's home, so it is not inside a sandbox (every sandbox denies that home). False means Sindri can't tell.</summary>
    public bool HoldsHomeToken { get; init; }

    /// <summary>A caller over HTTP: the actor from the class and the label; the terminal flag is honoured only for a human, and a human never carries a launch.</summary>
    /// <param name="caller">What the caller headers say.</param>
    /// <param name="ids">The id port, for this attempt's command and correlation ids.</param>
    /// <returns>The context.</returns>
    public static CallerContext Http(HttpCaller caller, IIdGenerator ids)
    {
        ArgumentNullException.ThrowIfNull(caller);
        var human = caller.Class == CallerClass.Human;
        var launch = human ? null : caller.Launch;
        return new CallerContext(human ? CallerClass.Human : CallerClass.Session, human && caller.Terminal, ActorOf(caller.Class, caller.Client, launch), ids.New<CommandId>(), ids.New<CorrelationId>(), caller.Repo, launch);
    }

    /// <summary>The actor an HTTP caller of <paramref name="caller"/> labelled <paramref name="client"/> is: 'human:prover', 'session:mcp' and the like; a session Sindri launched is 'session:launch:&lt;launch id&gt;', so two launched sessions can be told apart.</summary>
    /// <param name="caller">Human, else a session.</param>
    /// <param name="client">The X-Sindri-Client label.</param>
    /// <param name="launch">The launch of a session Sindri started, or null (ignored for a human).</param>
    /// <returns>The actor.</returns>
    public static string ActorOf(CallerClass caller, ClientLabel client, LaunchId? launch = null) =>
        caller == CallerClass.Human ? HumanPrefix + HumanLabel(client)
        : launch is { } started ? "session:launch:" + started.Value
        : "session:" + SessionLabel(client);

    /// <summary>An in-process caller, 'service:&lt;name&gt;'.</summary>
    /// <param name="name">The service, for example 'host' or 'heartbeat'.</param>
    /// <param name="ids">The id port, for this run's command and correlation ids.</param>
    /// <returns>The context.</returns>
    public static CallerContext Service(string name, IIdGenerator ids) =>
        new(CallerClass.Service, Terminal: false, "service:" + name, ids.New<CommandId>(), ids.New<CorrelationId>(), Repo: null);

    /// <summary>A caller on the remote port: 'remote:&lt;device id&gt;' for a paired device, 'remote:pairing' for the one request that has no device yet.</summary>
    /// <param name="device">The paired device, or null for a pairing attempt.</param>
    /// <param name="ids">The id port, for this attempt's command and correlation ids.</param>
    /// <returns>The context.</returns>
    public static CallerContext Remote(DeviceId? device, IIdGenerator ids) =>
        new(CallerClass.RemoteHuman, Terminal: false, RemotePrefix + (device?.Value ?? "pairing"), ids.New<CommandId>(), ids.New<CorrelationId>(), Repo: null) { RemoteDevice = device };

    private static string HumanLabel(ClientLabel client) => client switch
    {
        ClientLabel.Cli => "cli",
        ClientLabel.Ui => "ui",
        ClientLabel.Prover => "prover",
        ClientLabel.None or ClientLabel.Mcp => "http",
        _ => "http",
    };

    private static string SessionLabel(ClientLabel client) => client switch
    {
        ClientLabel.Cli => "cli",
        ClientLabel.Mcp => "mcp",
        ClientLabel.None or ClientLabel.Ui or ClientLabel.Prover => "http",
        _ => "http",
    };
}
