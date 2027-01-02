using System.Collections.ObjectModel;
using System.Globalization;
using Aw.Sindri.Contracts.Boards;

namespace Aw.Sindri.Ui.ViewModels.Board;

/// <summary>Board Settings and Stage-to-Workflow Bindings state (<see cref="BoardHubViewModel"/>, continued; issue 5524).</summary>
internal sealed partial class BoardHubViewModel
{
    private static readonly IReadOnlyList<string> _triggerChoices = [Labels.BoardTriggerEnter, Labels.BoardTriggerExit];

    private readonly HashSet<string> _updatingBindings = new(StringComparer.Ordinal);
    private IReadOnlyList<BoardBindingRowView> _rawBindings = [];
    private IReadOnlyList<string> _circles = [];
    private bool _savingBinding;
    private bool _updatingAutoMove;
    private bool _archivingBoard;

    /// <summary>True when auto-move is enabled on the active board.</summary>
    public bool BoardAutoMove
    {
        get;
        private set
        {
            if (field == value)
            {
                return;
            }

            Set(ref field, value);
            Changed(nameof(BindingCircles), nameof(HasBindingCircles), nameof(FactsDetail));
        }
    }

    /// <summary>True while the right-side Board Settings / Stage Workflows panel is open.</summary>
    public bool IsSettingsOpen
    {
        get;
        private set
        {
            if (field == value)
            {
                return;
            }

            Set(ref field, value);
        }
    }

    /// <summary>Configured non-disabled stage bindings on the active board.</summary>
    public ObservableCollection<BoardBindingItemViewModel> Bindings { get; } = [];

    /// <summary>The circles that the board's bindings form, one sentence a line; empty when there is none or Auto-move is off (issue 5567).</summary>
    public string BindingCircles => BoardAutoMove ? string.Join('\n', _circles) : string.Empty;

    /// <summary>True when <see cref="BindingCircles"/> has something to say.</summary>
    public bool HasBindingCircles => BindingCircles.Length > 0;

    /// <summary>True when at least one stage binding is configured.</summary>
    public bool HasBindings => Bindings.Count > 0;

    /// <summary>True when no stage binding is configured.</summary>
    public bool ShowsNoBindings => Bindings.Count == 0;

    /// <summary>Count of active (non-paused, non-disabled) bindings on this board.</summary>
    public int ActiveBindingsCount => Bindings.Count(static b => b.IsActive);

    /// <summary>Workflows button label in the board strip ("Workflows" or "Workflows (N)").</summary>
    public string WorkflowsButtonText => ActiveBindingsCount > 0
        ? string.Create(CultureInfo.InvariantCulture, $"{Labels.BoardWorkflowsButton} ({ActiveBindingsCount})")
        : Labels.BoardWorkflowsButton;

    /// <summary>Live workflow slugs fetched from GET /sindri/workflows for the picker.</summary>
    public ObservableCollection<string> AvailableWorkflowSlugs { get; } = [];

    /// <summary>True when at least one workflow slug is available in the picker.</summary>
    public bool HasAvailableWorkflows => AvailableWorkflowSlugs.Count > 0;

    /// <summary>Outcome column choices: "(Keep column)" followed by every column on the board.</summary>
    public ObservableCollection<string> OutcomeColumnChoices { get; } = [Labels.BoardSettingsNoOutcome];

    /// <summary>Selected stage/column in the quick-add binding form.</summary>
    public string? DraftColumn
    {
        get;
        set
        {
            if (string.Equals(field, value, StringComparison.Ordinal))
            {
                return;
            }

            Set(ref field, value);
            OnChanged(nameof(CanSaveBinding));
        }
    }

    /// <summary>Selected trigger label ("On enter" / "On exit") in the quick-add binding form.</summary>
    public string DraftTrigger { get; set => Set(ref field, value); } = Labels.BoardTriggerEnter;

    /// <summary>Selected workflow slug from the live workflows picker; picking fills <see cref="DraftWorkflowSlug"/>.</summary>
    public string? SelectedWorkflowSlug
    {
        get;
        set
        {
            if (string.Equals(field, value, StringComparison.Ordinal))
            {
                return;
            }

            Set(ref field, value);
            if (!string.IsNullOrWhiteSpace(value))
            {
                DraftWorkflowSlug = value;
            }
        }
    }

    /// <summary>Workflow slug typed or picked for the new binding.</summary>
    public string DraftWorkflowSlug
    {
        get;
        set
        {
            var next = value ?? string.Empty;
            if (string.Equals(field, next, StringComparison.Ordinal))
            {
                return;
            }

            Set(ref field, next);
            OnChanged(nameof(CanSaveBinding));
        }
    } = string.Empty;

    /// <summary>Selected destination column on success, or "(Keep column)".</summary>
    public string? DraftOutcomeColumn { get; set => Set(ref field, value); } = Labels.BoardSettingsNoOutcome;

    /// <summary>Inline refusal or validation message inside Board Settings.</summary>
    public string SettingsError
    {
        get;
        private set
        {
            if (string.Equals(field, value, StringComparison.Ordinal))
            {
                return;
            }

            Set(ref field, value);
            OnChanged(nameof(HasSettingsError));
        }
    } = string.Empty;

    /// <summary>True when Board Settings has an error to show.</summary>
    public bool HasSettingsError => SettingsError.Length > 0;

    /// <summary>Short confirmation message after saving a binding or updating settings.</summary>
    public string SettingsStatus
    {
        get;
        private set
        {
            if (string.Equals(field, value, StringComparison.Ordinal))
            {
                return;
            }

            Set(ref field, value);
            OnChanged(nameof(HasSettingsStatus));
        }
    } = string.Empty;

    /// <summary>True when Board Settings has a confirmation note to show.</summary>
    public bool HasSettingsStatus => SettingsStatus.Length > 0;

    /// <summary>True when the Add/Save binding button can submit.</summary>
    public bool CanSaveBinding => !_savingBinding && !string.IsNullOrWhiteSpace(DraftColumn) && !string.IsNullOrWhiteSpace(DraftWorkflowSlug);

    /// <summary>True after clicking "Archive board" while awaiting the second confirmation click.</summary>
    public bool IsArchiveConfirming
    {
        get;
        private set
        {
            if (field == value)
            {
                return;
            }

            Set(ref field, value);
            OnChanged(nameof(IsNotArchiveConfirming));
        }
    }

    /// <summary>True before clicking "Archive board".</summary>
    public bool IsNotArchiveConfirming => !IsArchiveConfirming;

    /// <summary>True when the Archive board controls can be clicked.</summary>
    public bool CanArchiveBoard => !_archivingBoard && !string.IsNullOrWhiteSpace(_board);

#pragma warning disable CA1822, MA0041 // fixed words are properties because the view binds them
    public IReadOnlyList<string> TriggerChoices => _triggerChoices;

    public string WorkflowsButtonName => Labels.BoardWorkflowsButtonName;

    public string CirclesText => Labels.BoardCircles;

    public string SettingsTitle => Labels.BoardSettingsTitle;

    public string SettingsCloseName => Labels.BoardSettingsClose;

    public string SettingsAutoMoveTitle => Labels.BoardSettingsAutoMoveTitle;

    public string SettingsAutoMoveHelp => Labels.BoardSettingsAutoMoveHelp;

    public string SettingsAddTitle => Labels.BoardSettingsAddTitle;

    public string SettingsColumnLabel => Labels.BoardSettingsColumnLabel;

    public string SettingsTriggerLabel => Labels.BoardSettingsTriggerLabel;

    public string SettingsWorkflowLabel => Labels.BoardSettingsWorkflowLabel;

    public string SettingsWorkflowPrompt => Labels.BoardSettingsWorkflowPrompt;

    public string SettingsWorkflowPickerName => Labels.BoardSettingsWorkflowPickerName;

    public string SettingsOutcomeLabel => Labels.BoardSettingsOutcomeLabel;

    public string SettingsSaveBindingText => Labels.BoardSettingsSaveBinding;

    public string SettingsBindingsTitle => Labels.BoardSettingsBindingsTitle;

    public string SettingsNoBindingsText => Labels.BoardSettingsNoBindings;

    public string SettingsArchiveTitle => Labels.BoardSettingsArchiveTitle;

    public string SettingsArchiveHelp => Labels.BoardSettingsArchiveHelp;

    public string SettingsArchiveButtonText => Labels.BoardSettingsArchiveButton;

    public string SettingsArchiveConfirmText => Labels.BoardSettingsArchiveConfirm;

    public string SettingsArchiveCancelText => Labels.BoardSettingsArchiveCancel;
#pragma warning restore CA1822, MA0041
}
