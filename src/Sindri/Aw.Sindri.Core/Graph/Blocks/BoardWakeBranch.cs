namespace Aw.Sindri.Core.Graph.Blocks;

/// <summary>The output a 'board_card_wake' node leaves by.</summary>
public enum BoardWakeBranch
{
    /// <summary>Nobody has to be woken: no card, a hands-off card, or an agent is on it already.</summary>
    Skip,

    /// <summary>The card has no agent: the workflow starts one.</summary>
    Start,

    /// <summary>The card's own agent gets the message.</summary>
    Told,
}
