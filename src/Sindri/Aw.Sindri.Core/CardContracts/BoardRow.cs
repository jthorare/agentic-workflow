using System.Text.Json.Serialization;
using Aw.Sindri.Core.CardContracts.Settings;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Core.CardContracts;

/// <summary>A board (boards spec, views.db 0018 'view_boards'), keyed by its id, folded from 'board.created'.</summary>
/// <param name="Id">The board's id.</param>
/// <param name="Name">The board's name.</param>
/// <param name="Columns">The column names, left to right.</param>
/// <param name="Repo">The repo (owner/name) the board's open-PR radar reads; null reads every synced repo.</param>
/// <param name="CreatedAt">When it was created.</param>
/// <param name="AutoMove">Whether bound workflows may automatically move cards to their outcome destination (issue 5248); false by default so existing boards stay unchanged.</param>
/// <param name="ProjectKey">Optional Linear project key ('linear:project/&lt;id&gt;') whose issues sync onto this board (issue 5524); null for manual boards.</param>
/// <param name="Assignee">The Linear user whose open assigned issues sync onto this board; null for other boards.</param>
/// <param name="Members">The ids of the cards of the last completed assignee sync.</param>
/// <param name="Snapshot">How many times the members were published.</param>
/// <param name="SyncedAt">When the members were last published; null before the first completed sync.</param>
/// <param name="Archived">Whether the board has been archived (hidden from active views and background automation; keeps default repo boards from being recreated).</param>
public sealed record BoardRow(BoardId Id, string Name, IReadOnlyList<string> Columns, string? Repo, DateTimeOffset CreatedAt, bool AutoMove = false, string? ProjectKey = null, bool Archived = false,
    BoardAssignee? Assignee = null, IReadOnlyList<string>? Members = null, int Snapshot = 0, DateTimeOffset? SyncedAt = null)
{
    /// <summary>Whether an eligible proven head may merge automatically.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool AutoMergeProven { get; init; }

    /// <summary>Evidence required for closing this board.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public BoardClosePolicy? ClosePolicy { get; init; }

    /// <summary>The command pinned by the owner.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public ProofRunnerConfig? ProofRunner { get; init; }

    /// <summary>How many agents of this board's cards may run at a time, on top of the profile's 'boards.maxConcurrentAgents'; null for no limit of its own.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? MaxConcurrentAgents { get; init; }

    /// <summary>The column where the board's proof command runs.</summary>
    public const string ProofGateColumn = "Proof Gate";

    /// <summary>The board's columns with one more: before 'Ready to merge' when the board has it, else before its completion column.</summary>
    /// <param name="name">The column.</param>
    /// <returns>The columns, or null when the board has it already.</returns>
    public IReadOnlyList<string>? ColumnsWith(string name)
    {
        if (Columns.Contains(name, StringComparer.OrdinalIgnoreCase))
        {
            return null;
        }

        var columns = Columns.ToList();
        var merge = columns.FindIndex(static c => string.Equals(c, "Ready to merge", StringComparison.OrdinalIgnoreCase));
        columns.Insert(merge >= 0 ? merge : Math.Max(0, columns.IndexOf(DoneColumn(Columns) ?? string.Empty)), name);
        return columns;
    }

    /// <summary>Finds the Done column or the final column on a custom board.</summary>
    /// <param name="columns">The board's columns in order.</param>
    /// <returns>The completion column, or null on an empty board.</returns>
    public static string? DoneColumn(IReadOnlyList<string> columns) =>
        columns.FirstOrDefault(static c => string.Equals(c, "Done", StringComparison.OrdinalIgnoreCase))
        ?? (columns.Count > 0 ? columns[^1] : null);

    /// <summary>Applies only the settings supplied by this caller.</summary>
    /// <param name="settings">The recorded board settings.</param>
    /// <returns>The updated board.</returns>
    public BoardRow Apply(BoardSettingsUpdated settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        return this with
        {
            AutoMove = settings.AutoMove ?? AutoMove,
            Columns = settings.Columns ?? Columns,
            MaxConcurrentAgents = settings.LimitAfter(MaxConcurrentAgents),
            AutoMergeProven = settings.AutoMergeProven ?? AutoMergeProven,
            ClosePolicy = settings.ClosePolicy ?? ClosePolicy,
            ProofRunner = settings.ProofRunner ?? ProofRunner,
        };
    }

    /// <summary>Whether <paramref name="card"/> shows on this board: on an assigned-to-me board, once a sync has completed, only the cards of the last completed one do.</summary>
    /// <param name="card">A card of this board.</param>
    /// <returns>True when it shows.</returns>
    public bool Shows(BoardCardId card) => Assignee is null || SyncedAt is null || Members?.Contains(card.Value, StringComparer.Ordinal) == true;
}
