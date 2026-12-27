namespace Aw.Sindri.Ui.ViewModels;

/// <summary>The words of Settings' label-choice line (model routing spec 8.5).</summary>
internal static partial class Labels
{
    /// <summary>The heading.</summary>
    internal const string LabelChoiceTitle = "Label choice";

    /// <summary>The label pick is off: names are the model's first label.</summary>
    internal const string LabelChoiceOff = "Label choice: off";

    /// <summary>The label pick is on but the model picker has no key, so the model's first label is used (the doctor's wording).</summary>
    internal const string LabelChoiceNeedsKey = "Label choice: on, but needs an API key";

    /// <summary>The label pick is in force.</summary>
    internal const string LabelChoiceOn = "Label choice: on";

    /// <summary>The sentence under the line: what the model picker reads, where to change it, whose retention applies.</summary>
    internal const string LabelChoiceSentence = "The model picker reads each feature's file paths and the candidate names, then picks the name shown. Change it in the profile; it takes effect when you save. Retention is the provider's.";
}
