using System.Text;
using System.Text.Json;
using Aw.Context.Core.Linear;
using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Features.LinearIssues;
using Aw.Sindri.Host.Endpoints;

namespace Aw.Sindri.Host.Commands;

/// <summary>
/// 'sindri linear show|comment|edit' (Linear hub spec §3, boards spec D5): clients of the Linear issue routes. 'show &lt;key&gt;' reads one stored issue, its Linear text fenced (fence=1) whenever stdout isn't a terminal unless --no-fence
/// says the pipe is the owner's own; 'comment &lt;key&gt; &lt;text&gt;' posts a comment with a fresh client id (so a retry by hand
/// never doubles it); 'edit &lt;key&gt; [--title T] [--description D]' sends only the fields given, with the values it just read as the opened ones, so a field that changed on Linear since is a conflict and not an overwrite: the route's
/// 409 SND-LINEAR-409 (a session reads those values fenced and sends them back so; the route compares the text inside), which ends the verb with exit 1 and the code on stderr (nothing on stdout, also under --json). A comment or an edit that is in Linear and has a warning (Sindri's store or its event record failed) is exit 0 with
/// 'don't send it again' on stderr.
/// The caller checks are the routes' (a session that Linear writes aren't open to gets the route's refusal). 'sindri project edit' is a different verb and stays as it was.
/// </summary>
/// <param name="client">The API client.</param>
/// <param name="output">Where the verbs write.</param>
/// <param name="ensureRunning">Starts the control plane (true: this verb may launch it) or names why not; null: never start it.</param>
/// <param name="stdoutIsTerminal">Whether stdout is a terminal; the default asks the console. When it is not, 'show' is fenced unless --no-fence.</param>
internal sealed class LinearVerbs(ControlPlaneClient client, Output output, Func<bool, CancellationToken, Task<Error?>>? ensureRunning = null, Func<bool>? stdoutIsTerminal = null)
{
    /// <summary>The code of the change route's 409: a field changed on Linear since it was read.</summary>
    internal const string ConflictCode = "SND-LINEAR-409";

    private const string Usage = "linear show <key> [--json] [--fence | --no-fence] | linear comment <key> <text> [--json] | linear reply <key> <comment-id> <text> [--json] | linear edit <key> [--title <text>] [--description <text>] [--over <code>] [--json]   (add --no-start to any)";

    internal async Task<int> Run(string[] args, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(args);
        var parsed = Parse(args);
        if (parsed.IsError)
        {
            return await output.Error(parsed.Error).ConfigureAwait(false);
        }

        var command = parsed.Value;
        var down = ensureRunning is null ? null : await ensureRunning(!command.NoStart, ct).ConfigureAwait(false);
        if (down is not null)
        {
            return await output.Error(down).ConfigureAwait(false);
        }

        return command.Verb switch
        {
            "show" => await Show(command, ct).ConfigureAwait(false),
            "comment" or "reply" => await Comment(command, ct).ConfigureAwait(false),
            _ => await Edit(command, ct).ConfigureAwait(false),
        };
    }

    private static string Route(string key) => "/sindri/linear/issues/" + Uri.EscapeDataString(key);

    private async Task<int> Show(Parsed command, CancellationToken ct)
    {
        var fenced = command.Fence ?? !(stdoutIsTerminal?.Invoke() ?? !Console.IsOutputRedirected);
        var answer = await client.GetView<GetLinearIssueResponse>(Route(command.Key) + (fenced ? "?fence=1" : string.Empty), ct).ConfigureAwait(false);
        if (answer.IsError)
        {
            return await output.Error(answer.Error).ConfigureAwait(false);
        }

        var issue = answer.Value.Value;
        return command.Json ? await output.Raw(answer.Value.Body, 0).ConfigureAwait(false) : await output.Text(Sheet(issue) + "\n", 0).ConfigureAwait(false);
    }

    private async Task<int> Comment(Parsed command, CancellationToken ct)
    {
        var sent = await client.Post<CommentLinearIssueBody, CommentLinearIssueResponse>(Route(command.Key) + "/comments", new CommentLinearIssueBody(Guid.NewGuid().ToString(), command.Text, command.Parent), ct).ConfigureAwait(false);
        if (sent.IsError)
        {
            return await output.Error(sent.Error).ConfigureAwait(false);
        }

        await Warned(output, sent.Value.Value.Warning).ConfigureAwait(false);
        return command.Json ? await output.Raw(sent.Value.Body, 0).ConfigureAwait(false) : await output.Text($"{(command.Parent is null ? "commented on" : "replied on")} {command.Key} ({sent.Value.Value.Comment.Id})\n", 0).ConfigureAwait(false);
    }

    private async Task<int> Edit(Parsed command, CancellationToken ct)
    {
        var read = await client.GetView<GetLinearIssueResponse>(Route(command.Key), ct).ConfigureAwait(false);
        if (read.IsError)
        {
            return await output.Error(read.Error).ConfigureAwait(false);
        }

        var (opened, set) = Values(command, read.Value.Value);
        var hidden = LinearEditConflict.Hidden(read.Value.Value, opened);

        // why: with --over nothing may be written before Linear's text is checked against the code, so the first send is one Linear can't match
        var probe = opened.Keys.ToDictionary(static k => k, static _ => Text(LinearEditConflict.Unmatchable), StringComparer.Ordinal);
        var sent = await Send(command.Key, command.Over is null ? opened : probe, set, ct).ConfigureAwait(false);
        if (command.Over is { } over && sent.IsError && LinearEditConflict.Concerns(sent.Error))
        {
            sent = LinearEditConflict.Confirmed(sent.Error, over, hidden) is { } confirmed
                ? await Send(command.Key, confirmed, set, ct).ConfigureAwait(false)
                : LinearEditConflict.Unconfirmed(command.Key, sent.Error);
        }

        if (sent.IsError)
        {
            return await Conflicted(command.Key, sent.Error, (probe, set), hidden, ct).ConfigureAwait(false);
        }

        await Warned(output, sent.Value.Value.Warning).ConfigureAwait(false);
        return command.Json ? await output.Raw(sent.Value.Body, 0).ConfigureAwait(false) : await output.Text($"edited {command.Key}\n", 0).ConfigureAwait(false);
    }

    // the refusal, then for a title or a description Linear's text as it is now and the way on
    private async Task<int> Conflicted(string key, Error refusal, (Dictionary<string, JsonElement> Probe, Dictionary<string, JsonElement> Set) edit, bool hidden, CancellationToken ct)
    {
        var exit = await Refused(output, refusal).ConfigureAwait(false);
        if (LinearEditConflict.Concerns(refusal))
        {
            var now = await Send(key, edit.Probe, edit.Set, ct).ConfigureAwait(false);
            if (now.IsError && LinearEditConflict.Help(now.Error, hidden) is { } help)
            {
                await output.Notice(help).ConfigureAwait(false);
            }
        }

        return exit;
    }

    // the values just read as the opened ones, and the given ones as the new
    private static (Dictionary<string, JsonElement> Opened, Dictionary<string, JsonElement> Set) Values(Parsed command, GetLinearIssueResponse read)
    {
        var opened = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
        var set = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
        if (command.Title is not null)
        {
            opened["title"] = Text(read.Title);
            set["title"] = Text(command.Title);
        }

        if (command.Description is not null)
        {
            opened["description"] = Text(read.Description);
            set["description"] = Text(command.Description);
        }

        return (opened, set);
    }

    // The route answers 200 with the applied change (LinearChangeApplied, never the service's LinearChangeResult) and a conflict as the problem 409 SND-LINEAR-409.
    private Task<Result<ApiAnswer<LinearChangeApplied>>> Send(string key, Dictionary<string, JsonElement> opened, Dictionary<string, JsonElement> set, CancellationToken ct) =>
        client.Post<ChangeLinearIssueBody, LinearChangeApplied>(Route(key) + "/change", new ChangeLinearIssueBody(opened, set), ct);

    /// <summary>Says on stderr that a write is in Linear although Sindri kept no copy (SND-LINEAR-013) or no event (any other code) of it, so nobody sends it again. Prints nothing without a warning.</summary>
    /// <param name="output">Where the verbs write.</param>
    /// <param name="warning">The answer's warning code, or null.</param>
    internal static async Task Warned(Output output, string? warning)
    {
        if (warning is not null)
        {
            var missed = string.Equals(warning, LinearHubErrors.NotStored.Code, StringComparison.Ordinal) ? "store" : "record";
            await output.Notice($"warning {warning}: Linear has it, but Sindri didn't {missed} it; don't send it again").ConfigureAwait(false);
        }
    }

    /// <summary>Prints the refusal of an edit of an issue or a project. A conflict is attention (exit 1): nothing was sent and the edit can be made again. Its fix names the app's sheet, so only the sentence before it is printed. Every other refusal keeps its exit code.</summary>
    internal static async Task<int> Refused(Output output, Error error)
    {
        if (!string.Equals(error.Code, ConflictCode, StringComparison.Ordinal))
        {
            return await output.Error(error).ConfigureAwait(false);
        }

        var fix = error.Message.IndexOf(" (fix:", StringComparison.Ordinal);
        _ = await output.Error(error with { Message = fix < 0 ? error.Message : error.Message[..fix] }).ConfigureAwait(false);
        return 1;
    }

    private static JsonElement Text(string value)
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            writer.WriteStringValue(value);
        }

        using var document = JsonDocument.Parse(stream.ToArray());
        return document.RootElement.Clone();
    }

    private static string Sheet(GetLinearIssueResponse issue)
    {
        var text = new StringBuilder();
        _ = text.AppendLine($"{issue.Key}  {issue.Title}").AppendLine($"state {issue.State.Name}  assignee {issue.Assignee?.Name ?? "nobody"}  project {issue.Project?.Name ?? "none"}");
        if (issue.Description.Length > 0)
        {
            _ = text.AppendLine().AppendLine(issue.Description);
        }

        foreach (var comment in issue.Comments.Take(5))
        {
            _ = text.AppendLine().AppendLine($"{comment.Author.Name} ({comment.Id}): {comment.Body}");
        }

        return text.ToString().TrimEnd();
    }

    private static readonly HashSet<string> _switches = new(["--json", "--no-start", "--fence", "--no-fence"], StringComparer.Ordinal);
    private static readonly HashSet<string> _valued = new(["--title", "--description", "--over"], StringComparer.Ordinal);

    private static Result<Parsed> Parse(string[] args)
    {
        var verb = args.Length > 0 ? args[0] : string.Empty;
        var split = Split([.. args.Skip(1)]);
        if (split is not { } parts)
        {
            return Bad();
        }

        var (words, flags) = parts;
        var title = flags.GetValueOrDefault("--title");
        var description = flags.GetValueOrDefault("--description");
        return Shaped(verb, words, (title, description)) && FlagsFit(verb, flags)
            ? new Parsed(verb, words[0], words.Count > 2 ? words[2] : words.Count > 1 ? words[1] : string.Empty, verb == "reply" ? words[1] : null, title, description, flags.ContainsKey("--json"), flags.ContainsKey("--no-start"), Fence(flags), flags.GetValueOrDefault("--over"))
            : Bad();
    }

    // --fence and --no-fence are 'show's only (a write's text is fenced by the route), and never both; --over is 'edit's only
    private static bool FlagsFit(string verb, Dictionary<string, string?> flags)
    {
        var asked = flags.ContainsKey("--fence");
        var refused = flags.ContainsKey("--no-fence");
        return !(asked && refused) && (verb == "show" || !(asked || refused)) && (verb == "edit" || !flags.ContainsKey("--over"));
    }

    // what the flags say about the fence; null leaves it to whether stdout is a terminal
    private static bool? Fence(Dictionary<string, string?> flags)
    {
        if (flags.ContainsKey("--fence"))
        {
            return true;
        }

        return flags.ContainsKey("--no-fence") ? false : null;
    }

    private static bool Shaped(string verb, List<string> words, (string? Title, string? Description) edit) => verb switch
    {
        "show" => words.Count == 1,
        "comment" => words.Count == 2 && !string.IsNullOrWhiteSpace(words[1]),
        "reply" => words.Count == 3 && !string.IsNullOrWhiteSpace(words[2]),
        "edit" => words.Count == 1 && (edit.Title is not null || edit.Description is not null),
        _ => false,
    };

    // the words in order, and each flag with its value (null for a switch); null when a flag is unknown or lacks its value
    private static (List<string> Words, Dictionary<string, string?> Flags)? Split(string[] args)
    {
        var words = new List<string>();
        var flags = new Dictionary<string, string?>(StringComparer.Ordinal);
        for (var i = 0; i < args.Length; i++)
        {
            if (!args[i].StartsWith("--", StringComparison.Ordinal))
            {
                words.Add(args[i]);
            }
            else if (_switches.Contains(args[i]))
            {
                flags[args[i]] = null;
            }
            else if (_valued.Contains(args[i]) && i + 1 < args.Length)
            {
                flags[args[i]] = args[++i];
            }
            else
            {
                return null;
            }
        }

        return (words, flags);
    }

    private static Error Bad() => SindriErrors.InvalidInput.With("usage: sindri " + Usage);

    private sealed record Parsed(string Verb, string Key, string Text, string? Parent, string? Title, string? Description, bool Json, bool NoStart, bool? Fence, string? Over);
}
