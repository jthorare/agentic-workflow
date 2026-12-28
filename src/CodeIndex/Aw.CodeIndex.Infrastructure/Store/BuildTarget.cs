using Aw.CodeIndex.Core.Values;

namespace Aw.CodeIndex.Infrastructure.Store;

/// <summary>Where a build file lives and what the build holds while it runs.</summary>
/// <param name="Files">The index directory.</param>
/// <param name="Repo">The repo.</param>
/// <param name="Ulid">The build file's ULID.</param>
/// <param name="Hold">The repo's index lock, released when the build is disposed (published or not).</param>
/// <param name="Lease">The lease on the build file, so that no sweep deletes it while the build runs.</param>
internal sealed record BuildTarget(IndexFiles Files, RepoName Repo, string Ulid, IAsyncDisposable Hold, IAsyncDisposable Lease);
