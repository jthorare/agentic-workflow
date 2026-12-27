using System.Globalization;

namespace Aw.Sindri.Ui.ViewModels.Reviews;

/// <summary>One finding of a review (issue 6742): the file and line it names, how bad it is and what goes wrong.</summary>
internal sealed class ReviewFindingViewModel(string? path, int? line, string severity, string reason)
{
    /// <summary>The file, or null when the finding names none.</summary>
    public string? Path { get; } = path;

    /// <summary>The line in the new file, or null.</summary>
    public int? Line { get; } = line;

    /// <summary>"Blocking", "Issue" or "Suggestion".</summary>
    public string Severity { get; } = Labels.ReviewSeverity(severity);

    /// <summary>What goes wrong and when.</summary>
    public string Reason { get; } = reason;

    /// <summary>"src/a.cs:12", "src/a.cs" or empty: where a finding listed above the diff points.</summary>
    public string Place => (Path, Line) switch
    {
        (null, _) => string.Empty,
        (_, null) => Path,
        _ => string.Create(CultureInfo.InvariantCulture, $"{Path}:{Line}"),
    };

    /// <summary>True when there is a place to show.</summary>
    public bool HasPlace => Place.Length > 0;

    /// <summary>The screen-reader name.</summary>
    public string AutomationName => Labels.ReviewFindingName(Severity, Place, Reason);
}
