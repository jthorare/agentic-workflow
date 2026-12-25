using System.Text.Json;
using Aw.Kernel;
using Aw.Sindri.Features.LinearIssues;
using Aw.Sindri.Host.Endpoints;

namespace Aw.Sindri.Host.Commands;

/// <summary>
/// 'sindri linear project create|edit|update' (boards spec D5, #4980): a person's and an agent session's writes on Linear projects, clients of the /sindri/linear/projects routes. 'create' and 'update' send a fresh client id unless --client-id names the one an
/// earlier run printed: every error that may hide a write that was made ends with 'retry with --client-id &lt;id&gt;', so a retry never doubles it. 'edit' first reads the project live from Linear (GET /sindri/linear/projects/{project}, #5489) and
/// sends only the fields given, each with Linear's value from that read as the opened one, so a field somebody changed in Linear between that read and the route's own is the route's 409 SND-LINEAR-409 (exit 1, nothing sent). An agent session's live read has hashes in place of the name and the description, and they are what it sends back.
/// 'sindri project edit' is a different verb: it changes what Sindri itself keeps about a project.
/// </summary>
/// <param name="client">The API client.</param>
/// <param name="output">Where the verbs write.</param>
/// <param name="ensureRunning">Starts the control plane (true: this verb may launch it) or names why not; null: never start it.</param>
internal sealed class LinearProjectVerbs(ControlPlaneClient client, Output output, Func<bool, CancellationToken, Task<Error?>>? ensureRunning = null)
{
    private const string Route = "/sindri/linear/projects";

    /// <summary>Runs one verb.</summary>
    /// <param name="args">The arguments after 'linear project'.</param>
    /// <param name="ct">Cancels the call.</param>
    /// <returns>0 done, 1 not running or a conflict, 2 refused or any other error.</returns>
    internal async Task<int> Run(string[] args, CancellationToken ct)
    {
        var parsed = LinearProjectArguments.Parse(args);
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
            "create" => await Create(command, ct).ConfigureAwait(false),
            "edit" => await Edit(command, ct).ConfigureAwait(false),
            _ => await Update(command, ct).ConfigureAwait(false),
        };
    }

    private async Task<int> Create(LinearProjectArguments.Parsed command, CancellationToken ct)
    {
        var clientId = command.ClientId();
        var body = new CreateLinearProjectRequest(
            clientId, command.Words[0], command.Values["--team"], command.One("--description"), command.One("--lead"), command.Day("--start"), command.Day("--target"));
        var sent = await Named(clientId, client.Post<CreateLinearProjectRequest, CreateLinearProjectResponse>(Route, body, ct)).ConfigureAwait(false);
        return sent.IsError
            ? await Unsure(sent.Error, clientId).ConfigureAwait(false)
            : await Answer(sent.Value, command.Json, sent.Value.Value.Warning, static a => $"created {a.Project.Project}{(a.Project.Url is { } url ? "  " + url : string.Empty)}").ConfigureAwait(false);
    }

    private async Task<int> Edit(LinearProjectArguments.Parsed command, CancellationToken ct)
    {
        // why: the opened values are Linear's own, read now. Sindri's stored copy is one projects feed tick old, has no start date, and has nothing of a project that isn't on the Projects page (#5489)
        var live = await client.Get<LinearProjectWriteView>(Of(command), ct).ConfigureAwait(false);
        if (live.IsError)
        {
            return await output.Error(live.Error).ConfigureAwait(false);
        }

        var set = Set(command);
        var sent = await client.Post<ChangeLinearProjectBody, LinearProjectChangeApplied>(Of(command) + "/change", LinearProjectOpened.Body(live.Value.Value, set), ct).ConfigureAwait(false);
        return sent.IsError
            ? await Refused(sent.Error).ConfigureAwait(false)
            : await Answer(sent.Value, command.Json, sent.Value.Value.Warning, static a => (a.AlreadyApplied ? "nothing to change on " : "edited ") + a.Project.Project).ConfigureAwait(false);
    }

    private async Task<int> Update(LinearProjectArguments.Parsed command, CancellationToken ct)
    {
        var clientId = command.ClientId();
        var body = new PostLinearProjectUpdateBody(clientId, command.Health ?? string.Empty, command.Words[1]);
        var sent = await Named(clientId, client.Post<PostLinearProjectUpdateBody, PostLinearProjectUpdateResponse>(Of(command) + "/updates", body, ct)).ConfigureAwait(false);
        return sent.IsError
            ? await Unsure(sent.Error, clientId).ConfigureAwait(false)
            : await Answer(sent.Value, command.Json, sent.Value.Value.Warning, static a => $"posted an update on {a.Project} ({a.Update.Id})").ConfigureAwait(false);
    }

    private async Task<int> Refused(Error error)
    {
        var code = await LinearVerbs.Refused(output, error).ConfigureAwait(false);
        foreach (var line in LinearProjectConflict.Lines(error))
        {
            await output.Notice(line).ConfigureAwait(false);
        }

        return code;
    }

    // why: a caller that gives up (Ctrl-C) can't know whether Linear has the write, so the id to retry with is printed on the way out
    private async Task<T> Named<T>(string clientId, Task<T> sending)
    {
        try
        {
            return await sending.ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            await output.Notice("retry with --client-id " + clientId).ConfigureAwait(false);
            throw;
        }
    }

    private static string Of(LinearProjectArguments.Parsed command) => Route + "/" + Uri.EscapeDataString(command.Project);

    private static Dictionary<string, JsonElement> Set(LinearProjectArguments.Parsed command)
    {
        var set = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
        foreach (var (flag, field) in new[] { ("name", "name"), ("description", "description"), ("lead", "lead"), ("start", "startDate"), ("target", "targetDate") })
        {
            if (command.One("--" + flag) is { } value)
            {
                set[field] = LinearChangeFields.Json(value);
            }
            else if (command.Switches.Contains("--clear-" + flag))
            {
                set[field] = LinearChangeFields.Json(value: null);
            }
        }

        return set;
    }

    // why: only Sindri's own refusal says nothing was sent; with a lost, unreadable or failed answer Linear may have the write, and a fresh client id would make a second one
    private async Task<int> Unsure(Error error, string clientId)
    {
        var code = await output.Error(error).ConfigureAwait(false);
        if (error.Kind is not (ErrorKind.Invalid or ErrorKind.Forbidden) || !error.Code.StartsWith("SND-", StringComparison.Ordinal))
        {
            await output.Notice("retry with --client-id " + clientId).ConfigureAwait(false);
        }

        return code;
    }

    private async Task<int> Answer<T>(ApiAnswer<T> answer, bool json, string? warning, Func<T, string> line)
    {
        await LinearVerbs.Warned(output, warning).ConfigureAwait(false);
        return json ? await output.Raw(answer.Body, 0).ConfigureAwait(false) : await output.Text(line(answer.Value) + "\n", 0).ConfigureAwait(false);
    }
}
