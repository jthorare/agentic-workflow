namespace Aw.Sindri.Core.Boards;

/// <summary>A shared board that this build of Sindri carries.</summary>
/// <param name="Definition">Its id.</param>
/// <param name="Version">Its version.</param>
public sealed record BoardDefinitionEntry(string Definition, int Version);
