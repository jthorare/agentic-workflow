using Aw.Kernel;
using Aw.Sindri.Contracts.Boards;

namespace Aw.Sindri.Ui.ViewModels.Board;

/// <summary>A column's skill, chosen on the column itself (<see cref="BoardHubViewModel"/>, continued).</summary>
internal sealed partial class BoardHubViewModel
{
    private IReadOnlyList<BoardBindingRowView> _skillRules = [];

    /// <summary>Reads what can be chosen for a column, as its flyout opens.</summary>
    internal async Task OpenColumnSkillAsync(BoardColumnViewModel column, CancellationToken cancellationToken)
    {
        var skill = column.Skill;
        if (_board is not { } board || _url is not { } url)
        {
            return;
        }

        skill.Reading();
        var listed = await _api.ColumnSkills(url, board, cancellationToken).ConfigureAwait(true);
        if (listed.IsError)
        {
            skill.Note = Labels.BoardActionFailed("list the skills", listed.Error);
            return;
        }

        skill.Offer(listed.Value.Skills ?? [], listed.Value.Repo, listed.Value.NoCopy);
    }

    /// <summary>Saves the chosen skill as the column's one skill.</summary>
    internal async Task SaveColumnSkillAsync(BoardColumnViewModel column, CancellationToken cancellationToken)
    {
        var skill = column.Skill;
        if (!skill.CanSave || skill.Chosen is not { } chosen || _board is not { } board || _url is not { } url)
        {
            return;
        }

        skill.Busy = true;
        try
        {
            var before = skill.Rule;
            var filter = before?.Filter;
            var body = new SaveBoardBindingBody(column.Key, "enter", Workflow: null, Filter: filter, Skills: [new ColumnSkillView(chosen, skill.Input)]);
            var saved = await _api.SaveBoardBinding(url, board, body, cancellationToken).ConfigureAwait(true);
            if (saved.IsError)
            {
                skill.Note = Labels.BoardActionFailed("save the skill", saved.Error);
                return;
            }

            // why: the server keeps a rule paused over a save, and this screen has no button that switches it on
            var on = before is { Paused: true }
                ? await _api.SetBoardBindingState(url, board, before.Id, new SetBoardBindingStateBody(Paused: false, Disabled: false), cancellationToken).ConfigureAwait(true)
                : saved;
            await LoadBoardBindingsAsync(url, board, _asked, cancellationToken).ConfigureAwait(true);
            skill.Note = on.IsError
                ? "The skill is saved, but the rule is still paused. " + Labels.BoardActionFailed("switch it on", on.Error)
                : $"A card moved into {column.Name} now gets /{BoardText.Clean(chosen)}.";
        }
        finally
        {
            skill.Busy = false;
        }
    }

    /// <summary>Removes the column's skill.</summary>
    internal async Task RemoveColumnSkillAsync(BoardColumnViewModel column, CancellationToken cancellationToken)
    {
        var skill = column.Skill;
        if (!skill.CanRemove || skill.Rule is not { } rule || _board is not { } board || _url is not { } url)
        {
            return;
        }

        skill.Busy = true;
        try
        {
            var removed = await _api.SetBoardBindingState(url, board, rule.Id, new SetBoardBindingStateBody(Paused: false, Disabled: true), cancellationToken).ConfigureAwait(true);
            if (removed.IsError)
            {
                skill.Note = Labels.BoardActionFailed("remove the skill", removed.Error);
                return;
            }

            await LoadBoardBindingsAsync(url, board, _asked, cancellationToken).ConfigureAwait(true);
            skill.Chosen = null;
            skill.Note = $"{column.Name} has no skill now.";
        }
        finally
        {
            skill.Busy = false;
        }
    }

    private async Task TakeBindingsAsync(Uri url, string board, int asked, Task<Result<BoardBindingsListView>> listed, CancellationToken cancellationToken)
    {
        ApplyLoadedBindings(board, asked, await listed.ConfigureAwait(true));
        await CheckSkillsAsync(url, board, cancellationToken).ConfigureAwait(true);
    }

    // why: a skill deleted after it was chosen must show on the column, not only when its menu is opened
    private async Task CheckSkillsAsync(Uri url, string board, CancellationToken cancellationToken)
    {
        if (_skillRules.Count == 0)
        {
            return;
        }

        var listed = await _api.ColumnSkills(url, board, cancellationToken).ConfigureAwait(true);
        if (listed.IsError || !string.Equals(_board, board, StringComparison.Ordinal))
        {
            return;
        }

        foreach (var column in Columns)
        {
            column.Skill.Know(listed.Value.Skills ?? [], listed.Value.NoCopy);
        }
    }

    // the workflows a card that enters the column runs, beside its skill
    private IReadOnlyList<string> RunsOnEnter(string column) =>
        [.. _rawBindings
            .Where(b => b is { Disabled: false, Paused: false } && string.Equals(b.Event, "enter", StringComparison.OrdinalIgnoreCase)
                && string.Equals(b.Column, column, StringComparison.OrdinalIgnoreCase))
            .Select(static b => b.Workflow).OfType<string>()];

    // what a saved workflow rule runs beside: the column's skill, which a card that enters gets too
    private string BothRun(string column, string eventKind) =>
        string.Equals(eventKind, "enter", StringComparison.Ordinal)
        && _skillRules.FirstOrDefault(r => !r.Paused && string.Equals(r.Column, column, StringComparison.OrdinalIgnoreCase))?.Skills is [var first, ..]
            ? $" The column's skill /{BoardText.Clean(first.Skill)} stays, so both run."
            : string.Empty;

    // keeps the rules that hold skills and shows them on their columns; returns the workflow rules for the settings panel
    private IReadOnlyList<BoardBindingRowView> TakeSkillRules(IReadOnlyList<BoardBindingRowView> rows)
    {
        _skillRules = [.. rows.Where(static b => b.Skills is not null && !b.Disabled)];
        ApplyColumnSkills();
        return [.. rows.Where(static b => b.Workflow is not null)];
    }

    private void ApplyColumnSkills()
    {
        foreach (var column in Columns)
        {
            column.Skill.Rule = _skillRules.FirstOrDefault(r => string.Equals(r.Column, column.Key, StringComparison.OrdinalIgnoreCase));
        }
    }

    // why: the server answers the rules with skills apart; the board keeps one list, and ApplyBindings takes them out again
    private static IReadOnlyList<BoardBindingRowView> AllRules(BoardBindingsListView listed) => [.. listed.Bindings ?? [], .. listed.SkillRules ?? []];
}
