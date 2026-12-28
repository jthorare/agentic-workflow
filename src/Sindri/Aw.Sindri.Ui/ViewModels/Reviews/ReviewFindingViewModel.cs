using System.Globalization;

namespace Aw.Sindri.Ui.ViewModels.Reviews;

/// <summary>One finding of a review (issue 6742): the file and line it names, how bad it is and what goes wrong.</summary>
internal sealed partial class ReviewFindingViewModel(string? path, int? line, string severity, string reason, string? namedPath = null, int? namedLine = null, string? comment = null)
{
    /// <summary>The file, or null when the finding names none.</summary>
    public string? Path { get; } = path;

    /// <summary>The line in the new file, or null.</summary>
    public int? Line { get; } = line;

    /// <summary>"Blocking", "Issue" or "Suggestion".</summary>
    public string Severity { get; } = Labels.ReviewSeverity(severity);

    /// <summary>What goes wrong and when.</summary>
    public string Reason { get; } = reason;

    /// <summary>"src/a.cs:12", "src/a.cs" or empty: where a finding listed above the diff points. A file the change doesn't touch has no <see cref="Path"/>, so nothing draws it on a line; what the reviewer named is still said.</summary>
    public string Place { get; } = At(path, line) ?? At(namedPath, namedLine) ?? string.Empty;

    /// <summary>True when there is a place to show.</summary>
    public bool HasPlace => Place.Length > 0;

    /// <summary>The screen-reader name.</summary>
    public string AutomationName => Labels.ReviewFindingName(Severity, Place, Reason);

    private static string? At(string? path, int? line) => (path, line) switch
    {
        (null, _) => null,
        (_, null) => path,
        _ => string.Create(CultureInfo.InvariantCulture, $"{path}:{line}"),
    };
}
