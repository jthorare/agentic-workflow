using System.Globalization;
using Aw.CodeIndex.Core;
using Aw.CodeIndex.Core.Model;
using Aw.CodeIndex.Core.Ports;
using Aw.CodeIndex.Core.Similarity;
using Aw.CodeIndex.Core.Values;
using Aw.Kernel;
using Aw.Kernel.Services;

namespace Aw.CodeIndex.Features.FindDuplicates;

/// <summary>
/// The duplicate check (issue 4928): parses the files a branch changes at its head with the index's own parsers, keeps the
/// symbols the diff adds or mostly rewrites (at least <see cref="CodeIndexRules.MinDuplicateTokens"/> tokens), and asks the
/// index for symbols of the same normalized shape (identifiers and literals blanked) or a shared MinHash band. Each match is read
/// again at the head, so a symbol the branch moved or deleted is never named, and kept only when the two call the same names
/// (<see cref="DuplicateJudge"/>). Deterministic, no model, read-only.
/// </summary>
/// <param name="diff">The branch as a diff, and files at its head.</param>
/// <param name="store">The index files.</param>
/// <param name="parsers">The index's parsers.</param>
public sealed partial class FindDuplicatesService(IRepoDiff diff, IIndexStore store, IEnumerable<ISymbolParser> parsers) : IService<FindDuplicatesRequest, DuplicatesAnswer>
{
    private readonly ISymbolParser[] _parsers = [.. parsers];

    /// <inheritdoc />
    public async ValueTask<Result<DuplicatesAnswer>> Handle(FindDuplicatesRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var checkout = await diff.MainCheckout(request.Path, cancellationToken).ConfigureAwait(false);
        if (checkout.IsError)
        {
            return checkout.Error;
        }

        var repo = request.Scope.Repos.FirstOrDefault(r => SamePath(r.Path, checkout.Value));
        if (repo is null)
        {
            return DuplicatesAnswer.NotIndexed(repo: null, $"the repo at {checkout.Value} is not in Sindri's profile (fix: sindri repo add {checkout.Value})");
        }

        var opened = await store.OpenRead(repo.Name, cancellationToken).ConfigureAwait(false);
        if (opened.IsError)
        {
            return string.Equals(opened.Error.Code, CodeIndexErrors.IndexNotBuilt.Code, StringComparison.Ordinal)
                ? DuplicatesAnswer.NotIndexed(repo.Name, $"no code index for {repo.Name.Value} yet")
                : opened.Error;
        }

        await using (opened.Value.ConfigureAwait(false))
        {
            return await Check(opened.Value, repo.Name, request, cancellationToken).ConfigureAwait(false);
        }
    }

    private async ValueTask<Result<DuplicatesAnswer>> Check(IIndexReader reader, RepoName repo, FindDuplicatesRequest request, CancellationToken cancellationToken)
    {
        var changes = await diff.Changes(request.Path, request.Base, request.Head, cancellationToken).ConfigureAwait(false);
        if (changes.IsError)
        {
            return changes.Error;
        }

        var heads = new HeadFiles(diff, _parsers, request.Path, (repo, changes.Value.Head));
        var fresh = await Fresh(heads, changes.Value.Files, cancellationToken).ConfigureAwait(false);
        if (fresh.IsError)
        {
            return fresh.Error;
        }

        var check = new Pass(reader, heads, fresh.Value.Select(f => f.Ref).ToHashSet(), new HashSet<string>(StringComparer.Ordinal));
        var findings = new List<DuplicateFinding>();
        foreach (var symbol in fresh.Value)
        {
            var found = await Match(check, symbol, cancellationToken).ConfigureAwait(false);
            if (found.IsError)
            {
                return found.Error;
            }

            if (found.Value is { } finding)
            {
                findings.Add(finding);
            }
        }

        var commit = reader.Header.Meta.Commit;
        var note = string.Create(CultureInfo.InvariantCulture, $"checked {fresh.Value.Count} new or rewritten symbols at {Short(changes.Value.Head)} against the index at {Short(commit)}: {findings.Count} duplicates");
        return new DuplicatesAnswer(DuplicatesState.Ok, repo, commit, changes.Value.Base, changes.Value.Head, fresh.Value.Count, findings, note);
    }

    /// <summary>The symbols the diff adds or mostly rewrites, in path then source order.</summary>
    private static async ValueTask<Result<List<FreshSymbol>>> Fresh(HeadFiles heads, IReadOnlyList<ChangedFile> files, CancellationToken cancellationToken)
    {
        var fresh = new List<FreshSymbol>();
        foreach (var file in files.Where(f => !f.Deleted && f.AddedLines.Count > 0))
        {
            var head = await heads.Get(file.Path, cancellationToken).ConfigureAwait(false);
            if (head.IsError)
            {
                return head.Error;
            }

            if (head.Value is not { } read)
            {
                continue;
            }

            for (var i = 0; i < read.Symbols.Count; i++)
            {
                if (read.Refs[i] is { } reference && IsSubject(read.Symbols[i], file.AddedLines))
                {
                    fresh.Add(new FreshSymbol(read, read.Symbols[i], reference));
                }
            }
        }

        return fresh;
    }

    /// <summary>A callable symbol over the token floor with at least half its lines added.</summary>
    private static bool IsSubject(ParsedSymbol symbol, IReadOnlyList<int> added)
        => IsCallable(symbol.Kind) && symbol.Tokens.Count >= CodeIndexRules.MinDuplicateTokens && symbol.ShapeHash.Length > 0
            && AddedWithin(added, symbol.StartLine, symbol.EndLine) * 2 >= symbol.EndLine - symbol.StartLine + 1;

    private static bool IsCallable(SymbolKind kind)
        => kind is not (SymbolKind.Class or SymbolKind.Record or SymbolKind.Struct or SymbolKind.Interface or SymbolKind.Enum or SymbolKind.GraphSymbol);

    private static int AddedWithin(IReadOnlyList<int> added, int first, int last) => added.Count(l => l >= first && l <= last);

    private static bool SamePath(string left, string right) => string.Equals(Normalized(left), Normalized(right), StringComparison.Ordinal);

    private static string Normalized(string path) => Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));

    private static string Short(CommitSha commit) => commit.Value[..12];
}
