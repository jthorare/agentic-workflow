using System.Collections.ObjectModel;

namespace Aw.Sindri.Ui.ViewModels.Workflows;

/// <summary>
/// The Workflows page (<see cref="WorkflowsPageViewModel"/>, continued): the templates of the New workflow form. The form opens with the built-in ones;
/// the list Sindri serves replaces them, and when it can't be read the form says so.
/// </summary>
internal sealed partial class WorkflowsPageViewModel
{
    /// <summary>The starter templates the form offers.</summary>
    public ObservableCollection<TemplateChoice> Templates { get; } = [];

    /// <summary>The template picked, by name.</summary>
    public string SelectedTemplate
    {
        get;
        set
        {
            Set(ref field, value);
            OnChanged(nameof(SelectedChoice));
            OnChanged(nameof(SelectedDescription));
        }
    } = string.Empty;

    /// <summary>The template picked, for the picker.</summary>
    public TemplateChoice? SelectedChoice
    {
        get => Templates.FirstOrDefault(t => string.Equals(t.Name, SelectedTemplate, StringComparison.Ordinal));
        set
        {
            if (value is not null)
            {
                SelectedTemplate = value.Name;
            }
        }
    }

    /// <summary>What the picked template does, in one line.</summary>
    public string SelectedDescription => SelectedChoice?.Description ?? string.Empty;

    private int _newestTemplatesRead;   // each open starts a read: an earlier one that answers late writes nothing

    // The templates Sindri serves replace the ones the form opened with. A read that fails, or a Sindri that serves no starters, leaves those and says so.
    private async Task ReadTemplates()
    {
        if (_url is not { } url)
        {
            return;
        }

        var read = ++_newestTemplatesRead;
        var served = await Api.WorkflowTemplates(url, CancellationToken.None).ConfigureAwait(true);
        if (read != _newestTemplatesRead)
        {
            return;
        }

        if (served.IsError || served.Value.Starters is not { Count: > 0 } starters)
        {
            TemplatesNote = Labels.WfTemplatesUnread;
            return;
        }

        var picked = SelectedTemplate;
        Templates.Clear();
        foreach (var starter in starters)
        {
            Templates.Add(new TemplateChoice(starter.Name, starter.Title, starter.Description));
        }

        TemplatesNote = string.Empty;
        SelectedTemplate = Templates.Any(t => string.Equals(t.Name, picked, StringComparison.Ordinal)) ? picked : Templates[0].Name;
        OnChanged(nameof(SelectedChoice));
        OnChanged(nameof(SelectedDescription));
    }

    /// <summary>The read of the templates Sindri can start a workflow from, started when the form opens.</summary>
    internal Task TemplatesRead { get; private set; } = Task.CompletedTask;

    /// <summary>What the form says when it offers only the built-in templates; empty when Sindri's own list shows.</summary>
    public string TemplatesNote { get; private set { Set(ref field, value); OnChanged(nameof(HasTemplatesNote)); } } = string.Empty;

    /// <summary>True when the note about the templates shows.</summary>
    public bool HasTemplatesNote => TemplatesNote.Length > 0;
}
