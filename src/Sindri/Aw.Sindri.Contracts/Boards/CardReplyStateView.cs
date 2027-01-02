namespace Aw.Sindri.Contracts.Boards;

/// <summary>Where the next reply goes.</summary>
public sealed record CardReplyStateView(
    string Availability = "unavailable",
    string? Route = null,
    string? Target = null,
    string? Reason = null,
    string? PendingReplyId = null,
    string? Question = null,
    IReadOnlyList<string>? Choices = null,
    string? Observed = null,
    string? Recommended = null,
    string? LastMessage = null,
    bool FreeText = false,
    bool InTerminal = false,
    IReadOnlyList<CardReplyWaitingView>? Waiting = null,
    bool CanWait = false,
    string? Run = null,
    string? Node = null);
