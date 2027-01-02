using Aw.Kernel;
using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.ViewModels;

namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>
/// A sheet over the board. What is typed in it stays while the link is away. A write is sent once per tap. Closing a sheet with something typed asks first.
/// </summary>
internal abstract class BoardSheet : ObservableObject
{
    internal const string NoCheck = "Set a device passcode in Settings to confirm this action.";

    internal const string NotConfirmed = "Not confirmed, so nothing was sent.";

    internal const string NoAnswer = "The computer didn't answer, so this phone can't tell whether it was done. Look at the board before you try again.";

    private readonly BoardSheetPorts _ports;

    /// <summary>A sheet.</summary>
    /// <param name="title">Its title.</param>
    /// <param name="ports">What it works with.</param>
    protected BoardSheet(string title, BoardSheetPorts ports)
    {
        (Title, _ports) = (title, ports);
        KeepEditing = new PhoneCommand(() => AsksDiscard = false);
        Discard = new PhoneCommand(ports.Close);
        Close = new PhoneCommand(() =>
        {
            if (MayClose())
            {
                ports.Close();
            }
        });
    }

    public string Title { get; }

    /// <summary>Gets a value indicating whether a read or a write is under way.</summary>
    public bool IsBusy
    {
        get;
        private set
        {
            Set(ref field, value);
            OnChanged(nameof(IsIdle));
        }
    }

    public bool IsIdle => !IsBusy;

    /// <summary>Gets why the last tap or read didn't count, or null.</summary>
    public string? Problem { get; protected set => Set(ref field, value); }

    /// <summary>Gets what the last tap did, or null.</summary>
    public string? Note { get; protected set => Set(ref field, value); }

    /// <summary>Gets a value indicating whether it asks if what was typed may go.</summary>
    public bool AsksDiscard { get; private set => Set(ref field, value); }

    public PhoneCommand KeepEditing { get; }

    public PhoneCommand Discard { get; }

    public PhoneCommand Close { get; }

    /// <summary>Gets what the button of a guarded write says under its words.</summary>
    public string GateLabel => _ports.Gate is { Guidance: null } gate ? gate.Label : NoCheck;

    /// <summary>Gets a value indicating whether something was typed that isn't saved.</summary>
    internal virtual bool IsDirty => false;

    private protected ISindriApi Api => _ports.Api;

    private protected Uri Address => _ports.Address();

    /// <summary>Whether the sheet can go now. With something typed it asks instead.</summary>
    /// <returns>True when nothing is lost.</returns>
    internal bool MayClose()
    {
        // why: the answer of a write under way would come to nobody
        if (IsBusy && IsDirty)
        {
            return false;
        }

        AsksDiscard = IsDirty;
        return !IsDirty;
    }

    /// <summary>Reads what the sheet shows.</summary>
    /// <returns>The task.</returns>
    internal virtual Task Load() => Task.CompletedTask;

    /// <summary>The sheet left the screen.</summary>
    internal virtual void Closed()
    {
    }

    private protected Task Reread() => _ports.Reread();

    private protected void Leave() => _ports.Close();

    private protected string Explain(Error error) => _ports.Explain(error);

    /// <summary>Asks the owner. Anything but a yes says so and is false.</summary>
    /// <param name="target">What a yes is for, as the person saw it.</param>
    /// <returns>True after a yes.</returns>
    private protected async Task<bool> Confirmed(WriteTarget target)
    {
        if (_ports.Gate is not { Guidance: null } gate)
        {
            Problem = NoCheck;
            return false;
        }

        var passed = await gate.Confirm(target, CancellationToken.None).ConfigureAwait(true) is not null;
        Problem = passed ? null : NotConfirmed;
        return passed;
    }

    /// <summary>Runs one tap: clears what the last one said and keeps a second one off.</summary>
    /// <param name="work">What it does.</param>
    /// <returns>The task.</returns>
    private protected async Task Busy(Func<Task> work)
    {
        if (IsBusy)
        {
            return;
        }

        (IsBusy, Problem, Note, AsksDiscard) = (true, null, null, false);
        try
        {
            await work().ConfigureAwait(true);
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>Sends one write. A refusal is told, and the board is read again, as it may have changed.</summary>
    /// <typeparam name="T">The answer.</typeparam>
    /// <param name="write">The call.</param>
    /// <returns>The answer, or null.</returns>
    private protected async Task<T?> Send<T>(Func<Task<Result<T>>> write)
        where T : class
    {
        var answer = await write().ConfigureAwait(true);
        if (answer.IsError)
        {
            Problem = CardTalk.IsLost(answer.Error) ? NoAnswer : Explain(answer.Error);
        }

        await Reread().ConfigureAwait(true);
        return answer.IsError ? null : answer.Value;
    }
}
