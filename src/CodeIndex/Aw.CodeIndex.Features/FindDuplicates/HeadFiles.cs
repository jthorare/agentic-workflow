using Aw.CodeIndex.Core.Model;
using Aw.CodeIndex.Core.Ports;
using Aw.CodeIndex.Core.Similarity;
using Aw.CodeIndex.Core.Values;
using Aw.Kernel;

namespace Aw.CodeIndex.Features.FindDuplicates;

/// <summary>Reads and parses files at the diff's head once each, for one duplicate check: generated files, files no parser reads and files a parser gave up on read as none.</summary>
/// <param name="diff">Reads a file at the head.</param>
/// <param name="parsers">The index's parsers.</param>
/// <param name="path">The checkout or worktree.</param>
/// <param name="at">The repo and the head commit.</param>
internal sealed class HeadFiles(IRepoDiff diff, IReadOnlyList<ISymbolParser> parsers, string path, (RepoName Repo, CommitSha Head) at)
{
    private readonly Dictionary<string, HeadFile?> _files = new(StringComparer.Ordinal);

    /// <summary>The file at the head, parsed.</summary>
    /// <param name="file">The repo-relative path.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The file, or null when it is absent, generated, not code a parser reads, or left unparsed.</returns>
    internal async ValueTask<Result<HeadFile?>> Get(string file, CancellationToken cancellationToken)
    {
        if (_files.TryGetValue(file, out var known))
        {
            return known;
        }

        var parser = DuplicateRules.IsGeneratedPath(file) ? null : parsers.FirstOrDefault(p => p.Handles(file));
        var text = parser is null ? Results.Success<string?>(value: null) : await diff.Text(path, at.Head, file, cancellationToken).ConfigureAwait(false);
        if (text.IsError)
        {
            return text.Error;
        }

        var read = text.Value is { } body && parser is not null && !DuplicateRules.IsGeneratedText(body) ? Parse(parser, file, body, cancellationToken) : null;
        _files[file] = read;
        return read;
    }

    private HeadFile? Parse(ISymbolParser parser, string file, string text, CancellationToken cancellationToken)
    {
        var parsed = parser.Parse(file, text, cancellationToken);
        return parsed is { IsSuccess: true, Value: { Skip: null } outcome }
            ? new HeadFile(file, text, outcome.Symbols, SymbolRefs.Assign(at.Repo, file, outcome.Symbols))
            : null;
    }
}
