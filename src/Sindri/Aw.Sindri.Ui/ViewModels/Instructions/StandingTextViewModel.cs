using Aw.Kernel;
using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.Api.Instructions;

namespace Aw.Sindri.Ui.ViewModels.Instructions;

/// <summary>
/// One standing instructions text in Settings: the one for all agents, or one board's. What is typed stays until it is saved or discarded.
/// A save names the version of the text it was made from, so one that was changed elsewhere is offered to the person and never written over unseen.
/// An older Sindri gives no version; there a save reads the text first.
/// </summary>
/// <param name="url">The running Sindri's address, or null while there is none.</param>
/// <param name="api">The API.</param>
/// <param name="board">The board id, or null for the text every agent gets.</param>
/// <param name="name">The box's accessible name.</param>
internal sealed class StandingTextViewModel(Func<Uri?> url, ISindriApi api, string? board, string name) : ObservableObject
{
    private string _text = string.Empty;
    private string? _saved;
    private string? _version;   // of the newest text Sindri served or stored; null from an older Sindri
    private string _note = string.Empty;
    private bool _busy;

    public string Name
    {
        get;
        internal set
        {
            field = value;
            Notify();
        }
    } = name;

    public string Text
    {
        get => _text;
        set
        {
            var typed = value ?? string.Empty;
            if (string.Equals(_text, typed, StringComparison.Ordinal))
            {
                return;
            }

            (_text, _note, Error) = (typed, string.Empty, string.Empty);
            Notify();
        }
    }

    /// <summary>True when the board this text belongs to was removed: it can be read and copied, not saved.</summary>
    public bool IsGone
    {
        get;
        internal set
        {
            Set(ref field, value);
            Notify();
        }
    }

    /// <summary>The saved text that differs from the one shown before a person typed; null when there is no such difference.</summary>
    public string? Theirs { get; private set; }

    public string Error { get; private set; } = string.Empty;

    public bool HasError => Error.Length > 0;

    public bool IsReadOnly => _saved is null || IsGone;

    public bool IsDirty => _saved is not null && !string.Equals(_text.Trim(), _saved, StringComparison.Ordinal);

    public bool IsOver => _text.Trim().Length > Labels.InstructionsLimit;

    public bool HasConflict => Theirs is not null && IsDirty;

    public bool CanSave => IsDirty && !IsGone && !IsOver && !HasConflict && !_busy;

    public bool CanDiscard => IsDirty && !_busy;

    public string CountText => Labels.InstructionsCount(_text.Trim().Length, IsOver);

    public string Status => _busy ? Labels.InstructionsSaving : IsDirty ? Labels.InstructionsNotSaved : _note;

    public bool HasStatus => Status.Length > 0;

    public string TheirsText => Theirs is { Length: > 0 } theirs ? theirs : Labels.InstructionsConflictEmpty;

    public string SaveName => Labels.InstructionsAction(Labels.InstructionsSave, Name);

    public string DiscardName => Labels.InstructionsAction(Labels.InstructionsDiscard, Name);

#pragma warning disable CA1822, MA0041 // why: the view binds these as instance properties of the view model
    public string SaveText => Labels.InstructionsSave;

    public string DiscardText => Labels.InstructionsDiscard;

    public string ConflictText => Labels.InstructionsConflict;

    public string KeepMineText => Labels.InstructionsKeepMine;

    public string UseTheirsText => Labels.InstructionsUseTheirs;
#pragma warning restore CA1822, MA0041

    /// <summary>Moves when a save starts and when it ends: a read asked for before or during one holds an older text.</summary>
    internal int Turn { get; private set; }

    /// <summary>Takes what a read answered. A box nobody typed in shows it; typed text stays, and the difference is offered.</summary>
    /// <param name="served">The stored text.</param>
    /// <param name="turn"><see cref="Turn"/> as it was when the read was asked.</param>
    /// <param name="version">The stored text's version, when Sindri gives one.</param>
    internal void Take(string served, int turn, string? version)
    {
        if (_busy || turn != Turn)
        {
            return;
        }

        _version = version;
        var now = served.Trim();
        if (_saved is null || string.Equals(now, _text.Trim(), StringComparison.Ordinal))
        {
            if (_saved is null)
            {
                _text = now;
            }

            (_saved, Theirs, Error) = (now, null, string.Empty);
        }
        else if (string.Equals(now, _saved, StringComparison.Ordinal))
        {
            Theirs = null;
        }
        else if (!IsDirty)
        {
            (_text, _saved, Theirs, _note) = (now, now, null, Labels.InstructionsChangedElsewhere);
        }
        else
        {
            Theirs = now;
        }

        Notify();
    }

    internal async Task Save(CancellationToken cancellationToken)
    {
        if (!CanSave)
        {
            return;
        }

        if (url() is not { } address)
        {
            Fail(Labels.InstructionsSaveDown);
            return;
        }

        var sent = _text.Trim();
        Turn++;
        (_busy, Error) = (true, string.Empty);
        Notify();
        if (_version is null && !await StillAsShown(address, sent, cancellationToken).ConfigureAwait(true))
        {
            return;
        }

        var written = await api.SetStandingInstructions(address, new StandingTextBody(sent, board, _version), cancellationToken).ConfigureAwait(true);
        if (written.IsError)
        {
            Refused(written.Error, sent);
            return;
        }

        Saved(sent, written.Value.Version);
    }

    private void Saved(string sent, string? version)
    {
        if (string.Equals(_text.Trim(), sent, StringComparison.Ordinal))
        {
            _text = sent;   // what was typed during the write stays
        }

        (_saved, _version, Theirs, _note) = (sent, version, null, sent.Length == 0 ? Labels.InstructionsRemoved : Labels.InstructionsSaved);
        End();
    }

    // A write made from an older text: the person decides, unless what stands there now is what they wanted to store.
    private void Refused(Error error, string sent)
    {
        if (StandingRefusal.Of(error) is not { } current)
        {
            Fail(Why(error));
            return;
        }

        var now = current.Text.Trim();
        if (string.Equals(now, sent, StringComparison.Ordinal))
        {
            Saved(sent, current.Version);
            return;
        }

        (Theirs, _version) = (now, current.Version);
        End();
    }

    // Reads the stored text before a write. False ends the save: it couldn't be read, or somebody changed it and the person decides.
    private async Task<bool> StillAsShown(Uri address, string sent, CancellationToken cancellationToken)
    {
        var now = await api.StandingInstructions(address, board, cancellationToken).ConfigureAwait(true);
        if (now.IsError)
        {
            Fail(Why(now.Error));
            return false;
        }

        var served = (board is null ? now.Value.All : now.Value.Board).Trim();
        if (string.Equals(served, _saved, StringComparison.Ordinal) || string.Equals(served, sent, StringComparison.Ordinal))
        {
            return true;
        }

        Theirs = served;
        End();
        return false;
    }

    private void End()
    {
        Turn++;
        _busy = false;
        Notify();
    }

    /// <summary>The person saw the other text and wants theirs stored.</summary>
    internal Task KeepMine(CancellationToken cancellationToken)
    {
        (_saved, Theirs) = (Theirs ?? _saved, null);
        Notify();
        return Save(cancellationToken);
    }

    internal void UseTheirs()
    {
        if (Theirs is { } theirs)
        {
            (_text, _saved, Theirs, _note, Error) = (theirs, theirs, null, string.Empty, string.Empty);
            Notify();
        }
    }

    internal void Discard()
    {
        (_text, _saved, Theirs, _note, Error) = (Theirs ?? _saved ?? string.Empty, Theirs ?? _saved, null, string.Empty, string.Empty);
        Notify();
    }

    private static string Why(Error error) =>
        string.Equals(error.Code, SindriUiErrors.Unreachable.Code, StringComparison.Ordinal) ? Labels.InstructionsSaveDown : Labels.InstructionsSaveFailed(error);

    private void Fail(string why)
    {
        Error = why;
        End();
    }

    private void Notify()
    {
        foreach (var property in (string[])[nameof(Name), nameof(Text), nameof(Theirs), nameof(TheirsText), nameof(Error), nameof(HasError), nameof(IsReadOnly), nameof(IsDirty), nameof(IsOver),
            nameof(HasConflict), nameof(CanSave), nameof(CanDiscard), nameof(CountText), nameof(Status), nameof(HasStatus), nameof(SaveName), nameof(DiscardName)])
        {
            OnChanged(property);
        }
    }
}
