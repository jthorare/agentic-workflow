using System.Security.Cryptography;
using System.Text;
using Aw.Context.Core.Extract;
using Aw.Context.Core.Models;
using Aw.Context.Core.Trust;
using Aw.Kernel;

namespace Aw.Context.Infrastructure.Labeling;

/// <summary>
/// Remembers what the labeler answered (q149: model calls happen at setup and on new data only). A cluster's key is the sha256 of the files the model would be shown, scrubbed
/// the way <see cref="ModelLabeler"/> scrubs them, never the cluster's positional id (one new slot renumbers every later one). Hits come back under the cluster's current id; only
/// misses go to the inner labeler, and what it names is saved. A cluster the token cap kept from the pick is saved apart, with the model's names, so a later pass
/// asks only the pick about it. A cache that can't be read is all misses and one that can't be written still returns the labels: the build never fails on it.
/// </summary>
/// <param name="inner">The labeler asked about the misses.</param>
/// <param name="cache">The saved labels.</param>
/// <param name="scrubbers">Builds the scrubbers the keys are made through.</param>
/// <param name="choice">The Jev pick, asked once per pass whether it can go out (a pass with no key is keyed apart from one that asked Jev), or null when the host has none.</param>
internal sealed class CachingLabeler(ILabeler inner, ILabelCache cache, IScrubberFactory scrubbers, IChoicePort? choice = null) : ILabeler
{
    public async ValueTask<Result<LabelPass>> Label(IReadOnlyList<FileCluster> clusters, IReadOnlyList<ScrubPattern> extraPatterns, int maxTokens, LabelOptions? options, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(clusters);
        var built = scrubbers.For(extraPatterns);
        if (built.IsError)
        {
            return built.Error;
        }

        // One question per pass; a pick that is on but cannot go out (no key) is keyed apart, so the key arriving later misses once and Jev runs.
        var unavailable = choice is not null && options is { Pick: true } ? await choice.Unavailable(ChoiceKind.Labeling, cancellationToken).ConfigureAwait(false) : null;
        var keys = clusters.Select(c => Key(c, built.Value.Egress, options, unavailable)).ToList();
        var (hits, misses, missKeys) = Split(clusters, keys, await Saved(keys, cancellationToken).ConfigureAwait(false));
        if (misses.Count == 0)
        {
            return new LabelPass(hits);
        }

        var asked = await inner.Label(await WithWaitingNames(misses, missKeys, built.Value.Egress, cancellationToken).ConfigureAwait(false), extraPatterns, maxTokens, options, cancellationToken).ConfigureAwait(false);
        if (asked.IsError)
        {
            // A model error with answers in hand is an incomplete pass, not a failed one.
            return hits.Count > 0 ? new LabelPass(hits, Complete: false) : asked.Error;
        }

        // best effort: a cache that can't be written costs the next build a model call, never this one its labels
        _ = await cache.Save(Entries(asked.Value, missKeys), cancellationToken).ConfigureAwait(false);

        return asked.Value with { Labels = [.. hits, .. asked.Value.Labels] };
    }

    // The waiting keys are looked up for the misses only.
    private async ValueTask<List<FileCluster>> WithWaitingNames(List<FileCluster> misses, Dictionary<string, string> missKeys, IEgressScrubber egress, CancellationToken cancellationToken)
    {
        var waiting = await Saved([.. missKeys.Values.Select(Owed)], cancellationToken).ConfigureAwait(false);
        return [.. misses.Select(c => waiting.TryGetValue(Owed(missKeys[c.Id.Value]), out var names) ? c with { Candidates = Names(names, egress) } : c)];
    }

    // A cache that can't be read is all misses.
    private async ValueTask<IReadOnlyDictionary<string, string>> Saved(List<string> keys, CancellationToken cancellationToken)
    {
        var found = await cache.Find(keys, cancellationToken).ConfigureAwait(false);
        return found.IsError ? new Dictionary<string, string>(StringComparer.Ordinal) : found.Value;
    }

    // Saved names go out to Jev again, so they pass the patterns in force now: the owner may have added one since they were saved.
    private static List<string> Names(string saved, IEgressScrubber egress) =>
        [.. saved.Split('\n').Select(n => LabelPrompt.Clean(egress.Scrub(n).Text)).Where(static n => n.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase)];

    // The key of a cluster whose names still wait for the pick, apart from the finished label's key: that one always holds plain text.
    private static string Owed(string key) => key + "/pick";

    // A finished label under the cluster's key; for one the pick still owes, the model's names, a line each (a cleaned label holds no line break).
    private static List<KeyValuePair<string, string>> Entries(LabelPass pass, Dictionary<string, string> missKeys)
    {
        var owed = pass.Unpicked.Select(static c => c.Id.Value).ToHashSet(StringComparer.Ordinal);
        return
        [
            .. pass.Labels.Where(l => missKeys.ContainsKey(l.Id.Value) && !owed.Contains(l.Id.Value)).Select(l => KeyValuePair.Create(missKeys[l.Id.Value], l.Label)),
            .. pass.Unpicked.Where(c => missKeys.ContainsKey(c.Id.Value)).Select(c => KeyValuePair.Create(Owed(missKeys[c.Id.Value]), string.Join('\n', c.Candidates))),
        ];
    }

    private static (List<ClusterLabel> Hits, List<FileCluster> Misses, Dictionary<string, string> MissKeys) Split(
        IReadOnlyList<FileCluster> clusters, List<string> keys, IReadOnlyDictionary<string, string> saved)
    {
        var hits = new List<ClusterLabel>();
        var misses = new List<FileCluster>();
        var missKeys = new Dictionary<string, string>(StringComparer.Ordinal);
        for (var i = 0; i < clusters.Count; i++)
        {
            if (saved.TryGetValue(keys[i], out var label))
            {
                hits.Add(new ClusterLabel(clusters[i].Id, label));
            }
            else
            {
                misses.Add(clusters[i]);
                missKeys[clusters[i].Id.Value] = keys[i];
            }
        }

        return (hits, misses, missKeys);
    }

    // A pick the port says is off is the off key; one with no key is its own, so the key arriving later is one deliberate miss. Both keep one candidate: nothing was offered to Jev.
    private static (string Mode, int Candidates) Mode(LabelOptions? options, string? unavailable) => options switch
    {
        not { Pick: true } => ("off", 1),
        _ when string.Equals(unavailable, ChoiceReasons.Off, StringComparison.Ordinal) => ("off", 1),
        _ when string.Equals(unavailable, ChoiceReasons.NoKey, StringComparison.Ordinal) => ("jev-nokey", 1),
        _ => ("jev", options.Candidates),
    };

    // The pick mode and the candidate count are in the key: flipping either is a deliberate full miss (a label chosen by Jev is not the model's single label). The file-derived name is the safe candidate, so it is in too, scrubbed like the files.
    internal static string Key(FileCluster cluster, IEgressScrubber egress, LabelOptions? options = null, string? unavailable = null)
    {
        var (mode, candidates) = Mode(options, unavailable);
        var name = cluster.FileName is { } fileName ? egress.Scrub(fileName).Text : string.Empty;
        var files = cluster.Files.Take(LabelPrompt.FilesPerCluster).Select(f => egress.Scrub(f).Text);
        var text = string.Create(System.Globalization.CultureInfo.InvariantCulture, $"label-v1\n{mode}\n{candidates}\n{name}\n") + string.Join('\n', files);
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
    }
}
