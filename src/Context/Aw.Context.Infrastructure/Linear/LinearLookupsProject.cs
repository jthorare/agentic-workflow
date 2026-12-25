namespace Aw.Context.Infrastructure.Linear;

/// <summary>A project as the filters need it.</summary>
/// <param name="Id">The Id Linear serves.</param>
/// <param name="Name">The Name Linear serves.</param>
/// <param name="Status">The Status Linear serves.</param>
/// <param name="Lead">The Lead Linear serves.</param>
/// <param name="Teams">The Teams Linear serves, by id.</param>
internal sealed record LinearLookupsProject(string Id, string Name, LinearProjectStatus? Status = null, LinearNamed? Lead = null, LinearConnection<LinearNamed>? Teams = null);
