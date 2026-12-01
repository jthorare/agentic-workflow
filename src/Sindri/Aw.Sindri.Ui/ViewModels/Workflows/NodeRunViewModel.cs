using System.Text.Json;
using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.Api.Workflows;

namespace Aw.Sindri.Ui.ViewModels.Workflows;

/// <summary>One execution of one node: status as a glyph and a word, then input, output, the cut-short note and the error as served.</summary>
internal sealed class NodeRunViewModel : ObservableObject
{
    private readonly Func<NodeRunViewModel, bool, CancellationToken, Task>? _control;
    private readonly Func<string, CancellationToken, Task>? _edit;
    private readonly Func<string, CancellationToken, Task>? _rerun;

    internal NodeRunViewModel(NodeRunView run, int count, Func<NodeRunViewModel, bool, CancellationToken, Task>? control = null, Func<string, CancellationToken, Task>? edit = null, string nodeType = "", Func<string, CancellationToken, Task>? rerun = null)
    {
        (_control, _edit, _rerun) = (control, edit, rerun);
        HasTitle = run.ItemIndex > 0 || count > 0;   // a node that runs once is named by the group's heading (#3307); a collect's own row reads "Result" (#4341)
        TitleText = run.ItemIndex > 0 ? Labels.WfItemTitle(run.ItemIndex, count) : HasTitle ? Labels.WfCollectResultTitle : string.Empty;
        var (glyph, word) = Labels.WfChip(run.Status);
        Tone = RunStatus.Tone(run.Status);
        (ChipWord, ChipGlyph, ChipToneWord) = (word, glyph, RunStatus.ToneWord(run.Status));
        (CodeText, InputText) = WorkflowJson.CodeAndRest(run.Input);
        var (sentTitle, sentBody) = NotificationSent(nodeType, run);
        (IsNotification, SentTitle, SentBody, SentTarget) = (sentTitle.Length > 0, sentTitle, sentBody, sentTitle.Length > 0 ? Labels.WfNotifySentTo : string.Empty);
        OutputText = IsNotification ? string.Empty : WorkflowJson.Pretty(run.Output);   // a notification's output is always empty: the card shows what it sent instead
        IsTruncated = run.Truncated;
        Would = WouldOf(run);
        ErrorText = ErrorOf(run);
        DurationText = DurationOf(run);
        Name = Labels.WfNodeRunName(HasTitle ? TitleText : run.Node, word.ToLowerInvariant(), ErrorText);
        (Node, ItemIndex, Agent, Restored) = (run.Node, run.ItemIndex, run.Agent, run.Restored);
    }

    /// <summary>What a test run's step would have done, one sentence each as Sindri recorded them ("would have: notify 'Main gate red'"); empty on a live run and on a step that recorded none (#3200).</summary>
    public IReadOnlyList<string> Would { get; }

    /// <summary>True when the step recorded "would have" rows.</summary>
    public bool HasWould => Would.Count > 0;

    /// <summary>The rows' heading.</summary>
#pragma warning disable CA1822, MA0041 // a fixed word is a property because the view binds it
    public string WouldHeading => Labels.WfWouldHeading;
#pragma warning restore CA1822, MA0041

    /// <summary>True when a re-run copied this step from its source run, as served (#4785).</summary>
    public bool Restored { get; }

    /// <summary>The source run's id when the chip says "Reused from run #N", else empty; pressing the chip opens that run.</summary>
    public string ReusedFromId { get; private set; } = string.Empty;

    /// <summary>"Reused from run #N" on a restored step, else empty.</summary>
    public string ReusedText { get; private set; } = string.Empty;

    /// <summary>True when the reused chip shows in place of the status chip.</summary>
    public bool IsReused => ReusedFromId.Length > 0;

    /// <summary>True when the status chip shows.</summary>
    public bool ShowsStatusChip => !IsReused;

    internal void ShowReused(string sourceRunId, string text)
    {
        (ReusedFromId, ReusedText) = (sourceRunId, text);
        OnChanged(nameof(IsReused));
        OnChanged(nameof(ShowsStatusChip));
        OnChanged(nameof(ReusedText));
    }

    // The engine's text stays under the run's Details (#3304): the row says the sentence when there is one.
    private static string ErrorOf(NodeRunView run) => run.Failure?.Sentence ?? run.Error ?? string.Empty;

    // The recorder's rows ride in the output as "would": an array of the sentences, in order (GraphTestWalk). Anything else in it is not a row.
    private static IReadOnlyList<string> WouldOf(NodeRunView run) =>
        run.Output is { ValueKind: JsonValueKind.Object } output && output.TryGetProperty("would", out var rows) && rows.ValueKind == JsonValueKind.Array
            ? [.. rows.EnumerateArray().Where(static r => r.ValueKind == JsonValueKind.String).Select(static r => r.GetString() ?? string.Empty)]
            : [];

    private static string DurationOf(NodeRunView run) => run.Seconds is { } seconds and >= 0 ? Labels.WfDuration(seconds) : string.Empty;

    /// <summary>How long the step ran ("&lt;1 s", "7 s", "1m 15s"); empty while it runs and for a row with no times.</summary>
    public string DurationText { get; }

    /// <summary>True on a notification step that sent: its card shows what was sent.</summary>
    public bool IsNotification { get; }

    /// <summary>The title the notification sent.</summary>
    public string SentTitle { get; }

    /// <summary>The message the notification sent; empty when it had none.</summary>
    public string SentBody { get; }

    /// <summary>True when the message line shows.</summary>
    public bool HasSentBody => SentBody.Length > 0;

    /// <summary>Where it went.</summary>
    public string SentTarget { get; }

    /// <summary>True on a failed step: Edit step shows.</summary>
    public bool CanEditStep => IsError;

    /// <summary>The Edit step button's words.</summary>
#pragma warning disable CA1822, MA0041 // a fixed word is a property because the view binds it
    public string EditStepText => Labels.WfEditStep;
#pragma warning restore CA1822, MA0041

    /// <summary>Opens the workflow with this step selected and its sheet open.</summary>
    /// <param name="cancellationToken">Cancels the reads.</param>
    /// <returns>A task that completes when the sheet is open.</returns>
    internal Task EditStep(CancellationToken cancellationToken) => _edit?.Invoke(Node, cancellationToken) ?? Task.CompletedTask;

    /// <summary>True on a step the run page offers "Re-run from here" for (#3204).</summary>
    public bool CanRerun => _rerun is not null;

    /// <summary>True while a re-run's call is on the way; the action is off then.</summary>
    public bool IsRerunning { get; internal set { Set(ref field, value); OnChanged(nameof(RerunText)); OnChanged(nameof(CanPressRerun)); } }

    /// <summary>True when the action can be pressed.</summary>
    public bool CanPressRerun => !IsRerunning;

    /// <summary>The action's words: "Re-run from here", or "Re-running…" while its call is on the way.</summary>
    public string RerunText => IsRerunning ? Labels.WfRerunBusy : Labels.WfRerunFromHere;

    /// <summary>Runs the run again from this step.</summary>
    /// <param name="cancellationToken">Cancels the call and the reads.</param>
    /// <returns>A task that completes when the answer is shown.</returns>
    internal Task Rerun(CancellationToken cancellationToken) => _rerun?.Invoke(Node, cancellationToken) ?? Task.CompletedTask;

    // The notify block's input is its interpolated title and message; the card shows them only when it sent (a failed one sent nothing).
    private static (string Title, string Body) NotificationSent(string nodeType, NodeRunView run)
    {
        if (!string.Equals(nodeType, "notify", StringComparison.Ordinal) || !string.Equals(run.Status, "succeeded", StringComparison.Ordinal) || run.Input is not { ValueKind: JsonValueKind.Object } input)
        {
            return (string.Empty, string.Empty);
        }

        return (Text(input, "title"), Text(input, "body"));
    }

    private static string Text(JsonElement input, string name) =>
        input.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() ?? string.Empty : string.Empty;

    /// <summary>The node's id (the take over call names it).</summary>
    public string Node { get; }

    /// <summary>The item's position, 0 for a node that runs once.</summary>
    public int ItemIndex { get; }

    /// <summary>As served: null, "waiting" or "taken_over".</summary>
    public string? Agent { get; internal set { Set(ref field, value); OnChanged(nameof(CanTakeOver)); OnChanged(nameof(CanHandBack)); } }

    /// <summary>True on an agent node that waits on its agent: Take over shows.</summary>
    public bool CanTakeOver => string.Equals(Agent, "waiting", StringComparison.Ordinal);

    /// <summary>True on a taken-over agent node: Hand back shows.</summary>
    public bool CanHandBack => string.Equals(Agent, "taken_over", StringComparison.Ordinal);

    /// <summary>True while a take over or hand back call is on the way; a second press does nothing.</summary>
    public bool IsBusy { get; internal set { Set(ref field, value); OnChanged(nameof(TakeOverText)); OnChanged(nameof(HandBackText)); } }

    /// <summary>The Take over button's words: "Take over", or "Taking over…" while its call is on the way.</summary>
    public string TakeOverText => IsBusy ? Labels.WfTakeOverBusy : Labels.WfTakeOver;

    /// <summary>The Hand back button's words: "Hand back", or "Handing back…" while its call is on the way.</summary>
    public string HandBackText => IsBusy ? Labels.WfHandBackBusy : Labels.WfHandBack;

    /// <summary>
    /// Take over: sends the node and item once, notes what Sindri said in the run's notice and reads the run again (a refusal shows the server's text and reads nothing).
    /// </summary>
    /// <param name="cancellationToken">Cancels the call and the read.</param>
    /// <returns>A task that completes when the answer is shown.</returns>
    internal Task TakeOver(CancellationToken cancellationToken) => _control?.Invoke(this, true, cancellationToken) ?? Task.CompletedTask;

    /// <summary>Hand back: the same, for a taken-over node.</summary>
    /// <param name="cancellationToken">Cancels the call and the read.</param>
    /// <returns>A task that completes when the answer is shown.</returns>
    internal Task HandBack(CancellationToken cancellationToken) => _control?.Invoke(this, false, cancellationToken) ?? Task.CompletedTask;

    /// <summary>"Item 2 of 3" for one item of a for_each node, "Result" for a collect's own row; empty for a node that runs once, which its group's heading names.</summary>
    public string TitleText { get; }

    /// <summary>True when the row shows its own title (an item of a for_each node, or a collect's own result).</summary>
    public bool HasTitle { get; }

    /// <summary>A code step's body as written, with real line breaks; empty for any other step.</summary>
    public string CodeText { get; }

    /// <summary>True when the step has a code body.</summary>
    public bool HasCode => CodeText.Length > 0;

    /// <summary>The chip's tone; the glyph and word carry the status too.</summary>
    public ChipTone Tone { get; }

    /// <summary>The chip's word without its glyph.</summary>
    public string ChipWord { get; }

    /// <summary>The chip's glyph.</summary>
    public string ChipGlyph { get; }

    /// <summary>The chip's StateChipView tone: ok, running, waiting, error or neutral.</summary>
    public string ChipToneWord { get; }

    /// <summary>True for a failed node (the error colour).</summary>
    public bool IsError => Tone == ChipTone.Fail;

    /// <summary>The interpolated config the block got, as indented JSON, without a code step's body; empty for none.</summary>
    public string InputText { get; }

    /// <summary>True when the node has an input.</summary>
    public bool HasInput => InputText.Length > 0 && !IsNotification;

    /// <summary>What the block produced, as indented JSON; empty for none.</summary>
    public string OutputText { get; }

    /// <summary>True when the node has an output.</summary>
    public bool HasOutput => OutputText.Length > 0;

    /// <summary>True when Sindri cut the output to fit its size limit; a cut input never sets it (#3896).</summary>
    public bool IsTruncated { get; }

    /// <summary>The note shown when it was cut.</summary>
#pragma warning disable CA1822, MA0041 // a fixed word is a property because the view binds it
    public string TruncatedText => Labels.WfTruncated;

    /// <summary>The input's heading.</summary>
    public string InputHeading => Labels.WfInputHeading;

    /// <summary>The code's heading.</summary>
    public string CodeHeading => Labels.WfCodeHeading;

    /// <summary>The output's heading.</summary>
    public string OutputHeading => Labels.WfOutputHeading;
#pragma warning restore CA1822, MA0041

    /// <summary>Why it failed: Sindri's sentence, else the error as served; empty otherwise.</summary>
    public string ErrorText { get; }

    /// <summary>True when the node failed with a reason.</summary>
    public bool HasError => ErrorText.Length > 0;

    /// <summary>The accessible name: title, status word and error.</summary>
    public string Name { get; }
}
