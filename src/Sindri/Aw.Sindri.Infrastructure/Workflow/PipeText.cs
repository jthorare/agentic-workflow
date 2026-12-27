using System.Text;

namespace Aw.Sindri.Infrastructure.Workflow;

/// <summary>The text of a child's output pipe, readable before the pipe ends: a process that the child left behind can hold it open long after the child is gone.</summary>
internal sealed class PipeText
{
    private readonly StringBuilder _text = new();
    private bool _taken;

    private PipeText(StreamReader pipe, CancellationToken cancellationToken)
    {
        Ended = Read(pipe, cancellationToken);
    }

    /// <summary>Completes when the pipe has ended.</summary>
    internal Task Ended { get; }

    /// <summary>Starts to read <paramref name="pipe"/>.</summary>
    internal static PipeText Of(StreamReader pipe, CancellationToken cancellationToken) => new(pipe, cancellationToken);

    /// <summary>What has arrived. The pipe is still emptied after this, so a process that writes to it never blocks, but nothing more is kept.</summary>
    internal string Take()
    {
        lock (_text)
        {
            _taken = true;
            return _text.ToString();
        }
    }

    private async Task Read(StreamReader pipe, CancellationToken cancellationToken)
    {
        var buffer = new char[4096];
        int read;
        while ((read = await pipe.ReadAsync(buffer, cancellationToken).ConfigureAwait(false)) > 0)
        {
            lock (_text)
            {
                if (!_taken)
                {
                    _ = _text.Append(buffer, 0, read);
                }
            }
        }
    }
}
