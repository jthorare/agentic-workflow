using Aw.Kernel;
using Aw.Sindri.Contracts.Sessions;
using Aw.Sindri.Ui.ViewModels.Controls;

namespace Aw.Sindri.Ui.ViewModels.Agents;

/// <summary>
/// The agent and model in the session's header (<see cref="SessionSheetViewModel"/>, continued; issue 5696): a pick waits for the turn to
/// end, and can be taken back until then.
/// </summary>
internal sealed partial class SessionSheetViewModel
{
    private SessionModelPickView? _pick;
    private bool _isPicking;

    private SessionKey? Key => Ref.Split('/', 2) is [var provider, var id] ? new SessionKey(provider, id) : null;

    /// <summary>The session's agent and model, and the list to pick the next turn's from. Hidden for a session Sindri did not launch.</summary>
    public ModelPickerViewModel Agent => field ??= new ModelPickerViewModel(Api, () => _url, PickAgent, new ModelPickerOptions(PickModel: true));

    /// <summary>"codex · gpt-5 takes over when this turn ends."; empty when no pick waits.</summary>
    public string PickWaits { get; private set => Set(ref field, value); } = string.Empty;

    /// <summary>The words of the button that takes the pick back: "Keep claude-code · opus".</summary>
    public string PickCancelText { get; private set => Set(ref field, value); } = string.Empty;

    /// <summary>Why the last pick was refused; empty otherwise.</summary>
    public string PickError { get; private set => Set(ref field, value); } = string.Empty;

    /// <summary>Takes the waiting pick back.</summary>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>A task that ends when the answer is drawn.</returns>
    internal Task CancelPick(CancellationToken cancellationToken) =>
        PickWaits.Length == 0 ? Task.CompletedTask : Send((url, session) => Api.CancelModelPick(url, session, cancellationToken));

    private Task<bool> PickAgent(ModelPickerSelection selection, CancellationToken cancellationToken) =>
        Send((url, session) => Api.PickModel(url, session, new ModelPickView(selection.Agent, selection.Model), cancellationToken));

    private async Task<bool> Send(Func<Uri, SessionKey, Task<Result<SessionModelPickView>>> call)
    {
        if (_isPicking || Key is not { } key)
        {
            return false;
        }

        if (_url is not { } url)
        {
            PickError = Labels.PickNotRunning;
            return false;
        }

        var reference = Ref;
        (_isPicking, PickError) = (true, string.Empty);
        try
        {
            var answer = await call(url, key).ConfigureAwait(true);
            if (!string.Equals(reference, Ref, StringComparison.Ordinal))
            {
                return false;   // another session is open by now
            }

            if (answer.IsError)
            {
                PickError = ModelPickerViewModel.FailureText(answer.Error);
                return false;
            }

            _generation++;   // why: a read that began before the pick would draw the sheet without it
            DrawPick(answer.Value);
            return true;
        }
        finally
        {
            _isPicking = false;
        }
    }

    private void DrawPick(SessionModelPickView? pick)
    {
        _pick = pick;
        if (pick is null || Key is not { } key)
        {
            (PickWaits, PickCancelText) = (string.Empty, string.Empty);
            Agent.Show(place: null);
            return;
        }

        var model = Clean(pick.Model);
        var next = pick.Pending is { } waiting ? Who(waiting) : string.Empty;
        PickWaits = next.Length > 0 ? Labels.PickWaits(next) : string.Empty;
        PickCancelText = next.Length > 0 ? Labels.PickCancel(Who(new ModelPickView(key.Provider, model))) : string.Empty;
        // the mark names the waiting pick, so the button goes back to the agent that still works
        Agent.Show(new ModelPickerPlace(Ref, key.Provider, model, Mark: next, Locked: Clean(pick.LockedBy)));
    }

    private void DrawEnded()
    {
        DrawEndedResume();
        DrawPick(_pick is { } pick ? pick with { Pending = null, LockedBy = Labels.SessionEnded } : null);
    }

    private static string Who(ModelPickView pick) =>
        Clean(pick.Model) is { } model ? $"{VisibleText.Clean(pick.Agent)} · {model}" : VisibleText.Clean(pick.Agent);

    private static string? Clean(string? text) => VisibleText.Clean(text) is { Length: > 0 } clean ? clean : null;
}
