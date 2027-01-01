using Aw.Kernel;
using Aw.Sindri.Ui.Phone.ViewModels;
using Aw.Sindri.Ui.ViewModels;

namespace Aw.Sindri.Ui.Phone.Reviews;

/// <summary>A form over the Reviews tab. Typed words keep it open until the person lets them go, and no second call starts while one is under way.</summary>
internal abstract class ReviewSheet : ObservableObject
{
    private protected ReviewSheet(PhoneTabContext context, string title, Action close)
    {
        (Context, Title, Close) = (context, title, close);
        KeepEditing = new PhoneCommand(() => IsAskingDiscard = false);
        Discard = new PhoneCommand(() =>
        {
            Drop();
            Close();
        });
    }

    public string Title { get; }

    /// <summary>Gets why the last tap did nothing, or null.</summary>
    public string? Problem { get; protected set => Set(ref field, value); }

    /// <summary>Gets what the last tap did, or null.</summary>
    public string? Said { get; protected set => Set(ref field, value); }

    public bool IsAskingDiscard { get; private set => Set(ref field, value); }

    public bool IsBusy
    {
        get;
        private set
        {
            Set(ref field, value);
            OnChanged(nameof(IsReady));
            Changed();
        }
    }

    public bool IsReady => !IsBusy;

    public PhoneCommand KeepEditing { get; }

    public PhoneCommand Discard { get; }

    /// <summary>Gets what confirms a send, by the name of the phone's own check, or what the phone lacks for it.</summary>
    public string OwnerHint => Context.BiometricGate.Guidance ?? $"{Context.BiometricGate.Label} before it is sent.";

    protected PhoneTabContext Context { get; }

    /// <summary>Gets what closes the sheet without a question.</summary>
    protected Action Close { get; }

    /// <summary>Gets a value indicating whether closing would throw typed words away.</summary>
    protected abstract bool IsDirty { get; }

    /// <summary>The sheet wants to close.</summary>
    /// <returns>Whether it may.</returns>
    internal bool MayClose()
    {
        if (IsBusy)
        {
            return false;
        }

        IsAskingDiscard = IsDirty;
        return !IsAskingDiscard;
    }

    /// <summary>Lets go what was typed.</summary>
    protected virtual void Drop() => IsAskingDiscard = false;

    /// <summary>Something that decides whether a send can start changed.</summary>
    protected virtual void Changed()
    {
    }

    protected async Task Busy(Func<Task> call)
    {
        if (IsBusy)
        {
            return;
        }

        (Problem, Said, IsAskingDiscard, IsBusy) = (null, null, false, true);
        try
        {
            await call().ConfigureAwait(true);
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>Asks the phone's owner. The target was fixed before the question, so what shows meanwhile changes nothing.</summary>
    /// <param name="target">What a yes is for.</param>
    /// <returns>Whether the owner said yes.</returns>
    protected async Task<bool> Confirmed(WriteTarget target)
    {
        if (await Context.BiometricGate.Confirm(target, CancellationToken.None).ConfigureAwait(true) is not null)
        {
            return true;
        }

        Problem = ReviewWords.NotConfirmed(Context.BiometricGate);
        return false;
    }

    protected string Failed(Error error) => ReviewWords.Failed(Context, error);
}
