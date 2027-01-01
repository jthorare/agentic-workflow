namespace Aw.CodeIndex.Core;

/// <summary>The fixed limits of the code index (spec §5.1, §7.1, §16); not profile keys, like CodeRules in Context. Passing one fails that file or the build with a count, never a hang.</summary>
public static class CodeIndexRules
{
    /// <summary>Hits a symbol search returns when the caller names no limit; a caller may ask for any number.</summary>
    public const int DefaultSymbolHits = 200;

    /// <summary>Most edges a callers or callees walk returns per level.</summary>
    public const int MaxEdgesPerLevel = 1_000;

    /// <summary>Most exact clones, and most near clones, one similar-code answer lists.</summary>
    public const int MaxClones = 1_000;

    /// <summary>Most file paths one SymbolVectors read takes.</summary>
    public const int MaxSymbolVectorPaths = 2_000;

    /// <summary>Most candidates an ambiguous call keeps as edges; 'candidates' keeps the true count.</summary>
    public const int MaxAmbiguousEdges = 64;

    /// <summary>Most symbols one file may hold before it is left unparsed.</summary>
    public const int MaxSymbolsPerFile = 100_000;

    /// <summary>Most call sites one file may hold before it is left unparsed.</summary>
    public const int MaxCallSitesPerFile = 500_000;

    /// <summary>The longest a build or the publish of an embed run waits for the repo's index lock before it ends with SND-CODEIDX-016.</summary>
    public static readonly TimeSpan IndexLockWait = TimeSpan.FromMinutes(10);

    /// <summary>Files written per transaction.</summary>
    public const int FileBatchSize = 200;

    /// <summary>A stored signature is cut at this many characters.</summary>
    public const int SignatureMaxCharacters = 2_000;

    /// <summary>An embedded text (name, signature and body) is cut at this many characters.</summary>
    public const int EmbedTextMaxCharacters = 6_000;

    /// <summary>Texts per embedding request.</summary>
    public const int EmbedBatchSize = 32;

    /// <summary>Symbols an embed run reads from the index at a time.</summary>
    public const int EmbedPageSize = 4_096;

    /// <summary>How long an embed run keeps its vectors beside the index before it publishes them: each publish copies and checks the whole index file (issue 6335).</summary>
    public static readonly TimeSpan EmbedPublishInterval = TimeSpan.FromMinutes(15);

    /// <summary>A symbol with fewer tokens has no MinHash and no clone rows.</summary>
    public const int MinCloneTokens = 30;

    /// <summary>Hashes in a MinHash.</summary>
    public const int MinHashLength = 64;

    /// <summary>LSH bands (of four rows each).</summary>
    public const int MinHashBands = 16;

    /// <summary>The estimated Jaccard similarity at or above which two symbols are near clones.</summary>
    public const double NearCloneThreshold = 0.8;

    /// <summary>
    /// A new symbol with fewer tokens is never checked for duplicates, and an indexed one with fewer is never named as one (issue 4928).
    /// 16, not 25 (issue 5544): a small helper, a selector or a one-expression query fragment runs 16 to 24 tokens, and a one-line
    /// arithmetic or accessor helper stays under 16. Below <see cref="MinCloneTokens"/> only an identical shape matches (no MinHash).
    /// </summary>
    public const int MinDuplicateTokens = 16;

    /// <summary>Most clone candidates the duplicate check reads again at the head for one new symbol, best first.</summary>
    public const int MaxDuplicateCandidates = 20;

    /// <summary>A file over this many bytes at the diff's head is not read for the duplicate check.</summary>
    public const int MaxDiffFileBytes = 2 * 1024 * 1024;

    /// <summary>Most blobs the parse quarantine keeps per repo; the oldest go first (spec §9 CI12).</summary>
    public const int MaxQuarantined = 100;

    /// <summary>The index schema version; a different one is rebuilt, never migrated.</summary>
    public const int SchemaVersion = 1;
}
