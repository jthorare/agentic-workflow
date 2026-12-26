namespace Aw.Sindri.Core.Boards;

/// <summary>The value of the card that a column's skill gets as its argument.</summary>
public enum ColumnSkillInput
{
    /// <summary>No argument.</summary>
    None,

    /// <summary>The number of the card's pull request.</summary>
    Pull,

    /// <summary>The card's issue key.</summary>
    Ticket,

    /// <summary>The card's branch.</summary>
    Branch,

    /// <summary>An output an earlier skill reported.</summary>
    Path,
}
