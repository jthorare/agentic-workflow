using Aw.Sindri.Ui.ViewModels.Controls;

namespace Aw.Sindri.Ui.ViewModels.Workflows;

/// <summary>The Workflows step editor's agent and model picker (<see cref="WorkflowsPageViewModel"/>, continued; issue 5696 L25).</summary>
internal sealed partial class WorkflowsPageViewModel
{
    private const string RunAgentBlockType = "run_agent";
    private const string AgentFieldName = "agent";
    private const string ModelFieldName = "model";

    private bool _applyingStepAgent;

    /// <summary>The agent and model picker of the open run_agent step.</summary>
    public ModelPickerViewModel StepAgent => field ??= new ModelPickerViewModel(
        Api,
        () => _url,
        (selection, _) => ApplyStepAgent(selection),
        new ModelPickerOptions(PickModel: true, EmptyLabel: Labels.PickerOrderDecides));

    /// <summary>The caption above the run_agent step's agent and model picker.</summary>
#pragma warning disable CA1822, MA0041 // a fixed word is a property because the view binds it
    public string StepAgentCaption => Labels.PickerStepCaption;
#pragma warning restore CA1822, MA0041

    private void SyncStepAgent()
    {
        if (_applyingStepAgent)
        {
            return;
        }

        if (!IsSettingsOpen
            || !string.Equals(Editor.ActiveBlockType, RunAgentBlockType, StringComparison.Ordinal)
            || StepAgentFields() is not (ConfigFieldViewModel agentField, ConfigFieldViewModel modelField))
        {
            StepAgent.Show(place: null);
            return;
        }

        var agent = agentField.Text.Trim();
        var model = modelField.Text.Trim() is { Length: > 0 } text ? text : null;
        var locked = Editor.NeedsReload ? (Editor.ReloadPromptText.Length > 0 ? Editor.ReloadPromptText : Labels.WfEditChangedElsewhere) : Editor.IsSending ? Labels.WfEditSaving : null;
        StepAgent.Show(new ModelPickerPlace($"{Editor.Slug}:{Editor.ActiveNodeId}", agent, model, $"{agent}|{model}", locked));
    }

    private Task<bool> ApplyStepAgent(ModelPickerSelection selection)
    {
        if (!IsSettingsOpen || Editor.IsSending || Editor.NeedsReload
            || !string.Equals(Editor.ActiveBlockType, RunAgentBlockType, StringComparison.Ordinal)
            || StepAgentFields() is not (ConfigFieldViewModel agentField, ConfigFieldViewModel modelField))
        {
            return Task.FromResult(false);
        }

        _applyingStepAgent = true;
        try
        {
            agentField.Text = selection.Agent;
            modelField.Text = selection.Model ?? string.Empty;
        }
        finally
        {
            _applyingStepAgent = false;
        }

        SyncStepAgent();
        return Task.FromResult(true);
    }

    private void OnWatchedFieldChanged(ConfigFieldViewModel field, string? propertyName)
    {
        OnChanged(nameof(CanSave));   // a new step's Save turns on as its required fields are filled
        if (string.Equals(propertyName, nameof(ConfigFieldViewModel.Text), StringComparison.Ordinal)
            && (string.Equals(field.Name, AgentFieldName, StringComparison.Ordinal) || string.Equals(field.Name, ModelFieldName, StringComparison.Ordinal)))
        {
            SyncStepAgent();
        }
    }

    private (ConfigFieldViewModel Agent, ConfigFieldViewModel Model)? StepAgentFields()
    {
        var agent = Editor.Fields.FirstOrDefault(static f => string.Equals(f.Name, AgentFieldName, StringComparison.Ordinal));
        var model = Editor.Fields.FirstOrDefault(static f => string.Equals(f.Name, ModelFieldName, StringComparison.Ordinal));
        return agent is not null && model is not null ? (agent, model) : null;
    }
}
