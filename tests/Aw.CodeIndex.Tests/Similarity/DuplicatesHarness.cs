using Aw.CodeIndex.Core;
using Aw.CodeIndex.Core.Embedding;
using Aw.CodeIndex.Core.Facade;
using Aw.CodeIndex.Core.Ports;
using Aw.CodeIndex.Core.Values;
using Aw.CodeIndex.Features.BuildCodeIndex;
using Aw.CodeIndex.Features.FindDuplicates;
using Aw.CodeIndex.Infrastructure.Parsing;
using Aw.CodeIndex.Testing;
using Aw.Kernel;
using Microsoft.Extensions.Time.Testing;

namespace Aw.CodeIndex.Tests.Similarity;

/// <summary>The duplicate check over the fakes and the real C# parser: the base commit is indexed, the head commit is the branch.</summary>
internal sealed class DuplicatesHarness
{
    public const string Checkout = "/work/shop";

    public static readonly RepoName Name = RepoName.From("shop");
    public static readonly CommitSha Base = CommitSha.From("1111111111111111111111111111111111111111");
    public static readonly CommitSha Head = CommitSha.From("2222222222222222222222222222222222222222");

    private readonly FakeRepoSnapshot _snapshot = new();
    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2026, 12, 15, 9, 0, 0, TimeSpan.Zero));
    private readonly CSharpParser _parser = new();
    private readonly TypeScriptParser _script = new();

    public FakeIndexStore Store { get; } = new();

    /// <summary>The base index's build report, once <see cref="Branch"/> indexed.</summary>
    public BuildReport? Report { get; private set; }

    public FakeRepoDiff Diff { get; } = new FakeRepoDiff().WithCheckout(Checkout, Checkout);

    public static CodeIndexScope Scope => new([new CodeIndexRepo(Name, Checkout, CodeIndexSettings.Default)], new CodeIndexCaller(CallerKind.Service, Repo: null));

    public FindDuplicatesService Service => new(Diff, Store, [_parser, _script]);

    /// <summary>Indexes the base files, and records them as the default branch's tip and <paramref name="head"/> as HEAD.</summary>
    public async Task<DuplicatesHarness> Branch(IReadOnlyDictionary<string, string> @base, IReadOnlyDictionary<string, string> head, bool indexed = true, IGraphRunner? graph = null)
    {
        _ = Diff.WithCommit("refs/heads/main", Base, @base).WithCommit("HEAD", Head, head);
        if (indexed)
        {
            foreach (var (path, text) in @base)
            {
                _ = _snapshot.WithFile(Base, path, text);
            }

            var scrubber = new FakeBodyScrubber();
            var build = new BuildCodeIndexService(new FakeRepoHeads(), _snapshot, new StructureWriter(_snapshot, [_parser, _script], new FakeParseQuarantine(), scrubber), new BuildLayers(new EmbeddingsLayer(new FakeEmbedder(), _clock), new GraphLayer(_snapshot, _clock, scrubber, graph)), Store, _clock);
            Report = (await build.Handle(new BuildCodeIndexRequest(Scope.Repos[0], Base, new Progress<string>()), TestContext.Current.CancellationToken)).Value;
        }

        return this;
    }

    public async Task<Result<DuplicatesAnswer>> Check(CodeIndexScope? scope = null)
        => await Service.Check(scope ?? Scope, new DuplicatesQuery(Checkout), TestContext.Current.CancellationToken);
}
