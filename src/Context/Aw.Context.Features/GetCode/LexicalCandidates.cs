using Aw.Context.Core;
using Aw.Context.Core.Code;
using Aw.Context.Core.Extract;

namespace Aw.Context.Features.GetCode;

/// <summary>The two steps both lexical rules share: ask git which files name a term (chunked), then read a candidate's text through the repo reader (deny globs enforced there).</summary>
internal sealed class LexicalCandidates(ICodeSearch search, IRepoReader repos)
{
    private const int Chunk = CodeRules.MaxTermsPerCall;

    /// <summary>The most candidate files one batch read names: its paths are the arguments of one git call, and it has one time limit. The candidate cap is 500, so a rule reads in two batches at most.</summary>
    internal const int ReadBatchSize = 250;

    /// <summary>The files within the query's paths that name any term, in ordinal order, at most the query's cap.</summary>
    /// <returns>The files and whether more matched; null after a failed search (the pass has noted it).</returns>
    internal async ValueTask<(List<string> Paths, bool Cut)?> Find(LexicalRun run, CandidateQuery query, CancellationToken cancellationToken)
    {
        var paths = new List<string>();
        var cut = false;
        foreach (var terms in query.Terms.Chunk(Chunk))
        {
            foreach (var within in query.Within.Chunk(Chunk))
            {
                var hits = await search.FilesNaming(new CodeSearchQuery(run.Repo, run.Commit, terms, within, query.Max) { Resolved = true }, cancellationToken).ConfigureAwait(false);
                if (hits.IsError)
                {
                    run.Pass.Fail(hits.Error.Code, hits.Error.Code == ContextErrors.CommitUnknown.Code, query.Source);
                    return null;
                }

                paths.AddRange(hits.Value.Paths.Where(p => !run.Repo.Denies(p)));
                cut |= hits.Value.Truncated;
            }
        }

        var distinct = paths.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToList();
        return (distinct.Take(query.Max).ToList(), cut || distinct.Count > query.Max);
    }

    /// <summary>
    /// Reads the candidates' texts (at most 512,000 characters each) at the run's commit and gives each to <paramref name="take"/> in candidate order, null when it can't be read.
    /// The files are read <see cref="ReadBatchSize"/> at a time through the reader's batch call: with git that is two processes a batch, where one read a file was one process a file
    /// (issue 5500: 107 of them for one request, and a process start costs far more on macOS than on Linux). No text is kept after <paramref name="take"/> returns, so the
    /// files' sizes don't add up. When a batch stops early, the rest of it is read one file at a time. When the token ends the run, the files already taken stay taken.
    /// </summary>
    internal async ValueTask Texts(LexicalRun run, IReadOnlyList<string> paths, Action<string, string?> take, CancellationToken cancellationToken)
    {
        foreach (var batch in paths.Chunk(ReadBatchSize))
        {
            var taken = 0;
            var read = await repos.ReadEach(run.Repo, run.Commit, batch, new FileTake(CodeRules.MaxFileChars, (path, text) =>
            {
                taken++;
                take(path, text);
            }), cancellationToken).ConfigureAwait(false);
            if (read.IsError)
            {
                await Singles(run, batch[taken..], take, cancellationToken).ConfigureAwait(false);
            }
        }
    }

    // A few files at a time, so only those few are in memory and a deadline costs only the ones in flight.
    private async ValueTask Singles(LexicalRun run, string[] paths, Action<string, string?> take, CancellationToken cancellationToken)
    {
        foreach (var few in paths.Chunk(Fanout.Degree))
        {
            await Fanout.ForEach(few, (path, token) => Text(run, path, token), (path, text) =>
            {
                take(path, text);
                return true;
            }, cancellationToken).ConfigureAwait(false);
        }
    }

    private async ValueTask<string?> Text(LexicalRun run, string path, CancellationToken cancellationToken)
    {
        var read = await repos.Read(run.Repo, run.Commit, path, cancellationToken).ConfigureAwait(false);
        return read.IsError ? null : read.Value.Length > CodeRules.MaxFileChars ? read.Value[..CodeRules.MaxFileChars] : read.Value;
    }
}
