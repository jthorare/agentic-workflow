using System.Text.Json.Serialization;

namespace Aw.Sindri.Core.Profile;

/// <summary>
/// The 'boards.triage:' block (#5249): on-call Linear triage and assignee auto-start settings using immutable Linear IDs.
/// Left out of the canonical JSON when absent, so a profile without it keeps its hash.
/// </summary>
/// <param name="Enabled">Whether incoming on-call Linear bug assignments auto-start the workflow; false/null disables auto-start without losing history.</param>
/// <param name="Connection">The Linear connection name (for example 'linear:work'); null uses the default Linear connection.</param>
/// <param name="Assignee">Immutable Linear user ID watched for on-call assignment (wire key 'assigneeId'); null defaults to the Linear viewer.</param>
/// <param name="BugLabel">Immutable Linear label ID required before auto-starting the workflow (wire key 'bugLabelId').</param>
/// <param name="AllowedStates">Immutable Linear workflow state IDs eligible for auto-start (wire key 'allowedStateIds'); null allows any non-terminal state.</param>
/// <param name="AllowedStateTypes">Linear workflow state types eligible for auto-start (for example 'triage', 'backlog', 'unstarted'); null defaults to non-terminal states.</param>
/// <param name="WorkflowSlug">Workflow slug started for matching bugs; null defaults to 'bug-to-pr'.</param>
/// <param name="DefaultRepo">Fallback repository name when the profile holds one repo or no team mapping matches.</param>
/// <param name="TeamRepos">Map of immutable Linear team ID (or team key) to destination repository name, avoiding ambiguity across multiple repos.</param>
/// <param name="Board">Optional destination board ID for created cards and workflow payloads (wire key 'boardId').</param>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record BoardTriageSettings(
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] bool? Enabled = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Connection = null,
    [property: JsonPropertyName("assigneeId"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Assignee = null,
    [property: JsonPropertyName("bugLabelId"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? BugLabel = null,
    [property: JsonPropertyName("allowedStateIds"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<string>? AllowedStates = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<string>? AllowedStateTypes = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? WorkflowSlug = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? DefaultRepo = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyDictionary<string, string>? TeamRepos = null,
    [property: JsonPropertyName("boardId"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Board = null)
{
    /// <summary>The default workflow slug started for matching on-call bugs.</summary>
    public const string DefaultWorkflowSlug = "bug-to-pr";

    /// <summary>Gets whether on-call auto-triage is enabled.</summary>
    [JsonIgnore]
    public bool IsEnabled => Enabled == true;

    /// <summary>Gets the effective workflow slug ('bug-to-pr' when unset).</summary>
    [JsonIgnore]
    public string EffectiveWorkflowSlug => string.IsNullOrWhiteSpace(WorkflowSlug) ? DefaultWorkflowSlug : WorkflowSlug.Trim();
}
