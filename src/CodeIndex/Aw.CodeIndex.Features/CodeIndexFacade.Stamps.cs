using Aw.CodeIndex.Core;
using Aw.CodeIndex.Core.Facade;
using Aw.CodeIndex.Core.Model;
using Aw.CodeIndex.Core.Planning;
using Aw.Kernel;

namespace Aw.CodeIndex.Features;

public sealed partial class CodeIndexFacade
{
    /// <inheritdoc />
    public async ValueTask<Result<IReadOnlyList<StructureStampCheck>>> StructureStamps(CodeIndexScope scope, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(scope);
        if (parsers is null)
        {
            return CodeIndexErrors.IndexNotBuilt.With("no parsers are registered, so there is no current structure stamp");
        }

        var parserVersions = StructureStamp.ParserVersions(parsers.Select(p => p.Version));
        var checks = new List<StructureStampCheck>(scope.Repos.Count);
        foreach (var repo in scope.Repos)
        {
            var header = await store.ReadHeader(repo.Name, cancellationToken).ConfigureAwait(false);
            if (header.IsError && !IsDamaged(header.Error))
            {
                return header.Error;
            }

            var current = StructureStamp.WithModel(StructureStamp.Compute(parserVersions, repo.Settings.UtilityGlobs, []), embedder.IdentityFor(repo.Settings.Embeddings));
            checks.Add(Check(repo.Name, header.IsError ? null : header.Value, current));
        }

        return checks;
    }

    private static StructureStampCheck Check(Core.Values.RepoName repo, IndexHeader? header, string current)
    {
        if (header is null)
        {
            return new StructureStampCheck(repo, Changed: false, Stored: null, current);
        }

        var stored = header.Layers.FirstOrDefault(l => l.Layer == LayerName.Structure)?.Stamp;
        return new StructureStampCheck(repo, !string.Equals(stored, current, StringComparison.Ordinal), stored, current);
    }
}
