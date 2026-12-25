using System.ComponentModel;
using System.Diagnostics;
using Aw.Sindri.Infrastructure.Processes;

namespace Aw.Sindri.Infrastructure.Notifications;

/// <summary>Runs the program that shows a banner: at most 5 s, its output read and dropped. A program that can't start shows nothing.</summary>
internal static class BannerProcesses
{
    private static readonly TimeSpan _budget = TimeSpan.FromSeconds(5);

    internal static async ValueTask Run(NotifierCommand.BannerProcess command, CancellationToken cancellationToken)
    {
        var start = ChildEnvironment.Start(command.File, command.Arguments);
        start.RedirectStandardOutput = true;
        start.RedirectStandardError = true;
        try
        {
            using var banner = Process.Start(start);
            if (banner is not null)
            {
                await Wait(banner, cancellationToken).ConfigureAwait(false);
            }
        }
        catch (Win32Exception)
        {
            // the program vanished since the PATH lookup: no banner
        }
    }

    private static async Task Wait(Process banner, CancellationToken cancellationToken)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(_budget);
        try
        {
            var output = banner.StandardOutput.ReadToEndAsync(deadline.Token);
            var error = banner.StandardError.ReadToEndAsync(deadline.Token);
            await banner.WaitForExitAsync(deadline.Token).ConfigureAwait(false);
            _ = await output.ConfigureAwait(false);
            _ = await error.ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            banner.Kill();   // never leave the banner process running
            if (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
        }
    }
}
