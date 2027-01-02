namespace Aw.Sindri.Contracts.Jobs.Http;

/// <summary>The harness and model that answered a stored model call (‘JobModelCall.AnsweredBy’).</summary>
/// <param name="Harness">The harness.</param>
/// <param name="Model">The model it ran.</param>
public sealed record JobModelAnswerer(string Harness, string Model);
