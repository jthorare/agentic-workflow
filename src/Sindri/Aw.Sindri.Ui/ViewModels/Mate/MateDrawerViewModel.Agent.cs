using Aw.Kernel;
using Aw.Sindri.Contracts.Boards;
using Aw.Sindri.Ui.ViewModels.Controls;

namespace Aw.Sindri.Ui.ViewModels.Mate;

/// <summary>The Mate's agent and model picker in the drawer header (<see cref="MateDrawerViewModel"/>, continued; issue 5696).</summary>
internal sealed partial class MateDrawerViewModel
{
    private const string PlaceKey = "mate";
    private const string QueuedPhrase = "when the running answer ends";
    private const string StartingLock = "Starting the Mate…";

    private CancellationTokenSource? _switches;
    private string? _model;
    private string _noteMark = string.Empty;

    /// <summary>The agent and model running as the Mate, and the list to switch them from.</summary>
    public ModelPickerViewModel Agent => field ??= new ModelPickerViewModel(_api, _apiUrl, SwitchAgent, new ModelPickerOptions(PickModel: true));

    /// <summary>Why the last agent switch was refused or timed out; empty otherwise.</summary>
    public string SwitchError { get; private set => Set(ref field, value); } = string.Empty;

    /// <summary>True when Start or Restart can run: no read, start or switch is in flight.</summary>
    public bool CanRestart => !IsBusy && _switches is null;

    private string ActiveProvider { get; set; } = Provider;

    private void SyncAgent(MateStatusView? status)
    {
        if (status is { IsRunning: true } && VisibleText.Clean(status.Provider) is { Length: > 0 } provider)
        {
            ActiveProvider = provider;
            _model = VisibleText.Clean(status.Model) is { Length: > 0 } text ? text : null;
            var note = VisibleText.Clean(status.Note);
            if (!note.Contains(QueuedPhrase, StringComparison.Ordinal))
            {
                _noteMark = note;
            }

            Agent.Show(new ModelPickerPlace(PlaceKey, provider, _model, Mark: $"{provider}|{_model}|{_noteMark}"));
            return;
        }

        ActiveProvider = Provider;
        _model = null;
        _noteMark = string.Empty;
        Agent.Show(place: null);
    }

    private void LockAgentForStart()
    {
        if (Agent.IsShown)
        {
            Agent.Show(new ModelPickerPlace(PlaceKey, ActiveProvider, _model, Mark: $"{ActiveProvider}|{_model}", Locked: StartingLock));
        }
    }

    // true once Sindri took the switch; else SwitchError says why not and the button puts the previous agent back
    private async Task<bool> SwitchAgent(ModelPickerSelection selection, CancellationToken cancellationToken)
    {
        if (_apiUrl() is not { } url)
        {
            SwitchError = "Sindri is not running. Start Sindri first.";
            return false;
        }

        if (_starts is not null || _switches is not null)
        {
            return false;
        }

        Cancel(ref _reads);
        using var source = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        source.CancelAfter(_startLimit);
        _switches = source;
        SwitchError = string.Empty;
        OnChanged(nameof(CanRestart));
        var taken = false;
        try
        {
            taken = await SendSwitch(url, selection, source.Token).ConfigureAwait(true);
            return taken;
        }
        finally
        {
            if (ReferenceEquals(_switches, source))
            {
                _switches = null;
            }

            OnChanged(nameof(CanRestart));
            if (!taken && IsOpen)
            {
                _ = Refresh();
            }
        }
    }

    private async Task<bool> SendSwitch(Uri url, ModelPickerSelection selection, CancellationToken cancellationToken)
    {
        try
        {
            var body = new SwitchMateBody(Provider: selection.Agent, Model: selection.Model);
            var answer = await _api.SwitchMate(url, body, cancellationToken).ConfigureAwait(true);
            if (answer.IsError)
            {
                SwitchError = FailureLine(answer.Error);
                return false;
            }

            Show(answer, url);
            return answer.Value.IsRunning;
        }
        catch (OperationCanceledException)
        {
            SwitchError = "The Mate did not switch in time. Try again.";
            return false;
        }
    }

    private static string FailureLine(Error error) =>
        VisibleText.Clean(error.Message) is { Length: > 0 } text ? text
        : VisibleText.Clean(error.Code) is { Length: > 0 } code ? code
        : Labels.PickerFailedUnknown;
}
