using System.ComponentModel;
using System.Diagnostics;
using Aw.Sindri.Infrastructure.Processes;

namespace Aw.Sindri.Infrastructure.Notifications;

/// <summary>Runs the program that shows a banner. A program that can't start shows nothing.</summary>
internal static class BannerProcesses
{
    /// <summary>How long a program that only shows a banner, or prints its help, may take.</summary>
    internal static readonly TimeSpan Budget = TimeSpan.FromSeconds(5);

    /// <summary>What a program that ran to its end printed and how it ended.</summary>
    /// <param name="Output">Its standard output.</param>
    /// <param name="ExitCode">Its exit code.</param>
    internal sealed record Ended(string Output, int ExitCode);

    /// <summary>Runs the program to its end and returns what it printed and its exit code. It is killed when the budget passes or the caller cancels.</summary>
    /// <param name="command">The command.</param>
    /// <param name="budget">The longest it may run; <see cref="Timeout.InfiniteTimeSpan"/> for no limit.</param>
    /// <param name="cancellationToken">Kills the program before the cancel returns.</param>
    /// <returns>How it ended; null when it didn't start or ran past the budget.</returns>
    internal static async ValueTask<Ended?> Run(NotifierCommand.BannerProcess command, TimeSpan budget, CancellationToken cancellationToken)
    {
        var start = ChildEnvironment.Start(command.File, command.Arguments);
        start.RedirectStandardOutput = true;
        start.RedirectStandardError = true;
        try
        {
            using var banner = Process.Start(start);
            return banner is null ? null : await Output(banner, budget, cancellationToken).ConfigureAwait(false);
        }
        catch (Win32Exception)
        {
            return null;   // the program vanished since the PATH lookup: no banner
        }
    }

    /// <summary>Starts a program that outlives this one, such as the app a clicked banner opens.</summary>
    /// <param name="command">The command.</param>
    internal static void Open(NotifierCommand.BannerProcess command)
    {
        try
        {
            Process.Start(ChildEnvironment.Start(command.File, command.Arguments))?.Dispose();
        }
        catch (Win32Exception)
        {
            // no app at that path: the click does nothing
        }
    }

    private static async Task<Ended?> Output(Process banner, TimeSpan budget, CancellationToken cancellationToken)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(budget);
        await using var kill = deadline.Token.Register(banner.Kill).ConfigureAwait(false);   // never leave the banner process running
        try
        {
            var output = banner.StandardOutput.ReadToEndAsync(deadline.Token);
            var error = banner.StandardError.ReadToEndAsync(deadline.Token);
            await banner.WaitForExitAsync(deadline.Token).ConfigureAwait(false);
            _ = await error.ConfigureAwait(false);
            return new(await output.ConfigureAwait(false), banner.ExitCode);
        }
        catch (OperationCanceledException)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return null;
        }
    }
}
