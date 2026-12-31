namespace Aw.Hooks.Core.Model;

/// <summary>Zero-payload fail-open telemetry entry written to 'logs/failopen.log'.</summary>
/// <param name="Hook">Hook name or adapter label (e.g. 'codex-adapter').</param>
/// <param name="Cause">Allowlisted fail-open cause token (see <see cref="FailOpenCauses"/>).</param>
/// <param name="Provider">Provider kind.</param>
/// <param name="CallTag">Optional 'AW_HOOK_CALL' tag used to leave a watchdog marker on 'timeout'.</param>
public sealed record FailOpenRecord(string Hook, string Cause, ProviderKind Provider, string? CallTag = null);
