namespace Aw.Sindri.Core.Boards;

/// <summary>What a card's agent says about the skill its column sent (issue 6774).</summary>
public enum ColumnReport
{
    /// <summary>The skill is finished.</summary>
    Done,

    /// <summary>The agent can't finish it.</summary>
    Blocked,

    /// <summary>The agent waits for a person's answer.</summary>
    NeedsAnswer,
}
