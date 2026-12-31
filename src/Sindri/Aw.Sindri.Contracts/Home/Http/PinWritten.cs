using Aw.Sindri.Contracts.Ids;

namespace Aw.Sindri.Contracts.Home.Http;

/// <summary>One pin a PinConcepts job touched.</summary>
/// <param name="Id">The pin's id.</param>
/// <param name="Name">Its name.</param>
/// <param name="Action">'created', 'updated' or 'removed'.</param>
public sealed record PinWritten(ConceptPinId Id, string Name, string Action);
