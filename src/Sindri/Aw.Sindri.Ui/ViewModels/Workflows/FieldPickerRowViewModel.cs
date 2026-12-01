namespace Aw.Sindri.Ui.ViewModels.Workflows;

/// <summary>One row of the "/" field picker (#3033): one output field of one earlier step (or the trigger), with the type the block serves and, once the last run is read, a sample value.</summary>
internal sealed class FieldPickerRowViewModel : ObservableObject
{
    /// <summary>Makes a row.</summary>
    /// <param name="nodeId">The id of the step the field belongs to; the last run's node outputs are found by it.</param>
    /// <param name="stepTitle">The step's title as the sheet names it.</param>
    /// <param name="root">What a reference starts with: the step's id, or "trigger" for the trigger.</param>
    /// <param name="field">The output field's name.</param>
    /// <param name="type">The field's type as the block serves it ("string"; a trailing "?" is dropped).</param>
    /// <param name="reference">The whole reference when it is not "root.field" ("item", "itemIndex"); null for the usual one.</param>
    internal FieldPickerRowViewModel(string nodeId, string stepTitle, string root, string field, string type, string? reference = null)
    {
        (NodeId, StepTitle, Field, Type, Reference) = (nodeId, stepTitle, field, type.TrimEnd('?'), reference ?? (root + "." + field));
    }

    /// <summary>The id of the step the field belongs to.</summary>
    internal string NodeId { get; }

    /// <summary>The step's title.</summary>
    public string StepTitle { get; }

    /// <summary>The output field's name.</summary>
    public string Field { get; }

    /// <summary>The field's type in words.</summary>
    public string Type { get; }

    /// <summary>The reference as the graph validator reads it, without braces ("agent.summary", "trigger.payload").</summary>
    public string Reference { get; }

    /// <summary>The value the last run (or the picked event) held for the field, cut to one short line; null while unknown.</summary>
    public string? Sample { get; private set { Set(ref field, value); OnChanged(nameof(DetailText)); } }

    /// <summary>What the row shows at its right: "= fix: tidy" with a sample, else the type.</summary>
    public string DetailText => Sample is { } sample ? Labels.WfPickerSample(sample) : Type;

    /// <summary>The row as one text for a screen reader: step, field and what the detail says.</summary>
    public string Name => Labels.WfPickerRowName(StepTitle, Field, DetailText);

    /// <summary>True when the row is the one Enter picks.</summary>
    public bool IsSelected { get; internal set => Set(ref field, value); }

    /// <summary>Shows a sample value on the row.</summary>
    /// <param name="sample">The value, or null for none.</param>
    internal void SetSample(string? sample)
    {
        Sample = sample;
        OnChanged(nameof(Name));
    }
}
