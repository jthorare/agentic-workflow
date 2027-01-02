using Aw.Hooks.Core.Model;

namespace Aw.Hooks.Features.Install;

/// <summary>'aw-hook install': registers the dispatcher in the configuration of one or more agents.</summary>
/// <param name="Providers">The agents to change, in order.</param>
/// <param name="Packs">The hook packs to add or remove; null for the defaults (install) or every pack (uninstall).</param>
/// <param name="TargetDirectory">An agent home to use instead of the person's own, for a separate login; null for their own.</param>
/// <param name="DryRun">Say what would change and write nothing.</param>
/// <param name="Uninstall">Remove the packs' hooks.</param>
public sealed record InstallHooksRequest(
    IReadOnlyList<ProviderKind> Providers,
    IReadOnlyList<string>? Packs,
    string? TargetDirectory,
    bool DryRun,
    bool Uninstall);
