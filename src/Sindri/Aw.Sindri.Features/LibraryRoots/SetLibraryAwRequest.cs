using Aw.Sindri.Core.Commands;

namespace Aw.Sindri.Features.LibraryRoots;

/// <summary>Turns the built-in 'aw' folder on or off (POST /sindri/library/aw). The owner's.</summary>
/// <param name="On">True to read it.</param>
public sealed record SetLibraryAwRequest(bool On) : ICommand<LibraryRootResponse>;
