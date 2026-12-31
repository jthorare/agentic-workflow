namespace Aw.Sindri.Contracts.Home.Http;

/// <summary>
/// What one recheck reads (issue 5222, PR 14): a pull request by its repository id and number, or a board card's plan before
/// the card has a draft. Every delivery for one key joins the same generation fence, so one writer records each result.
/// </summary>
/// <param name="Value">The canonical key text (pull:4242#7, card:crd_1).</param>
public sealed record RecheckKey(string Value);
