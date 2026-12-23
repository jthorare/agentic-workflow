using System.Windows.Input;

namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>One tap. While it runs, a second tap does nothing.</summary>
internal sealed class PhoneCommand : ICommand
{
    private readonly Func<Task> _run;
    private bool _busy;
    private TaskCompletionSource? _again;

    /// <summary>A command that waits for something.</summary>
    /// <param name="run">What the tap does.</param>
    internal PhoneCommand(Func<Task> run)
    {
        _run = run;
    }

    /// <summary>A command that is done at once.</summary>
    /// <param name="run">What the tap does.</param>
    internal PhoneCommand(Action run)
        : this(() =>
        {
            run();
            return Task.CompletedTask;
        })
    {
    }

    /// <inheritdoc />
    public event EventHandler? CanExecuteChanged;

    /// <inheritdoc />
    public bool CanExecute(object? parameter) => !_busy;

#pragma warning disable MA0155 // why: ICommand.Execute returns void, so a tap that waits can only be async void
    /// <inheritdoc />
    public async void Execute(object? parameter) => await Run().ConfigureAwait(true);
#pragma warning restore MA0155

    /// <summary>Does what a tap does and ends when it is done. While it runs, this does nothing.</summary>
    /// <returns>The task.</returns>
    internal async Task Run()
    {
        if (_busy)
        {
            return;
        }

        SetBusy(busy: true);
        TaskCompletionSource? asked = null;
        try
        {
            await _run().ConfigureAwait(true);
            while (_again is not null)
            {
                (asked, _again) = (_again, null);
                await _run().ConfigureAwait(true);
                asked.SetResult();
            }
        }
        finally
        {
            _ = asked?.TrySetResult();
            _ = _again?.TrySetResult();
            _again = null;
            SetBusy(busy: false);
        }
    }

    /// <summary>
    /// Ends when a run that began after this call has ended. While one runs, that is one more run right after it, which everyone who asks meanwhile shares.
    /// For a read that must hold what an event just announced; a tap stays what it is.
    /// </summary>
    /// <returns>The task.</returns>
    internal Task Fresh()
    {
        if (!_busy)
        {
            return Run();
        }

        _again ??= new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        return _again.Task;
    }

    private void SetBusy(bool busy)
    {
        _busy = busy;
        CanExecuteChanged?.Invoke(this, EventArgs.Empty);
    }
}
