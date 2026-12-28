namespace Aw.Sindri.Core.Sandbox.Plan;

/// <summary>What the host tells the pure builder (Core reads no environment): the Host or the adapter fills it from the box.</summary>
/// <param name="Home">The owner's home directory.</param>
/// <param name="StateDir">AW_STATE_DIR (default ~/.agentic-workflow).</param>
/// <param name="SindriHome">The real AW_SINDRI_HOME as the control plane has it (default $AW_STATE_DIR/sindri-app); a launch sees its session home instead (spec §3.1, rev 7).</param>
/// <param name="CsBinDir">The installed C# binaries' stamp directory, $AW_STATE_DIR/bin/cs/&lt;stamp&gt;, with bin/cs/current already resolved by the host (Core touches no file system); empty when none is installed.</param>
/// <param name="Uid">The owner's user id.</param>
/// <param name="TotalMemoryBytes">The box's RAM.</param>
/// <param name="CpuCores">The number of cores.</param>
/// <param name="IsMacOs">True on macOS (adds the keychain deny).</param>
/// <param name="Environment">The host environment the allowlist copies from (PATH, LANG, TERM, ...); other names are never read.</param>
/// <param name="OtherHomes">Other users' home directories to deny, found by the adapter.</param>
/// <param name="InstalledHooks">The owner hooks installed for the target agent (their 'aw:' tags); null means the inventory itself. No adapter fills it yet (#4712), so the plan lists the inventory.</param>
/// <param name="BinaryLinks">The agent binaries on the sandbox PATH that are symlinks, as the host resolved them: the PATH entry's file mapped to its real path; null or empty when none is a link.</param>
public sealed record SandboxHostFacts(
    string Home,
    string StateDir,
    string SindriHome,
    string CsBinDir,
    int Uid,
    long TotalMemoryBytes,
    int CpuCores,
    bool IsMacOs,
    IReadOnlyDictionary<string, string> Environment,
    IReadOnlyList<string> OtherHomes,
    IReadOnlyList<string>? InstalledHooks = null,
    IReadOnlyDictionary<string, string>? BinaryLinks = null)
{
    /// <summary>Null, or the host's listing of a directory (the names of its entries, empty when it can't be read), which the builder walks to keep a Step's writable paths out of a denied Sindri home; null keeps every denied path denied whole.</summary>
    public Func<string, IReadOnlyList<string>>? DirectoryEntries { get; init; }

    /// <summary>Null, or the real live profile file (absolute): AW_SINDRI_PROFILE, else &lt;SindriHome&gt;/profile/profile.yaml. The plan binds its folder read-only so the CLI inside reads the profile in process; null binds nothing.</summary>
    public string? ProfilePath { get; init; }

    /// <summary>Null, or the host's answer to where a path really is: every link along it followed, the parts that don't exist kept as written, null when a link loops, can't be read or leads nowhere. The builder closes what it denies there too; null closes the named paths only.</summary>
    public Func<string, string?>? RealPath { get; init; }

    /// <summary>Null, or the resolved toolkit checkout directory (AW_TOOLKIT, else &lt;StateDir&gt;/toolkit with symlinks resolved). The plan binds its read-only subdirs (skills, config, schemas, scripts, docs) and sets AW_TOOLKIT so skill scripts and preambles resolve inside the sandbox; null binds nothing.</summary>
    public string? ToolkitDir { get; init; }
}
