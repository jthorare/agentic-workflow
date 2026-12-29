using System.Globalization;
using Aw.Kernel;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.NeedsYou;
using Aw.Sindri.Core.OpenTargets;
using Aw.Sindri.Core.Sessions;
using Aw.Sindri.Core.Text;
using Aw.Sindri.Core.WaitingNotices;

namespace Aw.Sindri.Features.GetNeedsYou;

/// <summary>The row of a card whose agent waits for an answer (issue 6878).</summary>
internal static class AgentAsksRows
{
    private const int TitleMax = 120;
    private const int ReasonMax = 300;
    private const string QuestionTool = "AskUserQuestion";

    /// <summary>The row of one card.</summary>
    /// <param name="asks">The card's asking sessions, the longest waiting first; at least one.</param>
    /// <param name="scrubber">Scrubs the text.</param>
    /// <returns>The row.</returns>
    public static Result<NeedsYouRow> Of(IReadOnlyList<AskingCard> asks, ITextScrubber scrubber)
    {
        var first = asks[0];
        var card = first.Card;
        var cli = CliForm.Parse("sindri board card agent <card>").Bind(form => form.Fill("card", card.Card));
        if (cli.IsError)
        {
            return cli.Error;
        }

        return new NeedsYouRow(
            NeedsYouRowIds.AgentAsks(card.Card),
            NeedsYouKind.AgentAsks,
            SafeText.Clean(scrubber, "agent · " + What(first), TitleMax),   // why: Home shows the label and not the reason, and the issue asks for both there
            new NeedsYouSubject(SubjectKind.Card, SubjectId.From(card.Card.Value)),
            Item: null,
            SafeText.Clean(scrubber, card.Title, TitleMax),
            SafeText.Clean(scrubber, "The agent " + What(first) + "." + Others(asks.Count - 1), ReasonMax),
            first.Repo,
            Urgency.Colour,
            first.Since,
            RecordedOnly: false,
            Notice: null,
            AnswerKind: null,
            PrimaryAction: null,
            [],
            cli.Value.Text,
            new NeedsYouOpen(NeedsYouRoutes.Card(card.BoardId, card.Card), "Answer in its terminal", Session: first.Session));   // why: the same agent the words are about
    }

    /// <summary>
    /// Whether a row is the line that a step "has waited for one tool call" (issue 6245) of an agent that asks now: the card's row says the same wait, and says what to do.
    /// </summary>
    /// <param name="line">The row's id.</param>
    /// <param name="asking">The launches of the asking agents that have a card row.</param>
    /// <returns>True when the card's row stands for it.</returns>
    public static bool SaysTheSame(NeedsYouRowId line, IReadOnlyList<LaunchId> asking)
    {
        if (asking.Count == 0 || line.Value.Split(':') is not ["workflow-waiting", var workflow, var occurrence, var node, .. var rest]
            || !WorkflowRunId.TryParse(workflow + ":" + occurrence, provider: null, out var run) || !NodeId.TryParse(node, provider: null, out var step))
        {
            return false;
        }

        var item = rest is [var text] && int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var at) ? at : 0;
        var address = NodeRunAddress.Of(run, step, item);
        return asking.Contains(address.Launch()) || asking.Contains(address.PivotLaunch());
    }

    private static string What(AskingCard asks) => asks switch
    {
        { Reason: AskingReason.Input } or { Tool: QuestionTool } => "asked you a question",
        { Reason: AskingReason.Auth } => "needs a login",
        { Tool: { } tool } => $"waits for your approval to use {tool}",
        _ => "waits for your approval",
    };

    private static string Others(int more) => more switch
    {
        0 => string.Empty,
        1 => " 1 more agent on this card waits too.",
        _ => string.Create(CultureInfo.InvariantCulture, $" {more} more agents on this card wait too."),
    };
}
