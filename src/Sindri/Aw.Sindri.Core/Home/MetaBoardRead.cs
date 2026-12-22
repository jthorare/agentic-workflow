namespace Aw.Sindri.Core.Home;

/// <summary>What Boards reads of one aw-meta team (D12): the owner's open questions, the lane mail not yet settled and the newest events.</summary>
/// <param name="Team">The team read: the one asked for, or the one aw-meta selected when none was. Null when nothing was read, or aw-meta did not say which team it selected.</param>
/// <param name="Outcome">Where the read came from, or why it is empty.</param>
/// <param name="OwnerQuestions">The open questions, oldest first.</param>
/// <param name="LaneMail">The unsettled lane mail, oldest first. Empty when read through the program (aw-meta has no list command for it).</param>
/// <param name="Events">The newest events, oldest first. Empty when read through the program.</param>
/// <param name="Problem">Why the read is unavailable or refused, or what made it fall back to the program; null for a plain db read.</param>
public sealed record MetaBoardRead(string? Team, MetaReadOutcome Outcome, IReadOnlyList<MetaOwnerQuestion> OwnerQuestions, IReadOnlyList<MetaLaneMail> LaneMail, IReadOnlyList<MetaEventRow> Events, string? Problem)
{
    /// <summary>How many of the newest answered questions a read carries.</summary>
    public const int MaxAnswered = 100;

    /// <summary>The newest answered questions, oldest first, at most <see cref="MaxAnswered"/>: what tells an answered question from one this team never had.</summary>
    public IReadOnlyList<MetaOwnerQuestion> AnsweredQuestions { get; init; } = [];

    /// <summary>How many of the newest alert events (lane up and down, problem escalated and resolved) a read carries, apart from <see cref="Events"/>.</summary>
    public const int MaxAlertEvents = 500;

    /// <summary>The newest alert events, oldest first, at most <see cref="MaxAlertEvents"/>: they are rare, so an open alert stays in them when 100 events of other kinds have come since.</summary>
    public IReadOnlyList<MetaEventRow> AlertEvents { get; init; } = [];

    /// <summary>An empty read with an outcome and the reason.</summary>
    /// <param name="team">The team asked for.</param>
    /// <param name="outcome"><see cref="MetaReadOutcome.Unavailable"/>, <see cref="MetaReadOutcome.Refused"/> or <see cref="MetaReadOutcome.NotSetUp"/>.</param>
    /// <param name="problem">Why.</param>
    /// <returns>The read.</returns>
    public static MetaBoardRead Empty(string? team, MetaReadOutcome outcome, string problem) => new(team, outcome, [], [], [], problem);
}
