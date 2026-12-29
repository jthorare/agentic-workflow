using System.Text;

namespace Aw.Sindri.Infrastructure.Workshop;

/// <summary>The last lines a step printed, on both of its outputs. They stay as they are in memory; <see cref="WorkshopMask"/> makes them fit to show.</summary>
internal sealed class WorkshopOutput
{
    private const int MaxLines = 50;
    private const int MaxLength = 8000;

    private readonly Lock _gate = new();
    private readonly Queue<string> _lines = new();

    /// <summary>The lines, oldest first.</summary>
    /// <returns>At most 50.</returns>
    internal IReadOnlyList<string> Last()
    {
        lock (_gate)
        {
            return [.. _lines];
        }
    }

    /// <summary>Reads an output to its end. What a line has beyond 8000 characters is dropped, so an app can't fill Sindri's memory.</summary>
    /// <param name="reader">The output.</param>
    /// <returns>When it ended.</returns>
    internal async Task Read(TextReader reader)
    {
        var chunk = new char[4096];
        var line = new StringBuilder();
        try
        {
            for (int read; (read = await reader.ReadAsync(chunk).ConfigureAwait(false)) > 0;)
            {
                foreach (var c in chunk.AsSpan(0, read))
                {
                    Take(line, c);
                }
            }
        }
        catch (Exception e) when (e is IOException or ObjectDisposedException or OperationCanceledException)
        {
            // the app is gone; what it printed until now stays
        }

        if (line.Length > 0)
        {
            Add(line);
        }
    }

    private void Take(StringBuilder line, char c)
    {
        if (c == '\n')
        {
            Add(line);
        }
        else if (c != '\r' && line.Length < MaxLength)
        {
            _ = line.Append(c);
        }
    }

    private void Add(StringBuilder line)
    {
        lock (_gate)
        {
            _lines.Enqueue(line.ToString());
            if (_lines.Count > MaxLines)
            {
                _ = _lines.Dequeue();
            }
        }

        _ = line.Clear();
    }
}
