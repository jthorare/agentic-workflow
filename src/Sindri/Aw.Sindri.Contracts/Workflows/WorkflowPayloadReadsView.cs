namespace Aw.Sindri.Contracts.Workflows;

/// <summary>What a revision reads from the payload it is started with (issue 6397).</summary>
/// <param name="Names">The first level of each name a step reads.</param>
/// <param name="Whole">True when a step reads the whole payload, so it may use fields that <paramref name="Names"/> does not show.</param>
public sealed record WorkflowPayloadReadsView(IReadOnlyList<string>? Names, bool Whole);
