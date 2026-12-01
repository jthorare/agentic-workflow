using Aw.Kernel;
using Aw.Sindri.Ui.Api.Context;

namespace Aw.Sindri.Ui.ViewModels.Context;

/// <summary>The question first (<see cref="ContextPageViewModel"/>, continued): the files the engine returned for the last question, shown as a list (#2974).</summary>
internal sealed partial class ContextPageViewModel
{
    private const string CodePrefix = "code:";
    private const int MaxAnswerFiles = 25;
    private const int CallerFiles = 5;       // the files of the answer whose outside callers are read
    private const int CallersPerFile = 20;   // the most rows the index returns for each of them   // the rest are counted in words under the list

    private int _answerFilesHidden;

    private IReadOnlyList<AnswerFile> _askedFiles = [];

    private int? _questionFiles;   // how many files the last question's answer named (0 when none); null when the read on the page is not a question's, or was forgotten

    /// <summary>The files the last resolved question returned, in the order the answer gave them.</summary>
    public IReadOnlyList<AnswerFile> AnswerFiles { get; private set; } = [];

    /// <summary>Whether the list has files to show.</summary>
    public bool HasAnswerFiles => AnswerFiles.Count > 0;

    /// <summary>How many more files the answer named than the list shows, in words; empty when it shows them all.</summary>
    public string AnswerFilesMore => _answerFilesHidden > 0 ? Labels.ContextAnswerFilesMore(_answerFilesHidden) : string.Empty;

    /// <summary>Whether some of the answer's files are left off the list.</summary>
    public bool HasAnswerFilesMore => _answerFilesHidden > 0;

    /// <summary>The test files that cover the listed files, once the code lens has answered (#2974).</summary>
    public IReadOnlyList<string> AnswerTests { get; private set; } = [];

    /// <summary>Whether some test file covers the listed files.</summary>
    public bool HasAnswerTests => AnswerTests.Count > 0;

    /// <summary>The test list's name.</summary>
    public string AnswerTestsName { get; } = Labels.ContextAnswerTests;

    /// <summary>The list's name.</summary>
    public string AnswerFilesName { get; } = Labels.ContextAnswerFiles;

    /// <summary>A plain sentence for a stage that draws no nodes after a question; empty when the stage draws something. Read live against the whole map: once it is ready it is on the stage, so the sentence clears (#3844).</summary>
    public string StageMessage => _questionFiles is not { } count || Whole.IsReady || Map is { Nodes.Count: > 0 } ? string.Empty
        : count > 0 ? Labels.ContextStageEmptyWithFiles(count)
        : Labels.ContextStageEmpty;

    /// <summary>Whether the stage says something.</summary>
    public bool HasStageMessage => StageMessage.Length > 0;

    // The code items of the answer, each file once, in the answer's order; the reason is the engine's text, else why it named the file.
    private static List<AnswerFile> FilesOf(QueryAnchorsView answer)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        return [.. (answer.Sections ?? []).SelectMany(s => s.Items ?? []).Where(i => CodePath(i).Length > 0 && seen.Add(CodePath(i))).Select(AnswerFileOf)];
    }

    private static string CodePath(QueryItemView item) =>
        string.Equals(item.Kind, "code", StringComparison.Ordinal) && item.Node is { } node && node.StartsWith(CodePrefix, StringComparison.Ordinal) ? node[CodePrefix.Length..] : string.Empty;

    private static AnswerFile AnswerFileOf(QueryItemView item)
    {
        var path = CodePath(item);
        var slash = path.LastIndexOf('/');
        var reason = string.IsNullOrWhiteSpace(item.Text) ? string.Join(", ", item.Why ?? []) : item.Text.Trim();
        return new AnswerFile(path, path[..(slash + 1)], path[(slash + 1)..], reason);
    }

    // Called after Show: a question that resolved keeps its files on the page (the first MaxAnswerFiles, the rest counted), and a lens stage with no nodes says so.
    // Only the question's part is stored here; whether the whole map is on the stage is read live by StageMessage, and ChangedWhole raises it.
    // With the whole map ready the stage shows the whole map, not the lens, so it never draws nothing; a zoom that finds none of the answer says so itself (ContextWholeNoMatch).
    private void ShowAnswerFiles(bool fromQuestion)
    {
        var files = fromQuestion ? _askedFiles : [];
        AnswerFiles = [.. files.Take(MaxAnswerFiles)];
        AnswerTests = [];
        _answerFilesHidden = files.Count - AnswerFiles.Count;
        _questionFiles = fromQuestion ? files.Count : null;
    }

    // One code lens read for the question's anchors, after the answer is drawn: which test files cover the listed files. A refusal, an unreachable API
    // or a newer Submit leaves the list as it is: no error is drawn for it.
    private async Task ReadAnswerTests(Uri api, IReadOnlyList<string> anchors, int generation, CancellationToken cancellationToken)
    {
        if (AnswerFiles.Count == 0)
        {
            return;
        }

        var result = await Ports.Api.Code(api, new CodeQuery(anchors, Draft: false, MapVersion: null), cancellationToken).ConfigureAwait(true);
        if (!result.IsSuccess || generation != _generation)
        {
            return;
        }

        var covers = (result.Value.Files ?? []).GroupBy(f => f.Path, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.SelectMany(f => f.TestedBy).Distinct(StringComparer.Ordinal).ToList(), StringComparer.Ordinal);
        AnswerFiles = [.. AnswerFiles.Select(f => covers.TryGetValue(f.Path, out var tests) ? f with { TestedBy = tests } : f)];
        var covering = AnswerFiles.SelectMany(f => f.TestedBy).ToHashSet(StringComparer.Ordinal);
        AnswerTests = [.. (result.Value.Tests ?? []).Select(t => t.Path).Where(covering.Contains).Distinct(StringComparer.Ordinal)];
        OnChanged(nameof(AnswerFiles));
        OnChanged(nameof(AnswerTests));
        OnChanged(nameof(HasAnswerTests));
    }

    // The repo whose index answers the callers read: the repo the lens' code files name, else the picked repo, else the profile's only one; null when none is known.
    private string? CallersRepo(Result<LensesView> lenses) =>
        (lenses.IsSuccess ? lenses.Value.Bands.Code.Files.Select(f => f.Repo).FirstOrDefault(r => !string.IsNullOrEmpty(r)) : null)
        ?? _repo
        ?? (Repos.Count == 1 ? Repos[0] : null);

    // One file-callers read for the top files of the answer, after the tests: which files outside the answer call into each. No repo makes no call. A refusal,
    // an unreachable API or a newer Submit leaves the list as it is: no error is drawn for it.
    private async Task ReadAnswerCallers(Uri api, string? repo, int generation, CancellationToken cancellationToken)
    {
        if (AnswerFiles.Count == 0 || string.IsNullOrEmpty(repo))
        {
            return;
        }

        var paths = AnswerFiles.Take(CallerFiles).Select(f => f.Path).ToList();
        var result = await Ports.Api.FileCallers(api, repo, paths, CallersPerFile, cancellationToken).ConfigureAwait(true);
        if (!result.IsSuccess || generation != _generation)
        {
            return;
        }

        var callers = result.Value.Rows.GroupBy(r => r.Callee.File, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.Select(r => r.Caller.File).Distinct(StringComparer.Ordinal).ToList(), StringComparer.Ordinal);
        AnswerFiles = [.. AnswerFiles.Select(f => callers.TryGetValue(f.Path, out var from) ? f with { CalledFrom = from } : f)];
        OnChanged(nameof(AnswerFiles));
    }
}
