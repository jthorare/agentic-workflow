using System.Text.Json.Serialization;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Sandbox;

namespace Aw.Sindri.Core.Events;

/// <summary>
/// The 'launch.started' payload (UI spec E-1, launcher L-10): the session exists, whatever its viewer did. Its public form,
/// <see cref="LaunchStartedPublic"/>, leaves out the viewer's stderr. Key 'launch.outcome:&lt;launchId&gt;', shared with 'launch.failed': the first wins.
/// </summary>
/// <param name="Launch">The launch.</param>
/// <param name="Item">The item.</param>
/// <param name="Mode">Open, attach or resume.</param>
/// <param name="Target">The agent that ran.</param>
/// <param name="SessionId">The agent's session id when known at start (bounded by the generic id pattern), otherwise null.</param>
/// <param name="TabTitle">The viewer's title ('sindri ITM-…').</param>
/// <param name="Viewer">What the viewer did.</param>
/// <param name="Attach">The command that attaches to the session.</param>
/// <param name="CatalogSource">Where the entry came from.</param>
/// <param name="ArgvHash">The hash of the entry's argv template.</param>
/// <param name="Instance">The workflow instance an engine launch belongs to, or null (attended and click launches, and events recorded before this field).</param>
/// <param name="State">The Step's state id in that instance, or null.</param>
/// <param name="Attempt">The Step run's number ('{entry}.{n}' → n), or null.</param>
/// <param name="Sandbox">The sandbox summary (sandbox spec §8); left out when the launch was not sandboxed.</param>
/// <param name="Model">The model the launch asked for (model.picked says how it was chosen), or null when none was named and for events recorded before this field.</param>
/// <param name="Skill">The skill block the launch ran (skill flows spec §7); left out for every other launch.</param>
public sealed record LaunchStarted(
    [property: JsonPropertyName("launchId")] LaunchId Launch, ItemId Item, LaunchMode Mode, AgentId Target, SessionId? SessionId, string TabTitle, LaunchViewer Viewer,
    IReadOnlyList<string> Attach, CatalogSource CatalogSource, string ArgvHash,
    InstanceAddress? Instance = null, string? State = null, int? Attempt = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] SandboxSummary? Sandbox = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Model = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] LaunchSkill? Skill = null)
{
    /// <summary>The sha of the PR head the host fetched into the run's own refs before the launch (skill flows spec §3.1, the 'pr' input of review and address-review), or null when the launch had no PR; left out when null.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? PrHead { get; init; }

    /// <summary>The graph run's id when the launch is a 'run_agent' node run's (PR 7), else null; left out when null.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Run { get; init; }

    /// <summary>The node's id in that run, else null; left out when null.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Node { get; init; }

    /// <summary>The folder the session works in (a resume starts there); null for a recipe's Step and for launches recorded before the field.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Folder { get; init; }

    /// <summary>Which item of a 'for_each' body the node run is, from 1; 0 outside a loop and for events recorded before this field, and then left out.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int LoopItem { get; init; }

    /// <summary>The effort level the launch asked for (issue 5696), or null when none was named and for events recorded before this field.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Effort { get; init; }
}
