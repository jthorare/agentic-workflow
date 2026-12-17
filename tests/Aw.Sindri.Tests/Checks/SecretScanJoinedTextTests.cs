using Aw.Redaction;
using Aw.Sindri.Core.Checks;
using Aw.Sindri.Core.Text;
using Aw.Sindri.Infrastructure.Text;

namespace Aw.Sindri.Tests.Checks;

/// <summary>#5283: which lines the staged scan joins to read a private key, so its cost stays linear in the size of the diff, and what it does with a joined text it can't trust or that comes from a binary file.</summary>
[Trait("Lane", "unit")]
public sealed class SecretScanJoinedTextTests
{
    private const string Rule = "X-1";

    [Fact]
    public void Lines_with_no_BEGIN_line_are_never_joined()
    {
        var finder = new RecordingFinder();

        _ = SecretScan.Findings(Rule, MadeUpKey.Added("a.txt", 1, Enumerable.Range(0, 50).Select(MadeUpKey.BodyLine)), finder);

        Assert.Empty(finder.Joined);
    }

    [Fact]
    public void A_run_of_BEGIN_lines_joins_each_line_once()
    {
        var finder = new RecordingFinder();
        var block = MadeUpKey.FileLines("RSA");
        IReadOnlyList<string> texts = ["before", .. block, .. block, .. block];

        _ = SecretScan.Findings(Rule, MadeUpKey.Added("a.txt", 1, texts), finder);

        var joined = string.Join('\n', block);
        Assert.Equal([joined, joined, joined], finder.Joined, StringComparer.Ordinal);
    }

    [Fact]
    public void A_joined_text_whose_scan_could_not_finish_is_a_finding_at_its_BEGIN_line()
    {
        var finder = new RecordingFinder { CompletesJoined = false };

        var found = SecretScan.Findings(Rule, MadeUpKey.Added("a.txt", 4, ["before", MadeUpKey.Begin("RSA"), "after"]), finder);

        var finding = Assert.Single(found);
        Assert.Equal(5, finding.Line);
    }

    [Fact]
    public void Another_rules_hit_in_a_joined_text_gives_nothing()
    {
        var finder = new RecordingFinder { JoinedHits = [new SecretHit("github-token", string.Empty, "made-up")] };

        var found = SecretScan.Findings(Rule, MadeUpKey.Added("a.txt", 1, [MadeUpKey.Begin("RSA"), "after"]), finder);

        Assert.Empty(found);
    }

    [Fact]
    public void A_key_over_several_lines_of_a_binary_file_is_one_finding()
    {
        IReadOnlyList<string> texts = ["\0\u0001", .. MadeUpKey.FileLines("RSA"), "\0"];

        var found = SecretScan.Findings(Rule, [.. MadeUpKey.Added("blob.bin", 1, texts).Select(static l => l with { InBinaryFile = true })], new RedactingSecretFinder(Redactor.Default));

        var finding = Assert.Single(found);
        Assert.Equal(2, finding.Line);
    }

    [Fact]
    public void A_key_on_one_line_of_a_binary_file_is_one_finding()
    {
        IReadOnlyList<string> texts = ["\0\u0001", string.Join(' ', MadeUpKey.FileLines("RSA")), MadeUpKey.BodyLine(4), "\0"];

        var found = SecretScan.Findings(Rule, [.. MadeUpKey.Added("blob.bin", 1, texts).Select(static l => l with { InBinaryFile = true })], new RedactingSecretFinder(Redactor.Default));

        var finding = Assert.Single(found);
        Assert.Equal(2, finding.Line);
    }

    // Finds nothing in a single line and records every joined text (the only one with a line break).
    private sealed class RecordingFinder : ISecretFinder
    {
        internal List<string> Joined { get; } = [];

        internal bool CompletesJoined { get; init; } = true;

        internal IReadOnlyList<SecretHit> JoinedHits { get; init; } = [];

        public IReadOnlyList<SecretHit> Find(string text, out bool complete) => Record(text, out complete);

        public IReadOnlyList<SecretHit> FindFixedPrefix(string text, out bool complete) => Record(text, out complete);

        private IReadOnlyList<SecretHit> Record(string text, out bool complete)
        {
            if (!text.Contains('\n', StringComparison.Ordinal))
            {
                complete = true;
                return [];
            }

            Joined.Add(text);
            complete = CompletesJoined;
            return JoinedHits;
        }
    }
}
