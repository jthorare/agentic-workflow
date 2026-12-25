using System.Text.Json.Serialization;

namespace Aw.Sindri.Core.Boards;

/// <summary>Something a card's Mate might do.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<CardMateAction>))]
public enum CardMateAction
{
    /// <summary>Read the card, its runs and its pull request.</summary>
    [JsonStringEnumMemberName("read-card")]
    ReadCard,

    /// <summary>Fix tests, conflicts and review comments on the card's branch, and push it.</summary>
    [JsonStringEnumMemberName("push-own-branch")]
    PushToOwnBranch,

    /// <summary>Answer in the review threads of its own pull request, about any change in it.</summary>
    [JsonStringEnumMemberName("answer-own-threads")]
    AnswerOwnThreads,

    /// <summary>Run a failed or lost step again, or continue it.</summary>
    [JsonStringEnumMemberName("run-step-again")]
    RunStepAgain,

    /// <summary>Move its card, but never to Done as a way to merge.</summary>
    [JsonStringEnumMemberName("move-own-card")]
    MoveOwnCard,

    /// <summary>Update the pull request's text.</summary>
    [JsonStringEnumMemberName("update-pull-text")]
    UpdatePullText,

    /// <summary>Merge, unless the permission to merge allows it.</summary>
    [JsonStringEnumMemberName("merge")]
    Merge,

    /// <summary>Deploy.</summary>
    [JsonStringEnumMemberName("deploy")]
    Deploy,

    /// <summary>Delete a branch or a worktree with changes, or close a pull request or an issue.</summary>
    [JsonStringEnumMemberName("delete-or-close")]
    DeleteOrClose,

    /// <summary>Go over the card's budget.</summary>
    [JsonStringEnumMemberName("exceed-budget")]
    ExceedBudget,

    /// <summary>Write to people anywhere else.</summary>
    [JsonStringEnumMemberName("write-to-people")]
    WriteToPeople,

    /// <summary>Change its own rights or the settings.</summary>
    [JsonStringEnumMemberName("change-own-rights")]
    ChangeOwnRights,

    /// <summary>Touch another card or branch.</summary>
    [JsonStringEnumMemberName("touch-other-card")]
    TouchOtherCard,

    /// <summary>Answer a question in the owner's name without the owner's words.</summary>
    [JsonStringEnumMemberName("answer-without-owner-words")]
    AnswerWithoutOwnerWords,

    /// <summary>Switch hands-off.</summary>
    [JsonStringEnumMemberName("switch-hands-off")]
    SwitchHandsOff,
}
