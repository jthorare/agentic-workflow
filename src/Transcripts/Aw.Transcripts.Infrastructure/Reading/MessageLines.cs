using System.Text;
using Aw.Transcripts.Core.Messages;
using Aw.Transcripts.Core.Turns;

namespace Aw.Transcripts.Infrastructure.Reading;

/// <summary>Whole transcript lines in file order, and the messages in them, each known by where its line starts.</summary>
/// <param name="reader">The provider's line reader.</param>
internal sealed class MessageLines(ILineReader reader)
{
    private readonly ParsedFile _parsed = new();

    // The start of the line each entry first came from. why: Codex replaces an entry when its second record comes, and the message keeps its position
    private readonly List<long> _starts = [];

    public void Add(ReadOnlySpan<byte> bytes, long at)
    {
        var line = Encoding.UTF8.GetString(bytes);
        if (string.IsNullOrWhiteSpace(line))
        {
            return;
        }

        // the number is only a label here: a message is known by where its line starts
        TranscriptFileReader.ReadLine(reader, _starts.Count + 1, line, _parsed);
        while (_starts.Count < _parsed.Entries.Count)
        {
            _starts.Add(at);
        }
    }

    public List<SessionMessage> Messages() =>
        [.. _parsed.Entries.Zip(_starts)
            .Where(static e => e.First is { Kind: EntryKind.Human or EntryKind.Assistant, Text.Length: > 0 })
            .Select(static e => new SessionMessage(e.Second, e.First.Kind == EntryKind.Human, e.First.At, e.First.Text))];
}
