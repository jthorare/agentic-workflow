using System.Text;
using Aw.Context.Core.Code;
using Aw.Context.Infrastructure.Git;

namespace Aw.Context.Tests.Infrastructure;

/// <summary>Issue 5500: the replies of 'git cat-file --batch' are read one at a time, so what is held doesn't grow with the files.</summary>
[Trait("Lane", "unit")]
public sealed class BlobRepliesTests
{
    private const string Id = "0123456789abcdef0123456789abcdef01234567";

    [Fact]
    public async Task A_file_of_600_MB_never_needs_more_than_4_MB()
    {
        const long size = 600_000_000;
        const long limit = 4_000_000;
        var replies = new BlobReplies(new RepliesStream(Encoding.UTF8.GetBytes($"{Id} blob {size}\n"), size), CodeRules.MaxFileChars);
        var before = GC.GetAllocatedBytesForCurrentThread();   // every read completes at once, so all of it runs on this thread; what was allocated bounds what was held

        var text = await replies.Next(TestContext.Current.CancellationToken);

        Assert.InRange(GC.GetAllocatedBytesForCurrentThread() - before, 1, limit);
        Assert.Equal(CodeRules.MaxFileChars, text!.Length);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    [InlineData(1000)]
    public async Task Replies_split_anywhere_read_the_same(int step)
    {
        var ct = TestContext.Current.CancellationToken;
        var output = new MemoryStream();
        foreach (var text in (string[])["\uFEFFbeta ünï €\r\n", string.Empty, "two\nlines\n"])
        {
            var bytes = Encoding.UTF8.GetBytes(text);
            output.Write(Encoding.UTF8.GetBytes($"{Id} blob {bytes.Length}\n"));
            output.Write(bytes);
            output.Write("\n"u8);
        }

        output.Write(Encoding.UTF8.GetBytes($"{Id} missing\n{Id} blob 4\nlast\n"));
        var replies = new BlobReplies(new RepliesStream(output.ToArray(), fill: 0, step), maxChars: 8);

        Assert.Equal("beta ünï", await replies.Next(ct));   // the byte order mark doesn't count
        Assert.Equal(string.Empty, await replies.Next(ct));
        Assert.Equal("two\nline", await replies.Next(ct));
        Assert.Null(await replies.Next(ct));
        Assert.Equal("last", await replies.Next(ct));
        _ = await Assert.ThrowsAsync<InvalidDataException>(async () => await replies.Next(ct));
    }

    // The given bytes, then 'fill' times the letter a and a newline, at most 'step' bytes a read.
    private sealed class RepliesStream(byte[] start, long fill, int step = int.MaxValue) : Stream
    {
        private readonly long _length = start.Length + (fill == 0 ? 0 : fill + 1);
        private long _at;

        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => throw new NotSupportedException();

        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }

        public override int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));

        public override int Read(Span<byte> buffer)
        {
            var count = (int)Math.Min(Math.Min(buffer.Length, step), _length - _at);
            if (_at < start.Length)
            {
                count = (int)Math.Min(count, start.Length - _at);
                start.AsSpan((int)_at, count).CopyTo(buffer);
            }
            else
            {
                buffer[..count].Fill((byte)'a');
            }

            _at += count;
            return count;
        }

        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) => ValueTask.FromResult(Read(buffer.Span));

        public override void Flush() => throw new NotSupportedException();

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}
