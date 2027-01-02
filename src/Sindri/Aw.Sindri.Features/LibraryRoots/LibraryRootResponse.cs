namespace Aw.Sindri.Features.LibraryRoots;

/// <summary>What a library write did; it is in force when the answer arrives.</summary>
/// <param name="Changed">False when the profile already said so.</param>
public sealed record LibraryRootResponse(bool Changed);
