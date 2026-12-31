namespace Aw.Sindri.Contracts.Context.Http;

/// <summary>
/// The diff shape's range: two commit shas (7 to 64 lower-case hex characters), the changes measured from their merge base
/// to the second. Refs only: a branch, a tag, HEAD, '~', '^' or a '...' range is refused, because resolving those names is
/// the caller's job (the engine makes no forge calls and reads no refs).
/// </summary>
/// <param name="Base">The first commit's sha.</param>
/// <param name="Head">The second commit's sha.</param>
public sealed partial record DiffRange(string Base, string Head);
