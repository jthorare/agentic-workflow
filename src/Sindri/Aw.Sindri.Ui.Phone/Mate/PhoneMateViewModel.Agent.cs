using Aw.Kernel;
using Aw.Sindri.Contracts.Boards;
using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.Phone.ViewModels;
using Aw.Sindri.Ui.ViewModels;

namespace Aw.Sindri.Ui.Phone.Mate;

/// <summary>Which agent and model run as the Mate, and the two changes that need the owner: another model, and a new conversation.</summary>
internal sealed partial class PhoneMateViewModel
{
    private bool _fresh;     // the open question is about a new conversation
    private bool _switching; // the open request is a switch, so its refusal is worded as one

    /// <summary>Gets what restarts the Mate without its conversation. Sent once.</summary>
    internal Func<CancellationToken, Task<Result<MateStatusView>>>? RestartFresh { get; init; }

    /// <summary>Gets what lets another agent or model go on as the Mate. Sent once.</summary>
    internal Func<SwitchMateBody, CancellationToken, Task<Result<MateStatusView>>>? SwitchAgent { get; init; }

    /// <summary>Gets the check that the owner holds the phone.</summary>
    internal BiometricGate? Gate { get; init; }

    /// <summary>Gets what words an error of a computer whose Sindri is too old, or gives null.</summary>
    internal Func<Error, string, string?> Mismatch { get; init; } = static (_, _) => null;

    /// <summary>Gets the wire id of the agent that runs as the Mate, or null.</summary>
    public string? Provider => Said(_status?.Provider);

    /// <summary>Gets the model it was started on, or null for the agent's default.</summary>
    public string? Model => Said(_status?.Model);

    /// <summary>Gets what Sindri says about the running Mate, such as why it began a new conversation; null when nothing or put away.</summary>
    public string? Note => Said(_status?.Note) is { } note && !string.Equals(note, HiddenNote, StringComparison.Ordinal) ? note : null;

    /// <summary>Gets a value indicating whether a switch or a new conversation can be asked for now: nothing else is on its way.</summary>
    public bool CanChange => _status is not null && !IsStarting && !IsStillOpen;

    private string? HiddenNote { get; set; }

    /// <summary>Puts the note away until there is another one.</summary>
    internal void HideNote()
    {
        HiddenNote = Said(_status?.Note);
        OnChanged(nameof(Note));
    }

    /// <summary>Asks whether the Mate may start over. Nothing is sent before the yes.</summary>
    internal void AskFresh()
    {
        if (CanChange)
        {
            PutQuestion(fresh: true);
        }
    }

    /// <summary>Sends a switch that the owner has confirmed.</summary>
    /// <param name="body">The agent and model.</param>
    /// <returns>When the computer answered, or false at once when something else is on its way.</returns>
    internal async Task<bool> Switch(SwitchMateBody body)
    {
        if (!CanChange || SwitchAgent is not { } change)
        {
            return false;
        }

        _switching = true;
        try
        {
            await Send(token => change(body, token), MateWords.Switching, MateWords.StillSwitching).ConfigureAwait(true);
            return true;
        }
        finally
        {
            _switching = false;
        }
    }

    private static string? Said(string? text) => VisibleText.Clean(text) is { Length: > 0 } words ? words : null;

    private void PutQuestion(bool fresh)
    {
        _fresh = fresh;
        Relabel();
        IsAsking = _shown && _status is not null;
    }

    private async Task Approve()
    {
        if (!IsAsking)
        {
            return;
        }

        // why: a new conversation throws the old one away, so the owner confirms it as they do a switch
        var target = new WriteTarget("Mate", ShortSha: null, "Start a new conversation");
        if (_fresh && (Gate is not { } gate || await gate.Confirm(target, CancellationToken.None).ConfigureAwait(true) is null))
        {
            return;
        }

        await Restart().ConfigureAwait(true);
    }

    private string? Refused(Error error)
    {
        if ((_switching || _fresh) && Mismatch(error, _switching ? "the model picker" : "new conversations") is { } old)
        {
            return old;
        }

        return _switching && !_cantTell && !string.Equals(error.Code, SindriUiErrors.Unreachable.Code, StringComparison.Ordinal)
            ? "Couldn't switch the Mate: " + UntrustedText.Line(error.Message)
            : null;
    }

    private void Relabel()
    {
        foreach (var name in (string[])
        [
            nameof(ActionLabel), nameof(Question), nameof(Consequence), nameof(YesLabel), nameof(YesStops), nameof(NoLabel),
            nameof(IsRunning), nameof(IsKnownStopped), nameof(IsUnsure), nameof(ShowsAction), nameof(Provider), nameof(Model),
            nameof(Note), nameof(CanChange),
        ])
        {
            OnChanged(name);
        }
    }
}
