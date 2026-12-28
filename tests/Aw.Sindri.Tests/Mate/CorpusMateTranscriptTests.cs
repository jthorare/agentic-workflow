using Aw.Kernel.Testing;
using Aw.Redaction;
using Aw.Sindri.Host.Models;
using Aw.Transcripts.Core.Messages;
using Aw.Transcripts.Core.Ports;

namespace Aw.Sindri.Tests.Mate;

/// <summary>Transcript text on its way to a phone (issue 5668): no secret and no control character gets through, not even one that hides the other.</summary>
[Lane(TestLane.Unit)]
public sealed class CorpusMateTranscriptTests
{
    private const string Head = "ghp_abcdefghij";
    private const string Tail = "klmnopqrstuvwxyz0123456789";

    [Theory]
    [InlineData(Head + "\u0007" + Tail)]
    [InlineData(Head + "\u001b[31m" + Tail)]
    [InlineData(Head + "\u202E" + Tail)]
    [InlineData(Head + Tail)]
    public async Task A_secret_with_a_control_character_inside_is_scrubbed(string secret)
    {
        var text = await Read("key " + secret + " end");

        Assert.DoesNotContain(Head + Tail, text, StringComparison.Ordinal);
        Assert.DoesNotContain(Tail, text, StringComparison.Ordinal);
        Assert.StartsWith("key ", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Control_characters_and_text_direction_marks_go_and_line_ends_stay() =>
        Assert.Equal("one\n\ttwo three", await Read("one\n\ttwo\u0000\u0008 \u001b]0;title\u0007\u202Ethree\u2069"));

    private static async Task<string> Read(string text)
    {
        var read = await new CorpusMateTranscript(new Says(text), Redactor.Default).Read("s", after: null, most: 50, TestContext.Current.CancellationToken);
        return Assert.Single(read?.Lines ?? []).Text;
    }

    [Fact]
    public async Task Older_text_is_cleaned_the_same_way_and_keeps_the_next_place()
    {
        var read = await new CorpusMateTranscript(new Says("key " + Head + "\u0007" + Tail), Redactor.Default).ReadBefore("s", before: 9, most: 50, TestContext.Current.CancellationToken);

        Assert.DoesNotContain(Tail, Assert.Single(read?.Lines ?? []).Text, StringComparison.Ordinal);
        Assert.Equal(5, read?.Before);
    }

    private sealed class Says(string text) : ISessionMessages
    {
        public ValueTask<SessionMessages?> ReadBefore(string agentSession, long before, int most, CancellationToken cancellationToken) =>
            ValueTask.FromResult<SessionMessages?>(new SessionMessages([new SessionMessage(1, FromHuman: false, KnownInstants.Epoch, text)], Earlier: true, More: false) { Before = 5 });

        public ValueTask<SessionMessages?> Read(string agentSession, long? after, int most, CancellationToken cancellationToken) =>
            ValueTask.FromResult<SessionMessages?>(new SessionMessages([new SessionMessage(1, FromHuman: false, KnownInstants.Epoch, text)], Earlier: false, More: false));
    }
}
