namespace Aw.Sindri.Contracts;

/// <summary>What a needs-you row is about, as served: a kind (decision, service, profile) and an id.</summary>
/// <param name="Kind">The subject's kind.</param>
/// <param name="Id">Its id (a profile row's is the live hash).</param>
public sealed record SubjectRefView(string Kind, string Id);
