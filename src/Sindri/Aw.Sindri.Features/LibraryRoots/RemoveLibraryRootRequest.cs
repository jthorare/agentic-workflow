using Aw.Sindri.Core.Commands;

namespace Aw.Sindri.Features.LibraryRoots;

/// <summary>Takes a folder out of the library (DELETE /sindri/library/roots/{name}); the folder and its files stay. The owner's.</summary>
/// <param name="Name">The vault's name.</param>
public sealed record RemoveLibraryRootRequest(string Name) : ICommand<LibraryRootResponse>;
