using System.Globalization;
using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Doctor;
using Aw.Sindri.Core.Messages;
using Aw.Sindri.Features.GetConversationMessages;
using Aw.Sindri.Features.GetMessagesStatus;
using Aw.Sindri.Features.GetMessageThread;
using Aw.Sindri.Features.ListConversations;
using Aw.Sindri.Features.ListMessageRows;
using Aw.Sindri.Features.MessagesDoctor;
using Aw.Sindri.Features.RunDoctor;
using Aw.Sindri.Features.SearchMessages;

namespace Aw.Sindri.Host.Commands;

/// <summary>
/// 'sindri messages status|doctor|list|conversations|thread|show|search' (messages spec §8.4, M1f): the Release 1 reads. Each calls its GET route under
/// /sindri/messages and never starts the control plane; 'doctor' runs the messages:* rows in process, so it works when Sindri is down. '--json' prints the
/// route's body. A session reads ids and counts only (the routes drop the text, and the text renderers print none for a session), and 'show' and 'search'
/// are the owner's (SND-AUTH-002). Slack text and names reach the terminal through <see cref="Mrkdwn.ToDisplay"/>, so no control or bidi character prints.
/// Exit 0 ok, 1 attention (Sindri not running, a refusal the owner can fix), 2 usage or a tool error; 'doctor' exits like 'sindri doctor' (0 ok, 1 warn, 2 fail).
/// </summary>
/// <param name="client">The API client.</param>
/// <param name="output">Where the verbs write.</param>
/// <param name="doctor">Runs the messages:* doctor rows in this process.</param>
internal sealed class MessagesVerbs(ControlPlaneClient client, Output output, Func<CancellationToken, ValueTask<IReadOnlyList<DoctorCheck>>> doctor)
{
    internal const string StatusUsage = "messages status [--json]";
    internal const string DoctorUsage = "messages doctor [--json]";
    internal const string ListUsage = "messages list <needs-reply|unread|later|drafts> [--max N] [--json]";
    internal const string ConversationsUsage = "messages conversations [--json]";
    internal const string ThreadUsage = "messages thread <conversation> <ts> [--json]";
    internal const string ShowUsage = "messages show <conversation> [--thread TS] [--before TS] [--json]";
    internal const string SearchUsage = "messages search <words> [--scope local] [--json]";

    private static readonly string[] _lists = ["needs-reply", "unread", "later", "drafts"];

    /// <summary>The messages:* rows of the doctor registrations in <paramref name="services"/>, run in this process.</summary>
    /// <param name="services">The CLI's scope.</param>
    /// <returns>The runner.</returns>
    internal static Func<CancellationToken, ValueTask<IReadOnlyList<DoctorCheck>>> DoctorOf(IServiceProvider services) =>
        ct => services.GetServices<IDoctorChecks>().OfType<MessagesDoctorChecks>().Single().Run(ct);

    internal async Task<int> Run(string[] args, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(args);
        return args switch
        {
            ["status", .. var rest] => await Status(rest, ct).ConfigureAwait(false),
            ["doctor", .. var rest] => await Doctor(rest, ct).ConfigureAwait(false),
            ["list", .. var rest] => await ListRows(rest, ct).ConfigureAwait(false),
            ["conversations", .. var rest] => await Conversations(rest, ct).ConfigureAwait(false),
            ["thread", .. var rest] => await ThreadRead(rest, ct).ConfigureAwait(false),
            ["show", .. var rest] => await Show(rest, ct).ConfigureAwait(false),
            ["search", .. var rest] => await Search(rest, ct).ConfigureAwait(false),
            _ => await Refuse(UsageError($"'{string.Join(' ', args)}' is not a messages verb", "messages status|doctor|list|conversations|thread|show|search")).ConfigureAwait(false),
        };
    }

    private async Task<int> Status(string[] rest, CancellationToken ct)
    {
        var parsed = MessagesArguments.Parse(rest, [], words: 0, StatusUsage);
        return parsed.IsError
            ? await Refuse(parsed.Error).ConfigureAwait(false)
            : await Read<GetMessagesStatusResponse>("/sindri/messages/status", parsed.Value.Json, (status, _) => MessagesText.Status(status), ct).ConfigureAwait(false);
    }

    private async Task<int> Doctor(string[] rest, CancellationToken ct)
    {
        var parsed = MessagesArguments.Parse(rest, [], words: 0, DoctorUsage);
        if (parsed.IsError)
        {
            return await Refuse(parsed.Error).ConfigureAwait(false);
        }

        var checks = await doctor(ct).ConfigureAwait(false);
        var code = checks.Any(c => c.State == CheckState.Fail) ? 2 : checks.Any(c => c.State == CheckState.Warn) ? 1 : 0;
        return parsed.Value.Json
            ? await output.Json(new RunDoctorResponse(checks, code), code).ConfigureAwait(false)
            : await output.Text(string.Concat(checks.Select(Verbs.Line)), code).ConfigureAwait(false);
    }

    private async Task<int> ListRows(string[] rest, CancellationToken ct)
    {
        var parsed = MessagesArguments.Parse(rest, ["--max"], words: 1, ListUsage);
        if (parsed.IsError)
        {
            return await Refuse(parsed.Error).ConfigureAwait(false);
        }

        var list = parsed.Value.Words[0];
        if (!_lists.Contains(list, StringComparer.Ordinal))
        {
            return await Refuse(UsageError($"'{list}' is not a list", ListUsage)).ConfigureAwait(false);
        }

        var max = parsed.Value.Value("--max");
        if (max is not null && !(int.TryParse(max, NumberStyles.None, CultureInfo.InvariantCulture, out var n) && n > 0))
        {
            return await Refuse(UsageError("'--max' is a whole number from 1", ListUsage)).ConfigureAwait(false);
        }

        var route = $"/sindri/messages/lists/{list}" + (max is null ? string.Empty : "?limit=" + max);
        return await Read<ListMessageRowsResponse>(route, parsed.Value.Json, MessagesText.List, ct).ConfigureAwait(false);
    }

    private async Task<int> Conversations(string[] rest, CancellationToken ct)
    {
        var parsed = MessagesArguments.Parse(rest, [], words: 0, ConversationsUsage);
        return parsed.IsError
            ? await Refuse(parsed.Error).ConfigureAwait(false)
            : await Read<ListConversationsResponse>("/sindri/messages/conversations", parsed.Value.Json, MessagesText.Conversations, ct).ConfigureAwait(false);
    }

    private async Task<int> ThreadRead(string[] rest, CancellationToken ct)
    {
        var parsed = MessagesArguments.Parse(rest, [], words: 2, ThreadUsage);
        if (parsed.IsError)
        {
            return await Refuse(parsed.Error).ConfigureAwait(false);
        }

        var (conversation, ts) = (parsed.Value.Words[0], parsed.Value.Words[1]);
        return MessageTs.TryParse(ts, out _)
            ? await Read<GetMessageThreadResponse>(ThreadRoute(conversation, ts), parsed.Value.Json, (t, text) => MessagesText.Thread(conversation, t, text), ct).ConfigureAwait(false)
            : await Refuse(UsageError($"'{ts}' is not a Slack ts (seconds, a dot and six digits)", ThreadUsage)).ConfigureAwait(false);
    }

    private async Task<int> Show(string[] rest, CancellationToken ct)
    {
        var parsed = MessagesArguments.Parse(rest, ["--thread", "--before"], words: 1, ShowUsage);
        if (parsed.IsError)
        {
            return await Refuse(parsed.Error).ConfigureAwait(false);
        }

        var shown = MessagesArguments.Show(parsed.Value, ShowUsage);
        if (shown.IsError)
        {
            return await Refuse(shown.Error).ConfigureAwait(false);
        }

        if (await OwnerOnly("show", ct).ConfigureAwait(false) is { } refused)
        {
            return refused;
        }

        var (conversation, thread, before) = shown.Value;
        return thread is not null
            ? await Read<GetMessageThreadResponse>(ThreadRoute(conversation, thread), parsed.Value.Json, (t, text) => MessagesText.Thread(conversation, t, text), ct).ConfigureAwait(false)
            : await Read<GetConversationMessagesResponse>(WindowRoute(conversation, before), parsed.Value.Json, MessagesText.Window, ct).ConfigureAwait(false);
    }

    private async Task<int> Search(string[] rest, CancellationToken ct)
    {
        var parsed = MessagesArguments.Parse(rest, ["--scope"], words: -1, SearchUsage);
        if (parsed.IsError)
        {
            return await Refuse(parsed.Error).ConfigureAwait(false);
        }

        if (await OwnerOnly("search", ct).ConfigureAwait(false) is { } refused)
        {
            return refused;
        }

        var words = string.Join(' ', parsed.Value.Words);
        var scope = parsed.Value.Value("--scope");
        var route = "/sindri/messages/search?q=" + Uri.EscapeDataString(words) + (scope is null ? string.Empty : "&scope=" + Uri.EscapeDataString(scope));
        return await Read<SearchMessagesResponse>(route, parsed.Value.Json, (hits, text) => MessagesText.Search(words, hits, text), ct).ConfigureAwait(false);
    }

    // One GET: the body as received for --json, else the text, with the message text only for the owner.
    private async Task<int> Read<T>(string route, bool json, Func<T, bool, string> render, CancellationToken ct)
    {
        var answer = await client.Get<T>(route, ct).ConfigureAwait(false);
        if (answer.IsError)
        {
            return await Refuse(answer.Error).ConfigureAwait(false);
        }

        if (json)
        {
            return await output.Raw(answer.Value.Body, 0).ConfigureAwait(false);
        }

        var owner = await client.ResolveSessionReason(ct).ConfigureAwait(false) is null;
        return await output.Text(render(answer.Value.Value, owner), 0).ConfigureAwait(false);
    }

    // 'show' and 'search' print message text, so a session is refused before any call (spec §8.4, §11); the per-thread grant is M1p.
    private async Task<int?> OwnerOnly(string verb, CancellationToken ct)
    {
        if (await client.ResolveSessionReason(ct).ConfigureAwait(false) is not { } reason)
        {
            return null;
        }

        return await Refuse(SindriErrors.AuthRefused.With($"'messages {verb}' prints message text, which is the owner's, and this is {reason}; a session reads ids and counts with 'messages list', 'conversations' and 'thread'")).ConfigureAwait(false);
    }

    // exit 1 for 'not running' and a refusal the owner can fix (SND-AUTH-002), 2 for usage and every other error
    private async Task<int> Refuse(Error error)
    {
        var code = await output.Error(error).ConfigureAwait(false);
        return string.Equals(error.Code, SindriErrors.AuthRefused.Code, StringComparison.Ordinal) ? 1 : code;
    }

    private static Error UsageError(string reason, string usage) => SindriErrors.InvalidInput.With($"{reason} (usage: sindri {usage})");

    private static string ThreadRoute(string conversation, string ts) => $"/sindri/messages/threads/{Uri.EscapeDataString(conversation)}/{ts}";

    private static string WindowRoute(string conversation, string? before) =>
        $"/sindri/messages/conversations/{Uri.EscapeDataString(conversation)}/messages" + (before is null ? string.Empty : "?before=" + before);
}
