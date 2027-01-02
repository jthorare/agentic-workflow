using System.Globalization;
using Aw.Sindri.Contracts.Context.Http;
using Aw.Sindri.Core;
using Aw.Sindri.Host.Commands.Context;
using Aw.Sindri.Host.Text;
using ContextErrors = Aw.Sindri.Contracts.Context.ContextApiErrors;

namespace Aw.Sindri.Host.Commands;

/// <summary>
/// 'sindri context …' (context spec §8.5, §8.6): clients of GET /sindri/context/query and /sindri/context/sources. Exit 0
/// when results came back (possibly degraded or empty); 1 for attention (not running, an unknown or out-of-scope
/// anchor, a refused question, session reads off); 2 for a tool error (an invalid profile, the store, every source
/// down) and usage errors. 'sources sync' is a job verb (<see cref="ContextJobVerbs"/>).
/// </summary>
/// <param name="client">The API client.</param>
/// <param name="output">Where the verbs write.</param>
internal sealed class ContextVerbs(ControlPlaneClient client, Output output)
{
    internal Task<int> Run(string[] args, CancellationToken ct) => args switch
    {
        ["query", .. var rest] => Query(rest, ct),
        ["sources", "status"] => Sources(json: false, ct),
        ["sources", "status", "--json"] => Sources(json: true, ct),
        _ => output.Error(SindriErrors.UnknownVerb.With($"'context {string.Join(' ', args)}' is not a context command: context query <text> | context show|neighbors|path | context eval probes | context sources status | context sources sync | context map import|export|status")),
    };

    private async Task<int> Query(string[] rest, CancellationToken ct)
    {
        var parsed = QueryArguments.Parse(rest);
        if (parsed.IsError)
        {
            return await Failed(parsed.Error).ConfigureAwait(false);   // a refused question (006) is attention (1); a usage error stays 2
        }

        var answer = await client.Get<ContextResult>("/sindri/context/query" + parsed.Value.QueryString, ct).ConfigureAwait(false);
        if (answer.IsError)
        {
            return await Failed(answer.Error).ConfigureAwait(false);
        }

        return parsed.Value.Json
            ? await output.Raw(answer.Value.Body, 0).ConfigureAwait(false)
            : await output.Text(ContextText.Render(answer.Value.Value), 0).ConfigureAwait(false);
    }

    private async Task<int> Sources(bool json, CancellationToken ct)
    {
        var answer = await client.Get<SourcesView>("/sindri/context/sources", ct).ConfigureAwait(false);
        if (answer.IsError)
        {
            return await Failed(answer.Error).ConfigureAwait(false);
        }

        return json
            ? await output.Raw(answer.Value.Body, 0).ConfigureAwait(false)
            : await output.Text(ContextText.Render(answer.Value.Value), 0).ConfigureAwait(false);
    }

    private async Task<int> Failed(Kernel.Error error)
    {
        var code = await output.Error(QueryFlagHints.Add(error)).ConfigureAwait(false);
        return error.Code == "SND-API-001" || ContextErrors.Attention.Contains(error.Code) ? 1 : code;
    }

    /// <summary>The query's arguments: the words of the question, then its flags; the query string they make.</summary>
    /// <param name="QueryString">'?q=…&amp;depth=…', every value escaped.</param>
    /// <param name="Json">True for --json.</param>
    internal sealed record QueryArguments(string QueryString, bool Json)
    {
        private static readonly Dictionary<string, string> _valuedKeys = new(StringComparer.Ordinal)
        {
            ["--node"] = "node",
            ["--item"] = "item",
            ["--symbol"] = "symbol",
            ["--depth"] = "depth",
            ["--hops"] = "hops",
            ["--concept"] = "concept",
            ["--budget"] = "budget",
            ["--diff"] = "diff",
            ["--repo"] = "repo",
            ["--map-version"] = "mapVersion",
            ["--limit"] = "limit",
            ["--offset"] = "offset",
        };

        internal static Kernel.Result<QueryArguments> Parse(string[] args)
        {
            var words = new List<string>();
            var pairs = new List<(string Key, string Value)>();
            var json = false;
            for (var i = 0; i < args.Length; i++)
            {
                switch (args[i])
                {
                    case "--json":
                        json = true;
                        break;
                    case "--draft":
                        pairs.Add(("draft", "true"));
                        break;
                    case var valued when _valuedKeys.TryGetValue(valued, out var key) && i + 1 < args.Length:
                        pairs.Add((key, args[++i]));
                        break;
                    case var flag when flag.StartsWith("--", StringComparison.Ordinal):
                        return SindriErrors.InvalidInput.With($"'{flag}' isn't a context query flag (or it needs a value): --node K | --item I | --symbol S | --diff BASE..HEAD [--repo R] | --depth N | --hops H | --concept ID | --budget N | --map-version V | --draft | --limit N | --offset N | --json");
                    default:
                        words.Add(args[i]);
                        break;
                }
            }

            return Finish(words, pairs, json);
        }

        private static Kernel.Result<QueryArguments> Finish(List<string> words, List<(string Key, string Value)> pairs, bool json)
        {
            if (Misspelled(pairs) is { } refused)
            {
                return refused;
            }

            if (words.Count > 0)
            {
                pairs.Insert(0, ("q", string.Join(' ', words)));
            }

            var query = EncodedQuery(pairs);
            return query.IsError ? query.Error : new QueryArguments(query.Value, json);
        }

        // A range that is not two shas, or a repo without a diff, is refused here as the engine would: nothing is sent.
        private static Kernel.Error? Misspelled(List<(string Key, string Value)> pairs)
        {
            var range = pairs.Find(p => p.Key == "diff").Value;
            if (range is not null && !ContextQueryFlags.IsRange(range))
            {
                return ContextErrors.QueryInvalid.With(ContextQueryFlags.DiffMessage);
            }

            return range is null && pairs.Exists(p => p.Key == "repo")
                ? ContextErrors.QueryInvalid.With(ContextQueryFlags.RepoMessage + " (CLI: --diff BASE..HEAD --repo R)") : null;
        }

        private static Kernel.Result<string> EncodedQuery(List<(string Key, string Value)> pairs)
        {
            foreach (var (key, value) in pairs)
            {
                if (!ContextQueryFlags.FitsQueryUrl(value))
                {
                    var flag = key == "q" ? "the question" : "--" + key;
                    return ContextErrors.QueryInvalid.With(string.Create(CultureInfo.InvariantCulture,
                        $"{flag} is over {ContextQueryFlags.MaxEncodedText} characters once percent-encoded for the query (shorten it)"));
                }
            }

            return UrlQuery.Of(pairs.Select(static p => (p.Key, (string?)p.Value)));
        }
    }
}
