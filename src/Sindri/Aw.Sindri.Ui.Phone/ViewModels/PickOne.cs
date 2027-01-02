using Aw.Sindri.Ui.ViewModels;

namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>A choice of one out of a few words.</summary>
internal sealed class PickOne : ObservableObject
{
    /// <summary>A choice.</summary>
    /// <param name="label">What is chosen.</param>
    /// <param name="words">The words.</param>
    /// <param name="first">The one that is on at first.</param>
    internal PickOne(string label, IEnumerable<string> words, string first)
    {
        Label = label;
        Options = [.. words.Select(w => new PickOption(w, new PhoneCommand(() => Value = w)))];
        Value = first;
    }

    public string Label { get; }

    public IReadOnlyList<PickOption> Options { get; }

    public string Value
    {
        get;
        internal set
        {
            Set(ref field, value);
            foreach (var option in Options)
            {
                option.IsOn = string.Equals(option.Label, value, StringComparison.Ordinal);
            }
        }
    }
}
