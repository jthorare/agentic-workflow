using System.Text.Json.Serialization;

namespace Aw.Sindri.Core.Events;

/// <summary>Why a closed PR may release worktrees (D14, CSO-M1): a fork's PR never does unless a worktree was bound to it by hand.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<BoardPrCloseReason>))]
public enum BoardPrCloseReason
{
    /// <summary>A tracked worktree was bound to the PR.</summary>
    [JsonStringEnumMemberName("binding")]
    Binding,

    /// <summary>The PR's head branch is in the same repo as its base, and a tracked worktree of that repo is on that branch.</summary>
    [JsonStringEnumMemberName("same-repo")]
    SameRepo,
}
