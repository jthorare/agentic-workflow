using System.Text.Json;
using Aw.Sindri.Contracts.Workflows;

namespace Aw.Sindri.Ui.ViewModels.Workflows;

/// <summary>The run page's view model (<see cref="RunDetailViewModel"/>, continued): what its step cards are headed by, which of them show and which fold into the skipped line.</summary>
internal sealed partial class RunDetailViewModel
{
    /// <summary>The cards that show: every step but the skipped ones.</summary>
    public IReadOnlyList<NodeGroupViewModel> ShownGroups => [.. Groups.Where(static g => !g.IsSkipped)];

    /// <summary>The cards of the skipped steps, shown only when the skipped line is opened.</summary>
    public IReadOnlyList<NodeGroupViewModel> SkippedGroups => [.. Groups.Where(static g => g.IsSkipped)];

    /// <summary>True when a step was skipped.</summary>
    public bool HasSkipped => Groups.Any(static g => g.IsSkipped);

    /// <summary>"4 steps skipped".</summary>
    public string SkippedText => Labels.WfStepsSkipped(SkippedGroups.Count);

    private void GroupsChanged()
    {
        OnChanged(nameof(ShownGroups));
        OnChanged(nameof(SkippedGroups));
        OnChanged(nameof(HasSkipped));
        OnChanged(nameof(SkippedText));
    }

    // The graph card's first line (#3684), so a card on this page and its box in the graph read the same.
    private static Dictionary<string, string> NodeTitles(WorkflowView? shape)
    {
        var kinds = (shape?.Summaries ?? []).ToDictionary(static s => s.Node, static s => s.KindTitle, StringComparer.Ordinal);
        var titles = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (id, node) in SpecNodes(shape))
        {
            titles[id] = GraphCardLine.Title(Word(node, "title"), Word(node, "type"), kinds.GetValueOrDefault(id));
        }

        return titles;
    }

    // The nodes of the revision the page read, by id; a run of another revision may have one this list lacks.
    private static IEnumerable<(string Id, JsonElement Node)> SpecNodes(WorkflowView? shape)
    {
        if (shape?.Spec is not { ValueKind: JsonValueKind.Object } spec || !spec.TryGetProperty("nodes", out var nodes) || nodes.ValueKind != JsonValueKind.Array)
        {
            return [];
        }

        return nodes.EnumerateArray()
            .Select(static n => (Id: Word(n, "id"), Node: n))
            .Where(static p => p.Id.Length > 0);
    }

    private static string Word(JsonElement node, string name) =>
        node.ValueKind == JsonValueKind.Object && node.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() ?? string.Empty : string.Empty;
}
