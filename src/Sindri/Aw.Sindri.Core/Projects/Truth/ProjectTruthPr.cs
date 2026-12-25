using System.Text.Json.Serialization;

namespace Aw.Sindri.Core.Projects.Truth;

/// <summary>One open PR of a project.</summary>
/// <param name="Url">The PR's link on the forge, or "https://github.com/owner/name/pull/N" built from the record when the record has none.</param>
/// <param name="Repo">owner/name.</param>
/// <param name="Number">The PR number.</param>
/// <param name="Title">The title; text from the forge, untrusted.</param>
/// <param name="State">What it waits on.</param>
/// <param name="DecidedAt">When CI went red if a failing check gave a time, else when Reviews decided the CI roll-up of the failing head; else null.</param>
/// <param name="WaitingOn">The reviewers it waits on, comma separated; null unless waiting.</param>
/// <param name="WaitsOnYou">The owner's GitHub login is among its requested reviewers, whatever <paramref name="State"/> says (a red PR still waits on the owner); never for a draft.</param>
public sealed record ProjectTruthPr(string Url, string Repo, int Number, string Title, ProjectPrState State, DateTimeOffset? DecidedAt, string? WaitingOn, bool WaitsOnYou)
{
    /// <summary>Whether GitHub says this open PR has a merge conflict; null for a draft or when unknown (omitted from JSON when null).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? Conflict { get; init; }

    /// <summary>Whether a reviewer's latest verdict on this open PR is CHANGES_REQUESTED; null for a draft or when unknown (omitted from JSON when null).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? ChangesRequested { get; init; }

    /// <summary>When CI went red on the current head (the oldest failing check's completed time, else when Reviews first saw the head red); null unless CI failed (omitted from JSON when null).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public DateTimeOffset? RedSince { get; init; }
}
