namespace Aw.Meta.Core.HookCosts;

/// <summary>The file a session was judged from: its size and write time, and the hooks it holds.</summary>
/// <param name="Session">The session.</param>
/// <param name="Size">The file's size in bytes.</param>
/// <param name="Modified">The file's write time.</param>
/// <param name="Hooks">The hooks with a record in it.</param>
internal sealed record HookSessionMark(string Session, long Size, DateTimeOffset Modified, IReadOnlyList<string> Hooks);
