namespace Aw.Context.Infrastructure.Linear;

/// <summary>An initiative as the filters need it.</summary>
/// <param name="Id">The Id Linear serves.</param>
/// <param name="Name">The Name Linear serves.</param>
/// <param name="Status">The Status Linear serves ('Active').</param>
/// <param name="Owner">The Owner Linear serves.</param>
/// <param name="ParentInitiative">The ParentInitiative Linear serves.</param>
/// <param name="Projects">The initiative's own Projects, by id.</param>
internal sealed record LinearLookupsInitiative(string Id, string Name, string? Status = null, LinearNamed? Owner = null, LinearNamed? ParentInitiative = null, LinearConnection<LinearNamed>? Projects = null);
