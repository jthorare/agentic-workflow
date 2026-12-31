namespace Aw.Sindri.Contracts.Home.Http;

/// <summary>A file left out of a model pick's brief.</summary>
/// <param name="Path">The repo path.</param>
/// <param name="Chars">Its size in characters.</param>
/// <param name="Why">'cap', 'denied' or 'secret'; see <c>PickOmitReasons</c>.</param>
public sealed record OmittedFile(string Path, int Chars, string Why);
