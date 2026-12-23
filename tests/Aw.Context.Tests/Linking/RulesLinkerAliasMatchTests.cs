using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Aw.Context.Core.Graph;
using Aw.Context.Core.Linking;
using Aw.Context.Core.Results;
using Aw.Context.Core.Sources;
using Aw.Context.Testing.Graph;

namespace Aw.Context.Tests.Linking;

/// <summary>The alias match allocates nothing per word position and finds what the first version of it found (#5852).</summary>
public sealed class RulesLinkerAliasMatchTests
{
    private static readonly RecordKey _record = RecordKey.From("linear:issue/0e5a1b00-0000-4000-8000-000000000103");

    private static readonly string[] _texts =
    [
        string.Empty,
        "the of and",
        "credit note",
        "note note credit note",
        "Note, CREDIT; note: (credits) -- Notes!",
        "credit_note credit-note creditnote credit\nnote",
        "Invoices and the invoice of an invoice2 INVOICE",
        "a b c d",
        "ÉCOLE école payments/payment.payment",
    ];

    private static readonly string[] _aliases =
    [
        string.Empty,
        "  ",
        "the of",
        "credit note",
        "Credit Notes",
        "note credit",
        "note note",
        "note note credit note credit note credit",
        "credit-note",
        "creditnote",
        "invoice",
        "invoice2",
        "the invoice",
        "école",
        "payment payment",
        "d",
        "c d e",
    ];

    // The match as it was before #5852.
    private static bool Before(List<string> words, List<string> alias)
    {
        for (var start = 0; alias.Count > 0 && start + alias.Count <= words.Count; start++)
        {
            if (words.GetRange(start, alias.Count).SequenceEqual(alias, StringComparer.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    private static GraphSnapshot Concepts() => new GraphBuilder().Node("concept:invoicing", "Invoicing").Build();

    private static PinAliases Pin(params string[] aliases) => new(ConceptId.From("invoicing"), aliases);

    [Fact, Trait("Lane", "unit")]
    public void Every_alias_matches_the_texts_it_matched_before()
    {
        foreach (var text in _texts)
        {
            var words = RulesLinker.Significant(text);
            var expected = _aliases.Where(a => Before(words, RulesLinker.Significant(a))).ToList();

            Assert.Equal(expected, RulesLinker.Matching(text, _aliases), StringComparer.Ordinal);
            Assert.Equal(expected, RulesLinker.Matching(text, _aliases), StringComparer.Ordinal);
        }
    }

    [Fact, Trait("Lane", "unit")]
    public void The_first_alias_of_a_pin_that_matches_is_still_its_evidence()
    {
        var pin = Pin("missing", "  ", "Credit Notes", "note");

        var link = Assert.Single(RulesLinker.Aliases(_record, "Print the credit note.", Concepts(), [pin]));

        Assert.Equal(Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes("Credit Notes"))), link.SpanHash);
    }

    [Fact, Trait("Lane", "unit")]
    public void Looking_for_more_aliases_in_a_long_text_allocates_next_to_nothing_more()
    {
        var text = string.Join(' ', Enumerable.Range(0, 5000).Select(i => "word" + i.ToString(CultureInfo.InvariantCulture)));
        string[] one = ["absent phrase0"];
        var many = Enumerable.Range(0, 50).Select(i => "absent phrase" + i.ToString(CultureInfo.InvariantCulture)).ToArray();

        var extra = Allocated(text, many) - Allocated(text, one);

        Assert.True(extra < 64 * 1024, string.Create(CultureInfo.InvariantCulture, $"49 more aliases over 5000 words allocated {extra} bytes more"));
    }

    // The second call of the same words: whatever is kept per alias is there already.
    private static long Allocated(string text, string[] words)
    {
        _ = RulesLinker.Matching(text, words);
        var before = GC.GetAllocatedBytesForCurrentThread();
        _ = RulesLinker.Matching(text, words);
        return GC.GetAllocatedBytesForCurrentThread() - before;
    }
}
