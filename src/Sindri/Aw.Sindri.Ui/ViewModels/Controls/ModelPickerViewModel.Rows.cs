using Aw.Sindri.Contracts.Boards;

namespace Aw.Sindri.Ui.ViewModels.Controls;

/// <summary>Row building, selection matching, and id encoding for <see cref="ModelPickerViewModel"/> (issue 5696).</summary>
internal sealed partial class ModelPickerViewModel
{
    private bool IsSameSelection(string agent, string? model) =>
        string.Equals(agent, Agent, StringComparison.Ordinal)
        && (!_pickModel || SameText(model, CurrentModel));

    private bool CanChoose(string agent, string? model)
    {
        if (_pickModel && agent.Length == 0)
        {
            return model is null && _emptyLabel is not null;
        }

        return FindStartable(agent) is { } found && CanChooseModel(found, model);
    }

    private AgentChoiceView? FindStartable(string agent) =>
        _agents.FirstOrDefault(a => a.CanStart && string.Equals(a.Id, agent, StringComparison.Ordinal));

    private bool CanChooseModel(AgentChoiceView agent, string? model) =>
        model is null || (_pickModel && agent.Models is { } models && models.Any(m => string.Equals(m.Id, model, StringComparison.Ordinal)));

    private bool ClearedBy(ModelPickerPlace place, Choice taken) =>
        place.Locked is not null
        || (string.Equals(place.Agent, taken.Agent, StringComparison.Ordinal) && (!_pickModel || SameText(place.Model, taken.Model)))
        || (place.Agent.Length > 0 && !string.Equals(place.Mark, taken.Mark, StringComparison.Ordinal));

    private static bool SameText(string? left, string? right) =>
        string.Equals(left ?? string.Empty, right ?? string.Empty, StringComparison.Ordinal);

    private List<PickerGroup> BuildGroups()
    {
        if (!_pickModel)
        {
            IReadOnlyList<PickerItem> rows = [.. _agents.Select(AgentRow)];
            return rows.Count == 0 ? [] : [new PickerGroup(string.Empty, rows)];
        }

        var groups = new List<PickerGroup>();
        var switching = _choice is { IsTaken: false } choice ? Labels.PickerSwitching(choice.Agent) : null;
        if (_emptyLabel is { Length: > 0 } empty)
        {
            groups.Add(new PickerGroup(string.Empty, [new PickerItem(string.Empty, empty, switching is null, switching)]));
        }

        groups.AddRange(_agents.Select(agent => AgentModelGroup(agent, switching)));
        return groups;
    }

    private PickerGroup AgentModelGroup(AgentChoiceView agent, string? switching)
    {
        var id = agent.Id ?? string.Empty;
        var name = VisibleText.Clean(agent.Name);
        if (!agent.CanStart)
        {
            return new PickerGroup(name, [AgentRow(agent)]);
        }

        var models = ListedModels(agent);
        if (models.Count == 0)
        {
            var problem = VisibleText.Clean(agent.ModelsProblem);
            return new PickerGroup(name, [new PickerItem(id, name, switching is null, switching, problem.Length > 0 ? problem : null)]);
        }

        var items = new List<PickerItem>(models.Count + 1) { new(id, Labels.PickerAgentDefault(name), switching is null, switching) };
        items.AddRange(models.Select(m => new PickerItem(Encode(id, m.Id), m.Label, switching is null, switching)));
        return new PickerGroup(name, items);
    }

    private PickerItem AgentRow(AgentChoiceView agent)
    {
        var id = agent.Id ?? string.Empty;
        var switching = _choice is { IsTaken: false } choice ? Labels.PickerSwitching(choice.Agent) : null;
        var why = agent.CanStart ? switching : VisibleText.Clean(agent.Why);
        var names = agent.Models?.Select(static m => VisibleText.Clean(m.Name)).Where(static n => n.Length > 0).ToArray();
        var models = names is { Length: > 0 } ? Labels.PickerModels(string.Join(", ", names)) : VisibleText.Clean(agent.ModelsProblem);
        return new PickerItem(id, VisibleText.Clean(agent.Name), why is null, why, models.Length > 0 ? models : null);
    }

    private static List<(string Id, string Label)> ListedModels(AgentChoiceView agent)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var listed = new List<(string Id, string Label)>();
        foreach (var model in agent.Models ?? [])
        {
            var id = VisibleText.Clean(model.Id);
            if (id.Length == 0 || !seen.Add(id))
            {
                continue;
            }

            var label = VisibleText.Clean(model.Name);
            listed.Add((id, label.Length > 0 ? label : id));
        }

        return listed;
    }

    private static bool GroupsEqual(IReadOnlyList<PickerGroup> current, List<PickerGroup> next) =>
        current.Count == next.Count
        && current.Zip(next).All(static pair => string.Equals(pair.First.Name, pair.Second.Name, StringComparison.Ordinal) && pair.First.Items.SequenceEqual(pair.Second.Items));

    private static string Encode(string agent, string? model) =>
        model is { Length: > 0 } text ? $"{agent}{ChoiceSeparator}{text}" : agent;

    private static (string Agent, string? Model) Decode(string choiceId)
    {
        var split = choiceId.IndexOf(ChoiceSeparator, StringComparison.Ordinal);
        return split < 0 ? (choiceId, null) : (choiceId[..split], choiceId[(split + 1)..]);
    }
}
