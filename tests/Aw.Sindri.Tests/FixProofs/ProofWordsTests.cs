using Aw.Kernel.Testing;
using Aw.Sindri.Core.FixProofs;

namespace Aw.Sindri.Tests.FixProofs;

/// <summary>A person reads what a check does and what it expects, without knowing the script (issue 7049).</summary>
[Lane(TestLane.Unit)]
public sealed class ProofWordsTests
{
    [Fact]
    public void Every_step_says_what_it_does_and_what_it_expects() => Assert.Equal(
        [
            "Window: desktop, phone",
            "Stored in the browser first: theme = \"dark\"",
            "1. Open /orders. Expects the element \"save\" to show.",
            "2. Type \"2\" into the element \"amount\". Expects the field \"amount\" to hold \"2\".",
            "3. Click the button \"Save\". Expects the text \"Saved\" to show.",
            "4. Press Escape in the text \"Notes\". Expects the text \"Error\" not to show.",
            "5. Click the element \"row\" (number 2). Expects the address to be /orders/2.",
        ],
        ProofWords.Of(
            """{"viewports":["desktop","phone"],"localStorage":{"theme":"dark"},"steps":[""" +
            """{"action":"goto","target":"/orders","expectedState":{"kind":"testid-visible","testId":"save"}},""" +
            """{"action":"fill","target":"amount","value":"2","expectedState":{"kind":"input-value","testId":"amount","value":"2"}},""" +
            """{"action":"click","target":"role:button|Save","expectedState":{"kind":"text-visible","text":"Saved"}},""" +
            """{"action":"press","key":"Escape","target":"text:Notes","expectedState":{"kind":"text-absent","text":"Error"}},""" +
            """{"action":"click","target":"row","index":1,"expectedState":{"kind":"url-path","path":"/orders/2"}}]}"""),
        StringComparer.Ordinal);

    [Fact]
    public void What_has_no_words_is_shown_as_written_and_a_long_value_says_how_much_is_cut()
    {
        var lines = ProofWords.Of($$"""{"steps":[{"action":"hover","target":"a\nb"},{"action":"goto","target":"/{{new string('x', 299)}}"}]}""");

        Assert.Equal("""1. {"action":"hover","target":"a\nb"}. Expects nothing.""", lines[0]);
        Assert.EndsWith("x… (100 more characters). Expects nothing.", lines[1], StringComparison.Ordinal);
    }
}
