namespace Aw.Sindri.Contracts.Jobs;

/// <summary>The harness and model that answered a call.</summary>
/// <param name="Harness">The harness.</param>
/// <param name="Model">The model it ran.</param>
public sealed record JobModelAnswererView(string Harness, string Model);
