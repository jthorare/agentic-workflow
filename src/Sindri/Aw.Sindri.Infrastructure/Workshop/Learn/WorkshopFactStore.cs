using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Aw.Kernel.Json;
using Aw.Sindri.Core.Workshop.Learn;

namespace Aw.Sindri.Infrastructure.Workshop.Learn;

/// <summary>The last completed probe of each checkout. A read rechecks the original hashes without updating the evidence.</summary>
/// <param name="home">Sindri's home.</param>
/// <param name="json">The host's JSON contract.</param>
internal sealed class WorkshopFactStore(string home, JsonSerializerOptions json)
{
    private readonly string _folder = Path.Combine(home, "workshop", "routes");

    internal void Save(RepoFolder repo, LearnedRouteFact[] facts)
    {
        var file = FileOf(repo);
        if (facts.Length == 0)
        {
            _ = OwnerOnly.TryDelete(file);
            return;
        }

        OwnerOnly.EnsureDirectory(Path.Combine(home, "workshop"));
        OwnerOnly.EnsureDirectory(_folder);
        OwnerOnly.WriteAtomically(file, AwJson.Serialize(facts, json));
    }

    internal IReadOnlyList<LearnedRouteFact> Read(RepoFolder repo)
    {
        try
        {
            var file = FileOf(repo);
            if (File.Exists(file) && AwJson.Deserialize<LearnedRouteFact[]>(File.ReadAllBytes(file), json) is { IsSuccess: true } read)
            {
                var hashes = new Dictionary<string, string?>(StringComparer.Ordinal);
                return [.. read.Value.Where(static f => f is { SourceHashes.Count: > 0, Path.Length: > 0 }).Select(f =>
                    f.SourceHashes.All(p => string.Equals(p.Value, Hash(repo, p.Key, hashes), StringComparison.Ordinal))
                        ? f : new LearnedRouteFact(f.Path, RouteFactState.Stale, f.SourceHashes))];
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Unavailable evidence proves nothing.
        }

        return [];
    }

    internal static string? Hash(RepoFolder repo, string file, Dictionary<string, string?> hashes)
    {
        if (!hashes.TryGetValue(file, out var hash))
        {
            hash = repo.Read(file) is { } bytes ? Convert.ToHexStringLower(SHA256.HashData(bytes)) : null;
            hashes.Add(file, hash);
        }

        return hash;
    }

    private string FileOf(RepoFolder repo) => Path.Combine(_folder, Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(repo.Root))) + ".json");
}
