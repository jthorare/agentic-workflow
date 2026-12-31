using Aw.Sindri.Core.Control;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Infrastructure.Sandbox;

namespace Aw.Sindri.Infrastructure.Confinement;

/// <summary>What the sandbox step reads besides the plan.</summary>
/// <param name="SystemdRun">The systemd-run program (AW_SANDBOX_SYSTEMD_RUN or <c lang="text">systemd-run</c>).</param>
/// <param name="Box">The box's RAM and cores.</param>
/// <param name="SindriHome">The real AW_SINDRI_HOME the session home sits beside.</param>
/// <param name="LaunchSecretsDirectory">The launcher's directory of per-launch secret files: a launch's file is moved from there into its session home.</param>
/// <param name="Control">The running control plane's endpoint record (control.json's content), or null when it is not known.</param>
internal sealed record SandboxLaunchOptions(string SystemdRun, BoxFacts Box, string SindriHome, string LaunchSecretsDirectory, Func<ControlEndpoint?> Control)
{
    internal Func<string, int?> ProxyPort { get; init; } = static _ => null;

    /// <summary>Gets the launcher's <c lang="text">launch/</c> directory, where it stages the launch's MCP config until the session home exists (default: the folder of <c lang="text">LaunchSecretsDirectory</c>).</summary>
    public string LaunchDirectory { get; init; } = Path.GetDirectoryName(LaunchSecretsDirectory) ?? LaunchSecretsDirectory;

    /// <summary>Gets the scope wrapper; null is the systemd scope.</summary>
    public Func<LaunchId, ScopeLimits, IReadOnlyList<string>, IReadOnlyList<string>>? Scope { get; init; }

    /// <summary>Gets the unit name of a launch; null is the systemd unit.</summary>
    public Func<LaunchId, string>? UnitFor { get; init; }
}
