namespace Aw.Architecture.Tests;

/// <summary>
/// The registry of every Aw.* production project the architecture rules cover (spec §4b.1). One line per project (its
/// project name; a Host that renames its binary with &lt;AssemblyName&gt; is still listed as Aw.&lt;Pkg&gt;.Host),
/// plus one ProjectReference per project in Aw.Architecture.Tests.csproj. /new-package appends both for each project
/// it generates (Core, Features, Infrastructure, Host, or Core and App in the small shape). RegistryTests fails when a
/// production project in AgenticWorkflow.slnx is missing here (ARCH-REG-001) or a line here doesn't load (ARCH-REG-002).
/// </summary>
internal static class Packages
{
    /// <summary>Project names, one per production project.</summary>
    public static IReadOnlyList<string> Production { get; } =
    [
        "Aw.Kernel",
        "Aw.Kernel.Data",
        "Aw.Kernel.Platform",
        "Aw.Kernel.Telemetry",
        "Aw.UiDriver.Core",
        "Aw.UiDriver.Avalonia",
        "Aw.UiDriver.Cli",
        "Aw.Packets.Core",
        "Aw.Packets.App",
        "Aw.Readiness.Core",
        "Aw.Readiness.App",
        "Aw.Redaction",
        "Aw.Scrub",
        "Aw.Judge.Core",
        "Aw.Judge.Features",
        "Aw.Judge.Imaging",
        "Aw.Judge.Infrastructure",
        "Aw.Judge.Host",
        "Aw.Evidence.Core",
        "Aw.Evidence.Features",
        "Aw.Evidence.Infrastructure",
        "Aw.Evidence.Host",
        "Aw.BugFix.Core",
        "Aw.BugFix.Features",
        "Aw.BugFix.Infrastructure",
        "Aw.BugFix.Host",
        "Aw.Sindri.Contracts",
        "Aw.Hooks.Core",
        "Aw.Hooks.Features",
        "Aw.Hooks.Infrastructure",
        "Aw.Hooks.Host",
        "Aw.Sindri.Core",
        "Aw.Sindri.Features",
        "Aw.Sindri.Infrastructure",
        "Aw.Sindri.Client",
        "Aw.Sindri.Cli",
        "Aw.Sindri.Host",
        "Aw.Sindri.Ui",
        "Aw.Sindri.Ui.Desktop",
        "Aw.Sindri.Ui.Phone",
        "Aw.Context.Core",
        "Aw.Context.Features",
        "Aw.Context.Infrastructure",
        "Aw.Sindri.Workflows",
        "Aw.Meta.Core",
        "Aw.Meta.Features",
        "Aw.Meta.Infrastructure",
        "Aw.Meta.Host",
        "Aw.Forge.Core",
        "Aw.Forge.Infrastructure",
        "Aw.Forge.Host",
        "Aw.CodeIndex.Core",
        "Aw.CodeIndex.Features",
        "Aw.CodeIndex.Infrastructure",
        "Aw.Connectors.Core",
        "Aw.Connectors.Features",
        "Aw.Connectors.Infrastructure",
        "Aw.Embeddings",
        "Aw.Sindri.Toolkit",
        "Aw.Sindri.CodeRunner",
        "Aw.Transcripts.Core",
        "Aw.Transcripts.Features",
        "Aw.Transcripts.Infrastructure",
        "Aw.RemoteLink.Core",
        "Aw.RemoteLink.Features",
        "Aw.RemoteLink.Infrastructure",
        "Aw.Workshop.Core",
        "Aw.Workshop.Features",
        "Aw.Workshop.Infrastructure",
    ];

    /// <summary>
    /// The registered projects that are deliberately unshaped (no Core/Features/Infrastructure/Host layers): the Sindri UI
    /// (spec §4a "UI"), its platform heads, the wire contract, the Code node's runner process, the secret scan, and the command line with the client library it shares with the server. Only the global rules cover them. Declared,
    /// not inferred, so a misnamed project inside a shaped root (Aw.Sindri.Engine) still fails ARCH-PLACE-001; ARCH-REG-003
    /// fails a registered project that is neither tier 0, a layer project nor listed here.
    /// </summary>
    public static IReadOnlyList<string> Unshaped { get; } = ["Aw.Sindri.Ui", "Aw.Sindri.Ui.Desktop", "Aw.Sindri.Ui.Phone", "Aw.UiDriver.Avalonia", "Aw.UiDriver.Cli", "Aw.Sindri.Toolkit", "Aw.Sindri.CodeRunner", "Aw.Sindri.Contracts", "Aw.Scrub", "Aw.Sindri.Client", "Aw.Sindri.Cli"];
}
