namespace Aw.Sindri.Core.Memory;

/// <summary>The write-time rule: a fact very similar to an existing one with the same tags refreshes it instead of adding a row.</summary>
public static class MemoryDedupe
{
    /// <summary>The cosine similarity at and above which two facts with the same tags are one fact. Provisional: calibrated over tests/fixtures/memory/pairs.json, which holds hand-made vectors, not the pinned model's real output.</summary>
    public const float Threshold = 0.9f;

    /// <summary>The cosine similarity of two vectors.</summary>
    /// <param name="left">The first vector.</param>
    /// <param name="right">The second vector.</param>
    /// <returns>A value from -1 to 1; 0 when either vector is empty or zero.</returns>
    public static float Similarity(ReadOnlyMemory<float> left, ReadOnlyMemory<float> right)
    {
        if (left.Length == 0 || left.Length != right.Length)
        {
            return 0f;
        }

        double dot = 0, leftNorm = 0, rightNorm = 0;
        var a = left.Span;
        var b = right.Span;
        for (var i = 0; i < a.Length; i++)
        {
            dot += a[i] * b[i];
            leftNorm += a[i] * a[i];
            rightNorm += b[i] * b[i];
        }

        return leftNorm == 0 || rightNorm == 0 ? 0f : (float)(dot / (Math.Sqrt(leftNorm) * Math.Sqrt(rightNorm)));
    }

    /// <summary>Whether two tag lists are the same set (case-insensitive, order and repeats ignored).</summary>
    /// <param name="left">The first list.</param>
    /// <param name="right">The second list.</param>
    /// <returns>True when they hold the same tags.</returns>
    public static bool SameTags(IReadOnlyList<string> left, IReadOnlyList<string> right)
    {
        ArgumentNullException.ThrowIfNull(left);
        ArgumentNullException.ThrowIfNull(right);
        return left.ToHashSet(StringComparer.OrdinalIgnoreCase).SetEquals(right);
    }

    /// <summary>Finds the existing fact a new one duplicates.</summary>
    /// <param name="vector">The new fact's vector.</param>
    /// <param name="tags">The new fact's tags.</param>
    /// <param name="existing">The unexpired facts of the memory.</param>
    /// <returns>The most similar fact with the same tags at or above <see cref="Threshold"/>, or null.</returns>
    public static MemoryFact? FindDuplicate(ReadOnlyMemory<float> vector, IReadOnlyList<string> tags, IReadOnlyList<MemoryFact> existing)
    {
        ArgumentNullException.ThrowIfNull(existing);
        MemoryFact? best = null;
        var bestScore = Threshold;
        foreach (var fact in existing)
        {
            if (fact.Embedding.IsEmpty || !SameTags(fact.Tags, tags))
            {
                continue;
            }

            var score = Similarity(vector, fact.Embedding);
            if (score >= bestScore)
            {
                best = fact;
                bestScore = score;
            }
        }

        return best;
    }

    /// <summary>Finds the existing fact with the same scope and content hash, which needs no vector.</summary>
    /// <param name="provenance">The new fact's provenance.</param>
    /// <param name="existing">The unexpired facts of the memory.</param>
    /// <returns>The first fact with the same non-null scope and hash, or null when the new fact has none.</returns>
    public static MemoryFact? FindExact(MemoryProvenance provenance, IReadOnlyList<MemoryFact> existing)
    {
        ArgumentNullException.ThrowIfNull(provenance);
        ArgumentNullException.ThrowIfNull(existing);
        if (provenance.Scope is null || provenance.ContentHash is null)
        {
            return null;
        }

        return existing.FirstOrDefault(f =>
            string.Equals(f.Provenance.Scope, provenance.Scope, StringComparison.Ordinal) &&
            string.Equals(f.Provenance.ContentHash, provenance.ContentHash, StringComparison.Ordinal));
    }

    /// <summary>
    /// <see cref="FindExact(MemoryProvenance, IReadOnlyList{MemoryFact})"/> for a fact about to be written, with the hash checked against the text on both sides: a caller's hash that isn't the hash of its own text, or a stored fact whose
    /// hash isn't the hash of its text, is no match. So a wrong or forged hash never swallows a write or attaches it to another fact's text; the fact is added, or caught by the vector check.
    /// </summary>
    /// <param name="incoming">The fact being written.</param>
    /// <param name="existing">The unexpired facts of the memory.</param>
    /// <returns>The existing fact with the same scope whose text hashes to the incoming text's hash, or null.</returns>
    public static MemoryFact? FindExact(MemoryFact incoming, IReadOnlyList<MemoryFact> existing)
    {
        ArgumentNullException.ThrowIfNull(incoming);
        ArgumentNullException.ThrowIfNull(existing);
        if (incoming.Provenance.ContentHash is not { } hash || !string.Equals(hash, MemoryContentHash.Of(incoming.Text), StringComparison.Ordinal))
        {
            return null;
        }

        return FindExact(incoming.Provenance, existing) is { } found && string.Equals(MemoryContentHash.Of(found.Text), hash, StringComparison.Ordinal) ? found : null;
    }

    /// <summary>The trust level a refresh raises an existing fact to: the same text written again by a more trusted writer (the owner after an agent) must not stay at the lower level.</summary>
    /// <param name="existing">The fact already stored.</param>
    /// <param name="incoming">The fact whose write refreshed it.</param>
    /// <returns>The incoming level when both facts share a scope and content hash (the same text, not a near match) and it is higher than the stored one (a null level reads as agent-written), otherwise null. A level never goes down.</returns>
    public static MemoryTrustLevel? Upgrades(MemoryFact existing, MemoryFact incoming)
    {
        ArgumentNullException.ThrowIfNull(existing);
        ArgumentNullException.ThrowIfNull(incoming);
        if (FindExact(incoming.Provenance, [existing]) is null)
        {
            return null;   // a near-vector match is a different text: it never lends its writer's trust to the stored one
        }

        var now = existing.Provenance.TrustLevel ?? MemoryTrustLevel.AgentWritten;
        return incoming.Provenance.TrustLevel is { } next && next > now ? next : null;
    }
}
