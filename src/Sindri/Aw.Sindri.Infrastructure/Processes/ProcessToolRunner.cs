using System.ComponentModel;
using System.Diagnostics;
using System.Text;

namespace Aw.Sindri.Infrastructure.Processes;

/// <summary>IToolRunner over System.Diagnostics.Process: no shell, standard output captured, standard error read line by line (handed to the caller's callback, and kept, up to a cap, for a caller that classifies a failure by it).</summary>
internal sealed class ProcessToolRunner : IToolRunner
{
    private const int ErrorCap = 16 * 1024;

    /// <inheritdoc />
    public ToolRun Run(string fileName, IReadOnlyList<string> arguments, TimeSpan timeout, ToolRunOptions? options = null, CancellationToken cancellationToken = default)
    {
        if (cancellationToken.IsCancellationRequested)
        {
            return ToolRun.Cancelled;
        }

        var start = ChildEnvironment.Start(fileName, arguments, options?.Environment);
        start.RedirectStandardInput = true;
        start.RedirectStandardOutput = true;
        start.RedirectStandardError = true;
        if (options?.WorkingDirectory is { } directory)
        {
            start.WorkingDirectory = directory;
        }

        Process? process;
        try
        {
            process = Process.Start(start);
        }
        catch (Win32Exception)
        {
            return ToolRun.Missing;   // not on PATH
        }

        if (process is null)
        {
            return ToolRun.Missing;
        }

        using (process)
        {
            return Wait(process, timeout, options, cancellationToken);
        }
    }

    // Text for the tool's standard input (how a secret reaches a tool without being an argument).
    private static void Feed(Process process, string? input)
    {
        try
        {
            if (input is not null)
            {
                process.StandardInput.Write(input);
            }

            process.StandardInput.Close();   // flushes: a tool that prompts reads end of input instead of waiting for a terminal
        }
        catch (IOException)
        {
            // the tool closed its input early (the flush on close throws too); its exit code says what it made of what it read
        }
    }

    private static ToolRun Wait(Process process, TimeSpan timeout, ToolRunOptions? options, CancellationToken cancellationToken)
    {
        var standardErrorLine = options?.StandardErrorLine;
        Feed(process, options?.StandardInput);
        var output = options?.StandardOutputTail is { } tail ? ReadTail(process.StandardOutput, tail) : process.StandardOutput.ReadToEndAsync(CancellationToken.None);
        var error = DrainLines(process.StandardError, standardErrorLine, options?.StandardErrorTail);
        var killedByCancel = false;
        using var registration = cancellationToken.Register(() =>
        {
            if (process.HasExited)
            {
                return;   // it finished on its own before the cancel: its result stands
            }

            Volatile.Write(ref killedByCancel, value: true);
            Kill(process);
        });
        if (!process.WaitForExit(timeout))
        {
            Kill(process);
            process.WaitForExit();
            return ToolRun.TimedOut;
        }

        process.WaitForExit();   // flushes the redirected streams
#pragma warning disable RS0030 // the child has exited, so its streams reach end of file at once; this short-lived tool leaves no grandchild holding the pipe
        var errorText = error.GetAwaiter().GetResult();
        var text = output.GetAwaiter().GetResult();
#pragma warning restore RS0030
        return Volatile.Read(ref killedByCancel) ? ToolRun.Cancelled : new ToolRun(ToolOutcome.Exited, process.ExitCode, text, errorText);
    }

    // why: a command that prints without end must not grow this process without end; only the last 'keep' characters are held (a cut one starts with a '(cut) ' marker)
    private static async Task<string> ReadTail(StreamReader reader, int keep)
    {
        var kept = new StringBuilder();
        var cut = false;
        var chunk = new char[8192];
        int read;
        while ((read = await reader.ReadAsync(chunk.AsMemory(), CancellationToken.None).ConfigureAwait(false)) > 0)
        {
            _ = kept.Append(chunk, 0, read);
            if (kept.Length > keep * 2)
            {
                _ = kept.Remove(0, kept.Length - keep);
                cut = true;
            }
        }

        if (kept.Length > keep)
        {
            _ = kept.Remove(0, kept.Length - keep);
            cut = true;
        }

        return cut ? "(cut) " + kept : kept.ToString();
    }

    private static async Task<string> DrainLines(StreamReader reader, Action<string>? onLine, int? tail)
    {
        var kept = new StringBuilder();
        while (await reader.ReadLineAsync().ConfigureAwait(false) is { } line)
        {
            onLine?.Invoke(line);
            if (tail is { } keep)
            {
                _ = kept.Append(line).Append('\n');
                if (kept.Length > keep * 2)
                {
                    CutFront(kept, keep);
                }
            }
            else if (kept.Length < ErrorCap)
            {
                _ = kept.Append(line).Append('\n');   // the rest is still drained so the tool never blocks on a full pipe
            }
        }

        if (tail is { } last)
        {
            CutFront(kept, last);
        }

        return kept.ToString();
    }

    // why whole lines: half a secret at the cut would not be recognised as one
    private static void CutFront(StringBuilder kept, int keep)
    {
        if (kept.Length <= keep)
        {
            return;
        }

        var text = kept.ToString(kept.Length - keep, keep);
        var line = text.IndexOf('\n', StringComparison.Ordinal) + 1;
        _ = kept.Clear().Append(line < text.Length ? text[line..] : text);
    }

    private static void Kill(Process process)
    {
        try
        {
            process.Kill(entireProcessTree: true);
        }
        catch (InvalidOperationException)
        {
            // it already exited
        }
    }
}
