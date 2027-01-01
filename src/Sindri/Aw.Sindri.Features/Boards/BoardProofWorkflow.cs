namespace Aw.Sindri.Features.Boards;

/// <summary>One proof workflow of a board.</summary>
/// <param name="Slug">Its slug.</param>
/// <param name="Made">False when it was there already; its steps were then left as they are.</param>
/// <param name="On">Whether it is turned on.</param>
internal sealed record BoardProofWorkflow(string Slug, bool Made, bool On);
