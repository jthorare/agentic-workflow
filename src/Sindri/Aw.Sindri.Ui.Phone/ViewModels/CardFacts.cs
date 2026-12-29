using Aw.Sindri.Ui.Api.Boards;

namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>What one read of the board says about a card. Nothing is guessed.</summary>
/// <param name="Id">Which card it is. It stays the same while its words change.</param>
/// <param name="Title">The title.</param>
/// <param name="Chips">The issue, the pull request, its checks, a run.</param>
internal sealed record CardFacts(string Id, string Title, IReadOnlyList<PhoneChip> Chips)
{
    /// <summary>Gets the stored card, or null for one that Sindri only shows: that one can't be moved and takes no reply.</summary>
    internal BoardCardRowView? Stored { get; init; }

    /// <summary>Gets the columns it can move to.</summary>
    internal IReadOnlyList<string> MoveTo { get; init; } = [];

    /// <summary>Gets where its run stands in words, or null.</summary>
    internal string? Line { get; init; }

    /// <summary>Gets the issue's key, or null.</summary>
    internal string? Issue { get; init; }

    /// <summary>Gets the issue's page on GitHub, in the board's repository, or null.</summary>
    internal Uri? IssuePage { get; init; }

    /// <summary>Gets how many of its issue's subtasks are done and which issue it is part of, or null.</summary>
    internal string? Family { get; init; }

    /// <summary>Gets what VoiceOver says of that line, or null.</summary>
    internal string? FamilySpoken { get; init; }

    /// <summary>Gets the notes saved on the card, or null.</summary>
    internal string? Notes { get; init; }

    /// <summary>Gets the pull request's web address, or null.</summary>
    internal Uri? PullRequest { get; init; }

    /// <summary>Gets what its agent waits for an answer to, or null.</summary>
    internal string? Question { get; init; }

    /// <summary>Gets the run of the card, or null.</summary>
    internal string? Run { get; init; }

    /// <summary>Gets the decisions that wait for the owner.</summary>
    internal IReadOnlyList<string> Decisions { get; init; } = [];

    /// <summary>Gets the live session of the card's run, or null.</summary>
    internal string? LiveSession { get; init; }

    /// <summary>Gets the sessions that belong to the card. They may have ended.</summary>
    internal IReadOnlyList<string> Sessions { get; init; } = [];
}
