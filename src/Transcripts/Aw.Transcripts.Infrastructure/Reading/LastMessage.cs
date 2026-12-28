using Aw.Transcripts.Core.Turns;

namespace Aw.Transcripts.Infrastructure.Reading;

/// <summary>The last thing an agent said: the text after its last tool use, without what it wrote between earlier ones.</summary>
internal static class LastMessage
{
    /// <summary>The last run of texts with no tool use or prompt between them; null when the agent wrote none.</summary>
    internal static string? Of(IEnumerable<TranscriptEntry> entries)
    {
        List<string> texts = [];
        var closed = false;
        foreach (var entry in entries)
        {
            if (entry.Kind == EntryKind.Assistant && !string.IsNullOrWhiteSpace(entry.Text))
            {
                if (closed)
                {
                    texts.Clear();
                }

                texts.Add(entry.Text);
                closed = false;
            }

            closed |= entry.Kind != EntryKind.Assistant || entry.Tools.Count > 0;   // one entry can hold a text and then a tool use
        }

        return texts.Count > 0 ? string.Join('\n', texts) : null;
    }
}
