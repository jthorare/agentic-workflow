using System.Text.Json.Serialization;
using Aw.Sindri.Contracts.Converters;

namespace Aw.Sindri.Contracts.Boards.Http;

/// <summary>What happened, for one event the Mate watch wakes on (issue 5730).</summary>
[JsonConverter(typeof(StrictEnumConverter<MateEventKind>))]
public enum MateEventKind
{
    /// <summary>A card's workflow run succeeded.</summary>
    [JsonStringEnumMemberName("run.succeeded")]
    RunSucceeded,

    /// <summary>A card's workflow run failed.</summary>
    [JsonStringEnumMemberName("run.failed")]
    RunFailed,

    /// <summary>A card's workflow run was cancelled.</summary>
    [JsonStringEnumMemberName("run.cancelled")]
    RunCancelled,

    /// <summary>An agent of a card's run waits for the owner.</summary>
    [JsonStringEnumMemberName("launch.owner-waiting")]
    OwnerWaiting,

    /// <summary>A card moved.</summary>
    [JsonStringEnumMemberName("card.moved")]
    CardMoved,

    /// <summary>A card asked for a link another card holds.</summary>
    [JsonStringEnumMemberName("card.link.conflicted")]
    LinkConflicted,

    /// <summary>A card's primary PR was set or taken away.</summary>
    [JsonStringEnumMemberName("card.pr.bound")]
    PrBound,

    /// <summary>A board binding's run ended and the card was left where it was.</summary>
    [JsonStringEnumMemberName("binding.blocked")]
    MoveBlocked,

    /// <summary>A request waits for a decision.</summary>
    [JsonStringEnumMemberName("decision.opened")]
    DecisionOpened,

    /// <summary>A workflow asks the owner a question.</summary>
    [JsonStringEnumMemberName("ask.opened")]
    AskOpened,

    /// <summary>A card's pull request was merged.</summary>
    [JsonStringEnumMemberName("pr.merged")]
    PrMerged,

    /// <summary>A review was submitted on a card's pull request.</summary>
    [JsonStringEnumMemberName("pr.review")]
    PrReview,

    /// <summary>The checks of a card's pull request finished.</summary>
    [JsonStringEnumMemberName("pr.checks")]
    PrChecks,

    /// <summary>A card's pull request turned conflicting.</summary>
    [JsonStringEnumMemberName("pr.conflict")]
    PrConflict,
}
