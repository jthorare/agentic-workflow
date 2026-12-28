using Aw.Sindri.Ui.ViewModels.Controls;

namespace Aw.Sindri.Ui.ViewModels.Workflows;

/// <summary>What the run's agents said last (<see cref="RunDetailViewModel"/>, continued; issue 6762).</summary>
internal sealed partial class RunDetailViewModel
{
    // why: every read of the run builds its rows again, and each message costs Sindri a read of a whole conversation, so a message once asked for stays with its step
    private Dictionary<(string Node, int Item, string Chip, string Took), StepMessageViewModel> _lastMessages = [];

    // Every agent step that has ended gets its block. The last one is read at once, the others at a press.
    private void ShowLastMessages(Dictionary<string, string> types)
    {
        if (_url is not { } url)
        {
            return;
        }

        var (run, kept) = (Id, _lastMessages);
        _lastMessages = [];
        foreach (var step in Groups.Where(g => IsAgent(types.GetValueOrDefault(g.Node))).SelectMany(static g => g.Runs).Where(static r => r.HasEnded))
        {
            var key = (step.Node, step.ItemIndex, step.ChipWord, step.DurationText);   // a step that ran again took another time
            step.LastMessage = _lastMessages[key] = kept.GetValueOrDefault(key) ?? new StepMessageViewModel(token => api.StepMessage(url, run, step.Node, step.ItemIndex, token));
        }

        if (_lastMessages.Count > 0)
        {
            var last = _lastMessages.Values.Last();
            _ = last.HasNote ? Task.CompletedTask : last.Load(CancellationToken.None);   // a failed read waits for a press
        }
    }

    private static bool IsAgent(string? type) => string.Equals(type, "run_agent", StringComparison.Ordinal) || string.Equals(type, "run_skill", StringComparison.Ordinal);
}
