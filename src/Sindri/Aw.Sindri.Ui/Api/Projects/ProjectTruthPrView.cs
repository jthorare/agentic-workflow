namespace Aw.Sindri.Ui.Api.Projects;

/// <summary>One open PR of a project, as the project's truth carries it.</summary>
/// <param name="Url">The PR's link on the forge.</param>
/// <param name="Repo">owner/name.</param>
/// <param name="Number">The PR number.</param>
/// <param name="Title">The title; text from the forge, served fenced.</param>
/// <param name="State">What it waits on: "draft", "conflict", "ciRed", "changesRequested", "waiting", "unknown" or "ready"; a state this build doesn't know is kept as served.</param>
/// <param name="DecidedAt">When CI went red on the failing head; else null.</param>
/// <param name="WaitingOn">The reviewers it waits on, comma separated; null unless "waiting".</param>
/// <param name="WaitsOnYou">True when the owner is among the reviewers it waits on (issue 3797); null from a server that doesn't serve it yet.</param>
/// <param name="Conflict">True when GitHub says the PR has a merge conflict; null when unknown or from an older server.</param>
/// <param name="ChangesRequested">True when a reviewer's latest verdict requests changes; null when unknown or from an older server.</param>
/// <param name="RedSince">When CI went red on the current head; null unless CI failed or from an older server.</param>
internal sealed record ProjectTruthPrView(
    string Url,
    string Repo,
    int Number,
    string Title,
    string State,
    DateTimeOffset? DecidedAt,
    string? WaitingOn,
    bool? WaitsOnYou = null,
    bool? Conflict = null,
    bool? ChangesRequested = null,
    DateTimeOffset? RedSince = null);
