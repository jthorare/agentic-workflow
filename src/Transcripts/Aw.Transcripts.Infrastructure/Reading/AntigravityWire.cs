using System.Text;
using Aw.Transcripts.Core.Prompts;
using Aw.Transcripts.Core.Turns;

namespace Aw.Transcripts.Infrastructure.Reading;

/// <summary>Selected agy 1.5 protobuf fields. Never extract reasoning, tool arguments or results.</summary>
internal static class AntigravityWire
{
    private static readonly UTF8Encoding _utf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    internal static void Append(ParsedFile file, int line, byte[] payload, DateTimeOffset fallback, Func<string, string> scrub)
    {
        try
        {
            var metadata = Field(payload, 5);
            var seconds = Scalar(Field(metadata, 1));
            var at = seconds > 0 ? DateTimeOffset.FromUnixTimeSeconds(seconds) : fallback;
            if (seconds > 0)
            {
                file.Saw(at);   // why: the fallback is when the file was written, which says nothing about when the conversation began
            }

            var entry = Scalar(payload) switch
            {
                14 => Human(file, line, at, Field(payload, 19), scrub),
                15 => Assistant(line, at, Field(Field(payload, 20), 1), scrub),
                132 => Tool(line, at, Field(Field(metadata, 4), 2), scrub),
                _ => null,
            };
            if (entry is not null)
            {
                file.Entries.Add(entry);
            }
        }
        catch (Exception ex) when (ex is InvalidDataException or ArgumentException or OverflowException)
        {
            file.SkippedLines++;
        }
    }

    private static TranscriptEntry Human(ParsedFile file, int line, DateTimeOffset at, ReadOnlySpan<byte> input, Func<string, string> scrub)
    {
        var body = Field(Field(input, 3), 1);
        var text = _utf8.GetString(body.IsEmpty ? Field(input, 2) : body).Trim();
        return !file.IsSubagent && PromptText.IsTyped(text)
            ? new TranscriptEntry(line, at, EntryKind.Human, scrub(text), [])
            : new TranscriptEntry(line, at, EntryKind.MachinePrompt, "", []);
    }

    private static TranscriptEntry? Assistant(int line, DateTimeOffset at, ReadOnlySpan<byte> text, Func<string, string> scrub) =>
        text.IsEmpty ? null : new TranscriptEntry(line, at, EntryKind.Assistant, scrub(_utf8.GetString(text)), []);

    private static TranscriptEntry? Tool(int line, DateTimeOffset at, ReadOnlySpan<byte> name, Func<string, string> scrub) =>
        name.Length is 0 or > 256 ? null : new TranscriptEntry(line, at, EntryKind.Assistant, "", [scrub(_utf8.GetString(name))]);

    private static long Scalar(ReadOnlySpan<byte> bytes) =>
        bytes.IsEmpty || Varint(ref bytes) != 8 ? 0 : Varint(ref bytes);

    private static ReadOnlySpan<byte> Field(ReadOnlySpan<byte> bytes, int number)
    {
        while (!bytes.IsEmpty)
        {
            var tag = Varint(ref bytes);
            if ((tag & 7) == 0)
            {
                _ = Varint(ref bytes);
                continue;
            }

            var size = (tag & 7) switch
            {
                1 => 8,
                2 => checked((int)Varint(ref bytes)),
                5 => 4,
                _ => throw new InvalidDataException(),
            };
            if (size > bytes.Length)
            {
                throw new InvalidDataException();
            }

            if (tag == (number * 8) + 2)
            {
                return bytes[..size];
            }

            bytes = bytes[size..];
        }

        return [];
    }

    private static long Varint(ref ReadOnlySpan<byte> bytes)
    {
        long value = 0;
        for (var shift = 0; shift < 63 && !bytes.IsEmpty; shift += 7)
        {
            var next = bytes[0];
            bytes = bytes[1..];
            value |= (long)(next & 127) << shift;
            if (next < 128)
            {
                return value;
            }
        }

        throw new InvalidDataException();
    }
}
