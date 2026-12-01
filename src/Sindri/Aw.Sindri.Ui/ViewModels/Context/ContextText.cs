using System.Text;

namespace Aw.Sindri.Ui.ViewModels.Context;

/// <summary>The answer as plain lines for an agent prompt: one builder method per section, in the order shown (#2974). A section with nothing to say adds no lines.</summary>
internal static class ContextText
{
    /// <summary>The whole text: the question, then the files, then the tests; sections are separated by one blank line.</summary>
    /// <param name="question">The question the answer belongs to.</param>
    /// <param name="files">The answer's files, as shown.</param>
    /// <param name="tests">The test files that cover them, as shown.</param>
    /// <returns>Lines ending in a newline.</returns>
    internal static string Build(string question, IReadOnlyList<AnswerFile> files, IReadOnlyList<string> tests)
    {
        var sections = new[] { QuestionSection(question), FilesSection(files), TestsSection(tests) };
        return string.Concat(sections.Where(s => s.Length > 0).Select((s, i) => (i == 0 ? string.Empty : "\n") + s));
    }

    private static string QuestionSection(string question) => question.Length == 0 ? string.Empty : $"Question: {question}\n";

    private static string FilesSection(IReadOnlyList<AnswerFile> files)
    {
        if (files.Count == 0)
        {
            return string.Empty;
        }

        var text = new StringBuilder("Files:\n");
        foreach (var file in files)
        {
            _ = text.Append("- ").Append(file.Path);
            if (file.Reason.Length > 0)
            {
                _ = text.Append(": ").Append(file.Reason);
            }

            _ = text.Append('\n');
            if (file.HasTests)
            {
                _ = text.Append("  tested by: ").Append(string.Join(", ", file.TestedBy)).Append('\n');
            }
        }

        return text.ToString();
    }

    private static string TestsSection(IReadOnlyList<string> tests) =>
        tests.Count == 0 ? string.Empty : "Tests:\n" + string.Concat(tests.Select(t => $"- {t}\n"));
}
