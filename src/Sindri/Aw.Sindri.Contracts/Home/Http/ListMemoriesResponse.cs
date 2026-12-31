using MemoryView = Aw.Sindri.Contracts.Memory.MemoryView;
using Aw.Sindri.Contracts.Memory.Http;

namespace Aw.Sindri.Contracts.Home.Http;

/// <summary>The memories, sorted by name.</summary>
/// <param name="Memories">The views.</param>
public sealed record ListMemoriesResponse(IReadOnlyList<MemoryView> Memories);
