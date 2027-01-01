using System.Text.Json;
using System.Text.Json.Serialization;

namespace Aw.Sindri.Core.Profile;

/// <summary>
/// The Sindri profile, schema version 1 (design spec §11.1, owner decision 2026-10-11: YAML, read through AwJson).
/// Unknown keys are errors; new optional keys join version 1, renames and removals bump it.
/// </summary>
/// <param name="SchemaVersion">The format version; this build reads 1.</param>
/// <param name="User">Who runs this Sindri (claim refs and the event actor's owner).</param>
/// <param name="Tenant">The tenant key every row carries (factory addendum §17.20); one value until team mode.</param>
/// <param name="Repos">The repos in the path.</param>
/// <param name="Services">Background services by name, each with its cadence.</param>
/// <param name="Api">The local API's settings.</param>
/// <param name="Workflow">
/// The workflow engine's settings (engine spec S1-D11). Left out of the canonical JSON when absent, so a profile without
/// a 'workflow:' block keeps the hash it was approved under.
/// </param>
/// <param name="Index">The 'index:' section (docs/sindri/profile.md): deny paths for every repo. Left out of the canonical JSON when absent, like Context.</param>
/// <param name="Context">
/// The context engine's section ('context:', context spec §8.8). Sindri can't type it (the engine owns its keys), so it
/// keeps the JSON and the engine checks it (IContextEngine.CheckSettings) at validate and approve. Left out of the
/// canonical JSON when absent, so a profile without it keeps its hash (and its approval).
/// </param>
/// <param name="Launch">The 'launch:' block (UI spec E-4). Left out of the canonical JSON when absent, so a profile without it keeps its hash.</param>
/// <param name="Agents">The 'agents:' block (budgets, SL8's stepArgvHash). Left out of the canonical JSON when absent.</param>
/// <param name="Sandbox">The 'sandbox:' section (sandbox spec §9). Left out of the canonical JSON when absent, so a profile without it keeps its hash and gets the built-in defaults.</param>
/// <param name="Setup">The 'setup:' block (setup-once spec §7.1). Left out of the canonical JSON when absent, so a profile without it keeps its hash.</param>
/// <param name="Review">The top-level 'review:' block (PR review page spec §7; not 'workflow.review', the lens models). Left out of the canonical JSON when absent, so a profile without it keeps its hash.</param>
/// <param name="Todo">The top-level 'todo:' block (todo spec §4.5): the Obsidian note the todos sync with. Left out of the canonical JSON when absent, so a profile without it keeps its hash.</param>
/// <param name="Worktrees">The top-level 'worktrees:' block: the worktree strategy (git or clove) and the worktree root. Left out of the canonical JSON when absent, so a profile without it keeps its hash.</param>
/// <param name="Boards">The top-level 'boards:' block (boards spec, D14): the open-PR radar's filter and stale threshold. Left out of the canonical JSON when absent, so a profile without it keeps its hash.</param>
/// <param name="Digest">The top-level 'digest:' block (issue 5255): the daily digest and the notes that stay quiet. Left out of the canonical JSON when absent, so a profile without it keeps its hash.</param>
/// <param name="Mcp">The top-level 'mcp:' block (Executor MCP layer, PR 2): which tools /sindri/mcp lists. Left out of the canonical JSON when absent, so a profile without it keeps its hash.</param>
/// <param name="Harness">The top-level 'harness:' block: agent-harness runtime settings, today the tokenized gateway endpoint. Left out of the canonical JSON when absent, so a profile without it keeps its hash.</param>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record SindriProfile(
    int SchemaVersion,
    string User,
    string Tenant = SindriProfile.DefaultTenant,
    IReadOnlyList<RepoEntry>? Repos = null,
    IReadOnlyDictionary<string, ServiceSettings>? Services = null,
    ApiSettings? Api = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] WorkflowSettings? Workflow = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] JsonElement? Context = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IndexSettings? Index = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] LaunchSettings? Launch = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] AgentSettings? Agents = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] SetupSettings? Setup = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] SandboxSettings? Sandbox = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] PrReviewSettings? Review = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] TodoSettings? Todo = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] WorktreeSettings? Worktrees = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] BoardSettings? Boards = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] DigestSettings? Digest = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] McpProfileSettings? Mcp = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] HarnessProfileSettings? Harness = null)
{
    /// <summary>The top-level 'remote:' block (issue 5561): whether Sindri keeps the computer awake while remote access is on. Left out of the canonical JSON when absent, so a profile without it keeps its hash.</summary>
    // why a property: a new positional member changes the public constructor
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public RemoteSettings? Remote { get; init; }

    /// <summary>The top-level 'notifications:' block (issue 3026): whether a banner says that something waits. Left out of the canonical JSON when absent.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public NotificationSettings? Notifications { get; init; }

    /// <summary>Optional automatic failover policy for graph agents.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public QuotaSettings? Quota { get; init; }

    /// <summary>The tenant key until team mode.</summary>
    public const string DefaultTenant = "local";

    /// <summary>The schema version this build reads.</summary>
    public const int CurrentSchemaVersion = 1;

    /// <summary>An empty services map, for a profile that names none.</summary>
    public static IReadOnlyDictionary<string, ServiceSettings> NoServices { get; } = new Dictionary<string, ServiceSettings>(StringComparer.Ordinal);
}
