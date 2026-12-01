using Aw.CodeIndex.Core.Facade;
using Aw.Kernel;
using Aw.Kernel.Services;

namespace Aw.Sindri.Features.CodeIndexReads;

/// <summary>
/// The calls into the given files from files outside them: the symbols each file defines (one facade read), then each symbol's callers at depth 1.
/// A caller whose file is one of the given paths is dropped; each given file keeps at most the per-file cap of rows, and the answer says when it cut.
/// </summary>
internal sealed class GetCodeFileCallersService(CodeIndexScopes scopes, ICodeIndex index) : IService<GetCodeFileCallersRequest, CodeFileCallersView>
{
    public async ValueTask<Result<CodeFileCallersView>> Handle(GetCodeFileCallersRequest request, CancellationToken cancellationToken)
    {
        var repo = CodeIndexInputs.RequiredRepo(request.Repo);
        var paths = CodeIndexInputs.Paths(request.Paths);
        var perFile = CodeIndexInputs.PerFile(request.PerFile);
        if (repo.IsError || paths.IsError || perFile.IsError)
        {
            return repo.IsError ? repo.Error : paths.IsError ? paths.Error : perFile.Error;
        }

        var scope = await scopes.Current(cancellationToken).ConfigureAwait(false);
        if (scope.IsError)
        {
            return scope.Error;
        }

        var files = await index.FileSymbols(scope.Value, repo.Value, paths.Value, cancellationToken).ConfigureAwait(false);
        if (files.IsError)
        {
            return files.Error;
        }

        var inside = paths.Value.ToHashSet(StringComparer.Ordinal);
        var rows = new List<CodeFileCallerRow>();
        var unresolved = 0;
        var truncated = false;
        foreach (var file in files.Value.Files)
        {
            var found = await OutsideCallers(scope.Value, file, inside, perFile.Value, cancellationToken).ConfigureAwait(false);
            if (found.IsError)
            {
                return found.Error;
            }

            rows.AddRange(found.Value.Rows);
            unresolved += found.Value.Unresolved;
            truncated |= found.Value.Truncated;
        }

        return CodeIndexEgress.For(new CodeFileCallersView(files.Value.Stamp, rows, unresolved, truncated), scope.Value.Caller.Kind == CallerKind.Session);
    }

    private async ValueTask<Result<Found>> OutsideCallers(CodeIndexScope scope, FileSymbolsEntry file, HashSet<string> inside, int perFile, CancellationToken cancellationToken)
    {
        var rows = new List<CodeFileCallerRow>();
        var unresolved = 0;
        var truncated = false;
        foreach (var symbol in file.Symbols)
        {
            var calls = await index.Callers(scope, symbol.Ref, CallDepth.One, includeImplementations: false, cancellationToken).ConfigureAwait(false);
            if (calls.IsError)
            {
                return calls.Error;
            }

            unresolved += calls.Value.UnresolvedCount;
            truncated |= calls.Value.Truncated;
            foreach (var edge in calls.Value.Edges)
            {
                if (edge.Other is { } caller && !inside.Contains(caller.File))
                {
                    rows.Add(CodeFileCallerRow.From(symbol, caller, edge));
                }
            }
        }

        return new Found([.. rows.Take(perFile)], unresolved, truncated || rows.Count > perFile);
    }

    private sealed record Found(IReadOnlyList<CodeFileCallerRow> Rows, int Unresolved, bool Truncated);
}
