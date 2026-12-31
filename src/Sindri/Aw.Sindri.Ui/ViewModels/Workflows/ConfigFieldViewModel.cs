using Aw.Sindri.Contracts.Workflows;

namespace Aw.Sindri.Ui.ViewModels.Workflows;

/// <summary>One config field of the selected node's form: its name, its type in words, the text being edited, and the line under it when the text can't be sent.</summary>
internal sealed class ConfigFieldViewModel : ObservableObject
{
    private static readonly string[] _codeAdvanced = ["repo", "branch", "timeout", "memoryMb"];

    internal ConfigFieldViewModel(WorkflowBlockField field, string text, string blockType = "", string example = "")
    {
        var isCodeBlock = string.Equals(blockType, "code", StringComparison.Ordinal);
        IsCode = isCodeBlock && string.Equals(field.Name, "code", StringComparison.Ordinal);
        InAdvanced = isCodeBlock && _codeAdvanced.Contains(field.Name, StringComparer.Ordinal);
        Example = example;
        Name = field.Name;
        Picker = new FieldPickerViewModel { Bare = string.Equals(blockType, "condition", StringComparison.Ordinal) && string.Equals(field.Name, "when", StringComparison.Ordinal) };   // why: the validator reads a condition's "when" with the condition parser, which takes bare references (ExampleReferences.IsCondition)
        Type = field.Type;
        IsRequired = field.Required;
        Label = field.Caption.Length > 0 ? field.Caption : field.Name;
        Caption = Labels.WfFieldCaption(Label, field.Required);
        IsClosedList = field.Choices is { Count: > 0 };
        Presets = (IsClosedList ? field.Choices : field.Presets) ?? [];
        HidesRawText = !IsClosedList && Presets.Any(p => !string.Equals(p.Label, p.Value, StringComparison.Ordinal));
        (Text, Original) = (text, text);
        ShowAdvanced = text.Length > 0 && SelectedPreset is null;   // a value no preset names must be seen, not hidden
    }

    /// <summary>The "/" field picker of this field (#3033).</summary>
    public FieldPickerViewModel Picker { get; }

    /// <summary>True when the field takes text a reference can go in: not a check box, not a closed list and not the Code step's program (the validator reads no references there).</summary>
    public bool AllowsPicker => !IsBoolean && !IsCode && !IsClosedList;

    /// <summary>Opens the picker for a "/" just typed, when this field takes one.</summary>
    /// <param name="text">The field's text with the slash in it.</param>
    /// <param name="caret">The caret, after the slash.</param>
    /// <returns>True when the picker opened.</returns>
    internal bool TryOpenPicker(string text, int caret) => AllowsPicker && Picker.TryOpen(text, caret);

    /// <summary>Opens the picker at the caret with nothing typed (the GRAPH-PROMPT-001 fix asks for it), when this field takes one.</summary>
    /// <returns>True when the picker opened.</returns>
    internal bool OpenPickerAtCaret() => AllowsPicker && Picker.OpenAtCaret();

    /// <summary>The values to pick from: the closed list when the field has one, else its presets; empty when it has neither.</summary>
    public IReadOnlyList<WorkflowBlockChoice> Presets { get; }

    /// <summary>True when the field is picked from a list (a closed list or presets) and its type is one line.</summary>
    public bool HasPresets => Presets.Count > 0 && IsSingleLine;

    /// <summary>True when only the listed values are valid: no text box.</summary>
    public bool IsClosedList { get; }

    /// <summary>True when the presets' labels differ from their values ("Every weekday at 7:00" for "0 7 * * 1-5"): the raw text is an advanced view. A time zone's labels are its values, so its text stays beside the list.</summary>
    public bool HidesRawText { get; }

    /// <summary>True when the Advanced toggle is shown.</summary>
    public bool HasAdvanced => HasPresets && HidesRawText;

    /// <summary>The Advanced toggle's words.</summary>
#pragma warning disable CA1822, MA0041 // a fixed word is a property because the view binds it
    public string AdvancedText => Labels.WfFieldAdvanced;
#pragma warning restore CA1822, MA0041

    /// <summary>True when the raw text is open.</summary>
    public bool ShowAdvanced { get; set { Set(ref field, value); OnChanged(nameof(IsRawVisible)); } }

    /// <summary>True when the text box shows: a one-line field with no closed list, and no presets hiding its raw text unless Advanced is open.</summary>
    public bool IsRawVisible => IsSingleLine && !IsClosedList && (!HidesRawText || ShowAdvanced);

    /// <summary>The preset the text equals, or null; picking one sets the text.</summary>
    public WorkflowBlockChoice? SelectedPreset
    {
        get => Presets.FirstOrDefault(p => string.Equals(p.Value, Text.Trim(), StringComparison.Ordinal));
        set
        {
            if (value is not null)
            {
                Text = value.Value;
            }
        }
    }

    /// <summary>True for the Code step's program: a monospace multi-line box.</summary>
    public bool IsCode { get; }

    /// <summary>The block's example for this field, shown under it; empty when it has none.</summary>
    public string Example { get; }

    /// <summary>True when there is an example under the field.</summary>
    public bool HasExample => Example.Length > 0;

    /// <summary>True when the field sits in the closed Advanced group.</summary>
    public bool InAdvanced { get; }

    /// <summary>True when the field is drawn: it is not in the Advanced group, or the group is open.</summary>
    public bool IsShown => !InAdvanced || GroupOpen;

    /// <summary>True when the Advanced group this field may sit in is open; the editor sets it.</summary>
    public bool GroupOpen { get; internal set { Set(ref field, value); OnChanged(nameof(IsShown)); OnChanged(nameof(IsRawVisible)); } }

    /// <summary>The config key.</summary>
    public string Name { get; }

    /// <summary>The automation id of this field's checkbox: "EditorFieldCheck." and the config key, so a driver can target one field's checkbox (#3111).</summary>
    public string CheckAutomationId => "EditorFieldCheck." + Name;

    /// <summary>"text", "boolean", "number", "text list" or "object", as the block list serves it.</summary>
    public string Type { get; }

    /// <summary>True when the config must have the field.</summary>
    public bool IsRequired { get; }

    /// <summary>The text being edited: a text list has one item per line, an object is JSON.</summary>
    public string Text { get; set { Set(ref field, value); OnChanged(nameof(IsOn)); OnChanged(nameof(IsChanged)); OnChanged(nameof(SelectedPreset)); } }

    /// <summary>The hint the empty text box shows: a new step's example value, with a step the new one can't read named "&lt;step id&gt;" (#3944, #4272); empty for an existing step.</summary>
    public string Placeholder { get; init; } = string.Empty;

    /// <summary>The text the field had when the form was made: Save sends only the fields that differ from it.</summary>
    public string Original { get; }

    /// <summary>True when the text was changed since the form was made.</summary>
    public bool IsChanged => !string.Equals(Text, Original, StringComparison.Ordinal);

    /// <summary>The field's caption from the API (its name when none came), with "(required)" when it must have a value.</summary>
    public string Caption { get; }

    /// <summary>True for a field edited with a check box.</summary>
    public bool IsBoolean => string.Equals(Type, "boolean", StringComparison.Ordinal);

    /// <summary>True for a field edited with several lines (a text list or an object).</summary>
    public bool IsMultiline => IsCode || string.Equals(Type, "text list", StringComparison.Ordinal) || string.Equals(Type, "object", StringComparison.Ordinal);

    /// <summary>True for a multi-line field that is not the code box: it keeps the small proportional box.</summary>
    public bool IsPlainLines => IsMultiline && !IsCode;

    /// <summary>True for a field edited with one line (text and number).</summary>
    public bool IsSingleLine => !IsBoolean && !IsMultiline;

    /// <summary>A boolean field as a check box: checked when the text is "true". Unchecking writes "false", so an unset field checked and then unchecked sends false rather than removing the key: the box shows a value, and the value it shows is the one sent.</summary>
    public bool IsOn { get => string.Equals(Text.Trim(), "true", StringComparison.OrdinalIgnoreCase); set => Text = value ? "true" : "false"; }

    /// <summary>Why the text can't be sent, or empty.</summary>
    public string ErrorText { get; internal set { Set(ref field, value); OnChanged(nameof(HasError)); } } = string.Empty;

    /// <summary>True when there is a line under the field.</summary>
    public bool HasError => ErrorText.Length > 0;

    /// <summary>The caption without "(required)": what a line about the field names it by.</summary>
    internal string Label { get; }

    /// <summary>The line that says why a step's Save is off ("Fill in Title to save."), on its first empty required field of a new step, or on the first field of an "exactly one of" group that has none or two; empty otherwise (#4330, #4359).</summary>
    public string NeedText { get; private set { Set(ref field, value); OnChanged(nameof(HasNeed)); } } = string.Empty;

    /// <summary>True when the field shows <see cref="NeedText"/>.</summary>
    public bool HasNeed => NeedText.Length > 0;

    /// <summary>Shows or clears the "why Save is off" line.</summary>
    /// <param name="line">The words to show, or empty to clear the line.</param>
    internal void MarkNeeded(string line) => NeedText = line;
}
