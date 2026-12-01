namespace Aw.Sindri.Ui.ViewModels.Context;

/// <summary>One file the engine returned for a question: where it is and why the engine named it (#2974).</summary>
/// <param name="Path">The full repo path.</param>
/// <param name="Directory">The directory part with its trailing slash, drawn dimmed; empty for a file at the root.</param>
/// <param name="Name">The file name, drawn in full strength.</param>
/// <param name="Reason">The engine's reason for the file.</param>
internal sealed record AnswerFile(string Path, string Directory, string Name, string Reason)
{
    /// <summary>The paths of the test files that cover it; empty until the code lens answers (#2974).</summary>
    public IReadOnlyList<string> TestedBy { get; init; } = [];

    /// <summary>Whether a test file covers it.</summary>
    public bool HasTests => TestedBy.Count > 0;

    /// <summary>The covering tests in words, by file name.</summary>
    public string TestedByText => Labels.ContextTestedBy(TestedBy);

    /// <summary>The paths of the files outside the answer that call into it; empty until the callers read answers (#4836).</summary>
    public IReadOnlyList<string> CalledFrom { get; init; } = [];

    /// <summary>Whether some outside file calls into it.</summary>
    public bool HasCallers => CalledFrom.Count > 0;

    /// <summary>The calling files in words: how many, then the first names.</summary>
    public string CalledFromText => Labels.ContextCalledFrom(CalledFrom);
}
