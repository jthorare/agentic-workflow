using Aw.Context.Core;
using Aw.Context.Core.Code;
using Aw.Context.Core.Extract;

namespace Aw.Context.Features.GetCode;

/// <summary>The two steps both lexical rules share: ask git which files name a term (chunked), then read a candidate's text through the repo reader (deny globs enforced there).</summary>
internal sealed class LexicalCandidates(ICodeSearch search, IRepoReader repos)
{
    private const int Chunk = CodeRules.MaxTermsPerCall;

    /// <summary>The most candidate files one batch read holds: a batch is one answer in memory and one git call inside its time limit. The candidate cap is 500, so a rule reads in two batches at most.</summary>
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
    /// Reads the candidates' texts at the run's commit and gives each to <paramref name="take"/> in candidate order until it returns false. The files are read
    /// <see cref="ReadBatchSize"/> at a time through the reader's batch call: with git that is two processes a batch, where one read a file was one process a file
    /// (issue 5500: 107 of them for one request, and a process start costs far more on macOS than on Linux). A batch the reader can't give falls back to one read a file,
    /// so one unreadable file costs only itself. When the token ends the run, the batches already taken stay taken.
    /// </summary>
    internal async ValueTask Texts(LexicalRun run, IReadOnlyList<string> paths, Func<string, string?, bool> take, CancellationToken cancellationToken)
    {
        foreach (var batch in paths.Chunk(ReadBatchSize))
        {
            var unread = batch.Where(p => !run.Texts.ContainsKey(p)).Distinct(StringComparer.Ordinal).ToList();
            if (unread.Count > 0)
            {
                await Read(run, unread, cancellationToken).ConfigureAwait(false);
            }

            foreach (var path in batch)
            {
                if (!take(path, run.Texts.GetValueOrDefault(path)))
                {
                    return;
                }
            }
        }
    }

    private async ValueTask Read(LexicalRun run, List<string> unread, CancellationToken cancellationToken)
    {
        var read = await repos.ReadBatch(run.Repo, run.Commit, unread, cancellationToken).ConfigureAwait(false);
        if (read.IsError)
        {
            await Fanout.ForEach(unread, (path, token) => Text(run, path, token), static (_, _) => true, cancellationToken).ConfigureAwait(false);
            return;
        }

        foreach (var file in read.Value)
        {
            run.Texts[file.Path] = Cut(file.Text);
        }
    }

    /// <summary>A file's text at the run's commit (at most 512,000 characters), or null when it can't be read.</summary>
    internal async ValueTask<string?> Text(LexicalRun run, string path, CancellationToken cancellationToken)
    {
        if (run.Texts.TryGetValue(path, out var known))
        {
            return known;
        }

        var read = await repos.Read(run.Repo, run.Commit, path, cancellationToken).ConfigureAwait(false);
        var text = read.IsError ? null : Cut(read.Value);
        run.Texts[path] = text;
        return text;
    }

    private static string Cut(string text) => text.Length > CodeRules.MaxFileChars ? text[..CodeRules.MaxFileChars] : text;
}
