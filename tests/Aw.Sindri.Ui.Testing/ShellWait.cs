using System.ComponentModel;
using Aw.Sindri.Ui.ViewModels.Shell;

namespace Aw.Sindri.Ui.Testing;

/// <summary>Waits for a shell condition by the view models' own change notifications, never by polling: the condition is checked again each time anything the shell hosts reports a change.</summary>
internal static class ShellWait
{
    private static readonly TimeSpan _bound = TimeSpan.FromSeconds(20);

    /// <summary>Completes when <paramref name="condition"/> holds; fails after 20 s without it.</summary>
    /// <param name="shell">The shell.</param>
    /// <param name="condition">What to wait for; read on the shell's thread.</param>
    /// <param name="cancellationToken">Cancels the wait.</param>
    /// <returns>A task that completes when the condition holds.</returns>
    internal static Task Until(ShellViewModel shell, Func<bool> condition, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(shell);
        return Wait(Sources(shell), run: null, condition, cancellationToken);
    }

    /// <summary>
    /// Completes when <paramref name="condition"/> holds; fails with the run's own exception should the shell's run end first
    /// (a view that throws in the connect pass ends it, and nothing changes after that), else after 20 s without it.
    /// </summary>
    /// <param name="shell">The shell.</param>
    /// <param name="run">The task the shell's Run returned.</param>
    /// <param name="condition">What to wait for; read on the shell's thread.</param>
    /// <param name="cancellationToken">Cancels the wait.</param>
    /// <returns>A task that completes when the condition holds.</returns>
    internal static Task Until(ShellViewModel shell, Task run, Func<bool> condition, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(shell);
        ArgumentNullException.ThrowIfNull(run);
        return Wait(Sources(shell), run, condition, cancellationToken);
    }

    /// <summary>Completes when <paramref name="condition"/> holds as <paramref name="source"/> reports changes; fails after 20 s without it.</summary>
    /// <param name="source">The view model that raises property changes.</param>
    /// <param name="condition">What to wait for; read on the view model's thread.</param>
    /// <param name="cancellationToken">Cancels the wait.</param>
    /// <returns>A task that completes when the condition holds.</returns>
    internal static Task Until(INotifyPropertyChanged source, Func<bool> condition, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(source);
        return Wait([source], run: null, condition, cancellationToken);
    }

    /// <summary>Completes when <paramref name="condition"/> holds as any of <paramref name="sources"/> reports changes; fails after 20 s without it.</summary>
    /// <param name="sources">The view models that raise property changes.</param>
    /// <param name="condition">What to wait for; read on the view models' thread.</param>
    /// <param name="cancellationToken">Cancels the wait.</param>
    /// <returns>A task that completes when the condition holds.</returns>
    internal static Task Until(IReadOnlyList<INotifyPropertyChanged> sources, Func<bool> condition, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(sources);
        return Wait(sources, run: null, condition, cancellationToken);
    }

    private static async Task Wait(IReadOnlyList<INotifyPropertyChanged> sources, Task? run, Func<bool> condition, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(condition);
        if (condition())
        {
            return;
        }

        var held = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        void check(object? sender, PropertyChangedEventArgs e)
        {
            if (condition())
            {
                _ = held.TrySetResult();
            }
        }

        Bind(sources, check, subscribe: true);
        try
        {
            if (!condition())
            {
                var woke = run is null ? held.Task : Task.WhenAny(held.Task, run);
                await woke.WaitAsync(_bound, TimeProvider.System, cancellationToken).ConfigureAwait(true);
            }
        }
        finally
        {
            Bind(sources, check, subscribe: false);
        }

        if (!condition())
        {
            await Fail(run).ConfigureAwait(true);
        }
    }

    private static void Bind(IReadOnlyList<INotifyPropertyChanged> sources, PropertyChangedEventHandler handler, bool subscribe)
    {
        foreach (var source in sources)
        {
            if (subscribe)
            {
                source.PropertyChanged += handler;
            }
            else
            {
                source.PropertyChanged -= handler;
            }
        }
    }

    // The wait woke without the condition: a faulted or cancelled run says why here, at once, not as a 20 s timeout (#4383).
    private static async Task Fail(Task? run)
    {
        if (run is { IsCompleted: true })
        {
            await run.ConfigureAwait(true);
            throw new InvalidOperationException("the shell's run ended before the condition held");
        }

        throw new InvalidOperationException("the condition never held");
    }

    private static List<INotifyPropertyChanged> Sources(ShellViewModel shell) =>
        [shell, shell.Health, shell.Queue, shell.Item, shell.NeedsYou, shell.NeedsYou.Seen, shell.Decision];
}
