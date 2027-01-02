namespace Aw.Sindri.Contracts.Boards.Http;

/// <summary>One proof workflow of a board.</summary>
/// <param name="Slug">Its slug.</param>
/// <param name="Made">False when it was there already; its steps were then left as they are.</param>
/// <param name="On">Whether it is turned on.</param>
/// <param name="Problem">Why it could not be made, or null. Only a workflow that stays off may miss.</param>
public sealed record BoardProofWorkflow(string Slug, bool Made, bool On, string? Problem = null);
