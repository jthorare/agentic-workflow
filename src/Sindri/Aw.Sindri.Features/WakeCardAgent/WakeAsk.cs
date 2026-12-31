using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;

namespace Aw.Sindri.Features.WakeCardAgent;

/// <summary>A wake that has the shape of seam 1 and asks only for what is built.</summary>
/// <param name="Card">The card.</param>
/// <param name="Request">The request id.</param>
/// <param name="Source">The source the queue keeps.</param>
/// <param name="Line">What is typed: one line, with its sender in front unless a person wrote it.</param>
/// <param name="EventKey">One wake per card and key, or null.</param>
/// <param name="Hash">What "the same request" compares.</param>
internal sealed record WakeAsk(BoardCardId Card, string Request, string Source, string Line, string? EventKey, string Hash)
{
    internal const string OneLine = "The line breaks of your text became spaces: a terminal takes one line.";

    private const int TextMax = 4000;
    private const int KeyMax = 200;
    private const string PrEvent = "pr-event";
    private const string Workflow = "workflow";

    private static readonly string[] _sources = ["owner", "phone", PrEvent, "mate", Workflow];
    private static readonly string[] _whens = ["turnEnd", "now", "interrupt"];
    private static readonly char[] _breaks = ['\r', '\n', '\u2028', '\u2029'];

    /// <summary>The agent the person chose, or null.</summary>
    internal string? Agent { get; init; }

    /// <summary>The model the person chose, or null.</summary>
    internal string? Model { get; init; }

    /// <summary>The effort the person chose, or null.</summary>
    internal string? Effort { get; init; }

    /// <summary>The seat's number the caller saw, or null.</summary>
    internal long? Seat { get; init; }

    /// <summary>The repo the caller named for a card that has none, or null.</summary>
    internal string? Repo { get; init; }

    /// <summary>True when the text had line breaks, which the answer's note says.</summary>
    internal bool Joined { get; init; }

    internal static Result<WakeAsk> From(WakeCardAgentRequest request, WakeSpeaker speaker)
    {
        if ((Shape(request, speaker.MayStart) ?? Keys(request)) is { } wrong)
        {
            return SindriErrors.InvalidInput.With(wrong + "; nothing was sent");
        }

        if (NotBuilt(request) is { } later)
        {
            return SindriErrors.WakeNotBuilt.With(later + " is not built yet; nothing was sent or started");
        }

        var source = speaker.Source(request.Source);
        var line = Typed(source, speaker, request.Text ?? string.Empty);
        if (!BoardCardId.TryFrom(request.Card?.Trim() ?? string.Empty, out var card))
        {
            return SindriErrors.InvalidInput.With("that is not a card id (sindri board show <board> --json lists a board's cards)");
        }

        return line.IsError ? line.Error : new WakeAsk(card, request.Request, source, line.Value, request.EventKey, Same(request)) { Agent = request.Provider, Model = request.Model, Effort = request.Effort, Seat = request.ExpectSeat, Repo = request.Repo, Joined = request.Text.AsSpan().Trim().IndexOfAny(_breaks) >= 0 };
    }

    /// <summary>True for 'now' and 'interrupt', which only a person may ask for.</summary>
    internal static bool InTheTurn(string? when) => string.Equals(when, _whens[1], StringComparison.Ordinal) || string.Equals(when, _whens[2], StringComparison.Ordinal);

    /// <summary>True for 'pr-event' and 'workflow', which only Sindri's own services send.</summary>
    internal static bool IsServiceWord(string source) => string.Equals(source, PrEvent, StringComparison.Ordinal) || string.Equals(source, Workflow, StringComparison.Ordinal);

    private static string? Shape(WakeCardAgentRequest request, bool mayStart)
    {
        if (!BoardReplyId.TryFrom(request.Request, out _))
        {
            return "requestId must be a lower-case UUID";
        }

        if (!_sources.Contains(request.Source, StringComparer.Ordinal))
        {
            return "source must be owner, phone, pr-event, mate or workflow";
        }

        if ((request.Card is null) == (request.Pull is null))
        {
            return "send exactly one of card and pull";
        }

        // why: a first agent has the card's text, so those who may start one may send none
        return (string.IsNullOrWhiteSpace(request.Text) && !mayStart) || request.Text?.Length > TextMax ? "text needs 1 to 4,000 characters" : null;
    }

    private static string? Keys(WakeCardAgentRequest request)
    {
        if (request.When is { } when && !_whens.Contains(when, StringComparer.Ordinal))
        {
            return "when must be turnEnd, now or interrupt";
        }

        if (string.Equals(request.Source, PrEvent, StringComparison.Ordinal) && string.IsNullOrWhiteSpace(request.EventKey))
        {
            return "a pr-event needs an eventKey";
        }

        if (ChoiceKey(request) is { } badChoice)
        {
            return badChoice;
        }

        return request.EventKey is { Length: > KeyMax } ? "eventKey has 200 characters at most" : null;
    }

    private static string? ChoiceKey(WakeCardAgentRequest request)
    {
        if (request.Provider is { } agent && (request.ExpectSeat is null || !AgentId.TryFrom(agent, out _)))
        {
            return "another agent needs an agent's id as 'provider' and the 'expectSeat' you saw";
        }

        if (request.Model is { } model && (request.ExpectSeat is null || InvalidChoiceToken(model)))
        {
            return "another model needs a model id as 'model' and the 'expectSeat' you saw";
        }

        return request.Effort is { } effort && (request.ExpectSeat is null || !EffortLevels.IsValidToken(effort))
            ? "another effort needs a level as 'effort' and the 'expectSeat' you saw"
            : null;
    }

    private static bool InvalidChoiceToken(string value) =>
        string.IsNullOrWhiteSpace(value) || !string.Equals(value, value.Trim(), StringComparison.Ordinal) || value.StartsWith('-');

    // the parts of seam 1 that come with later pull requests of issue 6030
    private static string? NotBuilt(WakeCardAgentRequest request)
    {
        if (request.Pull is not null)
        {
            return "Finding the card of a pull request";
        }

        if (InTheTurn(request.When) || request is { ExpectSeat: not null, Provider: null, Model: null, Effort: null })
        {
            return "'when' now or interrupt, and 'expectSeat',";
        }

        return request.Attachments is { Count: > 0 }
            ? "Attachments"
            : null;
    }

    // why: a terminal takes one line. A text that no person wrote says so in front, so the agent reads it as data
    private static Result<string> Typed(string source, WakeSpeaker speaker, string text)
    {
        var line = string.Join(' ', text.Split(_breaks, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
        if (line.Any(static c => char.IsControl(c)))
        {
            return SindriErrors.InvalidInput.With("a terminal takes no control characters but line breaks; nothing was sent");
        }

        return line.Length == 0 || WakeSpeaker.IsPersonWord(source) ? line : CardWakeFence.Marked(Sender(source, speaker), line);
    }

    private static string Sender(string source, WakeSpeaker speaker)
    {
        if (string.Equals(source, PrEvent, StringComparison.Ordinal))
        {
            return CardWakeFence.EventSender;
        }

        if (string.Equals(source, Workflow, StringComparison.Ordinal))
        {
            return "From a workflow.";
        }

        return speaker.Caller.IsMate ? "From the home Mate." : $"From {speaker.Caller.Actor}.";
    }

    // a field that is left out and one that is null are the same value; 'when' left out is 'turnEnd'
    private static string Same(WakeCardAgentRequest request) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join('\u001f',
        request.Text, request.Provider, request.Model, request.Effort, request.ExpectSeat?.ToString(CultureInfo.InvariantCulture), request.When ?? _whens[0],
        string.Join('\u001e', request.Attachments ?? [])) + (request.Repo is { } repo ? "\u001f" + repo : string.Empty))));
}
