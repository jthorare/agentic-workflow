using System.Text.Json.Serialization;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;

namespace Aw.Sindri.Core.Events;

/// <summary>The 'item.open-requested' payload (UI spec E-1): a person asked to open an item's session. The launcher service answers it with 'launch.started' or 'launch.failed'.</summary>
/// <param name="Launch">The request's launch id.</param>
/// <param name="Item">The item.</param>
/// <param name="Mode">Open, attach or resume.</param>
/// <param name="Target">The agent to run (checked against the pattern at the request, against the catalog at the launch).</param>
/// <param name="ChosenBy">'default' when the person took the remembered target, 'click' when they picked one.</param>
public sealed record ItemOpenRequested([property: JsonPropertyName("launchId")] LaunchId Launch, ItemId Item, LaunchMode Mode, AgentId Target, string ChosenBy)
{
    /// <summary>The board card whose own agent this launch is, or null. A run the agent starts belongs to that card.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public BoardCardId? Card { get; init; }

    /// <summary>Sindri itself knows <see cref="Card"/> from the launch, not from data a run was given: a run the agent starts then sees that card's files.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool CardKnown { get; init; }

    /// <summary>The ended launch whose conversation this one continues (a wake of a card, issue 6030), or null: the item's newest one then.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public LaunchId? Resumes { get; init; }

    /// <summary>The stopped launch whose worktree and branch this new session goes on in, when a card's agent is switched (issue 5696), or null. Never its conversation.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public LaunchId? TakesOverFrom { get; init; }

    /// <summary>True when the launch is not a person's own press of Resume: an ended agent takes a waiting message, or an agent session asks. A step's time limit then holds.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool ForMessage { get; init; }

    /// <summary>What the new session is told first, after the item seed (the first agent of a card, issue 6086), or null. Redacted.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Say { get; init; }

    /// <summary>The instructions of a card's first agent, said before <see cref="Say"/>, or null. Redacted.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Brief { get; init; }

    /// <summary>
    /// The card's title and notes as data, for a first agent whose whole first message is <see cref="Say"/> (a column's skill line, issue 6782): the
    /// launcher writes it to a file in the worktree and names it, with <see cref="Brief"/>, in the system prompt. Redacted.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? CardFile { get; init; }

    /// <summary>The brief of the card's column (issue 6858), which the prompt hook adds to the first message, or null. Redacted.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? ColumnBrief { get; init; }

    /// <summary>The request ids of the card's messages <see cref="Say"/> holds: delivered once this launch has started. Null for any other open.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<string>? Carries { get; init; }

    /// <summary>The model the session starts with (issue 5696), or null when none was chosen.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Model { get; init; }

    /// <summary>The effort the session starts with (issue 5696), or null when none was chosen.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Effort { get; init; }

    /// <summary>True when no window opens for a tmux session: a card asked for it and shows its terminal itself.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool NoViewer { get; init; }
}
