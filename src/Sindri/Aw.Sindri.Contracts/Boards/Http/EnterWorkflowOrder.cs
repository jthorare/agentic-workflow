using System.Text.Json.Serialization;
using Aw.Sindri.Contracts.Converters;

namespace Aw.Sindri.Contracts.Boards.Http;

/// <summary>When a column rule that holds both a workflow and skills runs the workflow.</summary>
[JsonConverter(typeof(StrictEnumConverter<EnterWorkflowOrder>))]
public enum EnterWorkflowOrder
{
    /// <summary>The workflow runs first; the skills are sent only when it ends with the outcome 'needs_skill'.</summary>
    [JsonStringEnumMemberName("beforeSkills")]
    BeforeSkills = 1,
}
