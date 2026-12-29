using Aw.Sindri.Core.Commands;

namespace Aw.Sindri.Features.LibraryRoots;

/// <summary>Adds a folder of design docs to the library (POST /sindri/library/roots; PR review page spec §6.3). The owner's.</summary>
/// <param name="Name">Its name: 1 to 32 lowercase letters, digits or '-'.</param>
/// <param name="Path">The folder: absolute, or under '~/'.</param>
/// <param name="Deny">Globs it doesn't read.</param>
public sealed record AddLibraryRootRequest(string Name, string Path, IReadOnlyList<string>? Deny = null) : ICommand<LibraryRootResponse>;
