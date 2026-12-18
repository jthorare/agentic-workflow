using System.Text.Json;
using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Features.GetProject;
using Aw.Sindri.Features.LinearIssues;
using Aw.Sindri.Host.Endpoints;

namespace Aw.Sindri.Host.Commands;

/// <summary>
/// 'sindri linear project create|edit|update' (boards spec D5, #4980): the owner's writes on Linear projects, clients of the /sindri/linear/projects routes. 'create' and 'update' send a fresh client id unless --client-id names the one an
/// earlier run printed: every error that may hide a write that was made ends with 'retry with --client-id &lt;id&gt;', so a retry never doubles it. 'edit' sends only the fields given, with the values Sindri stores as the opened ones, so a
/// field that changed in Linear since is the route's 409 SND-LINEAR-409 (exit 1, nothing sent); the fields it has no stored value for are named on stderr. The routes refuse an agent session (SND-AUTH-002).
/// 'sindri project edit' is a different verb: it changes what Sindri itself keeps about a project.
/// </summary>
/// <param name="client">The API client.</param>
/// <param name="output">Where the verbs write.</param>
/// <param name="ensureRunning">Starts the control plane (true: this verb may launch it) or names why not; null: never start it.</param>
internal sealed class LinearProjectVerbs(ControlPlaneClient client, Output output, Func<bool, CancellationToken, Task<Error?>>? ensureRunning = null)
{
    private const string Route = "/sindri/linear/projects";

    // why: Sindri stores a project edit only at the projects feed's next tick, so a second edit of the same field before then conflicts with the owner's own first one (#5489)
    internal const string SecondEdit = "if you made the last edit yourself, wait for the next projects sync and try again";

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
        var sent = await client.Post<CreateLinearProjectRequest, CreateLinearProjectResponse>(Route, body, ct).ConfigureAwait(false);
        return sent.IsError
            ? await Unsure(sent.Error, clientId).ConfigureAwait(false)
            : await Answer(sent.Value, command.Json, sent.Value.Value.Warning, static a => $"created {a.Project.Project}{(a.Project.Url is { } url ? "  " + url : string.Empty)}").ConfigureAwait(false);
    }

    private async Task<int> Edit(LinearProjectArguments.Parsed command, CancellationToken ct)
    {
        var read = await client.GetView<GetProjectResponse>("/sindri/projects/" + Uri.EscapeDataString(command.Card), ct).ConfigureAwait(false);
        if (read.IsError && !string.Equals(read.Error.Code, SindriErrors.ProjectNotFound.Code, StringComparison.Ordinal))   // why: the owner may edit a Linear project that isn't on the Projects page
        {
            return await output.Error(read.Error).ConfigureAwait(false);
        }

        var set = Set(command);
        var opened = LinearProjectOpened.Of(read.IsError ? null : read.Value.Value, set.Keys);
        var sent = await client.Post<ChangeLinearProjectBody, LinearProjectChangeApplied>(Of(command) + "/change", new ChangeLinearProjectBody(opened, set), ct).ConfigureAwait(false);
        if (sent.IsError)
        {
            var code = await LinearVerbs.Refused(output, sent.Error).ConfigureAwait(false);
            if (string.Equals(sent.Error.Code, LinearVerbs.ConflictCode, StringComparison.Ordinal))
            {
                await output.Notice(SecondEdit).ConfigureAwait(false);
            }

            return code;
        }

        if (opened.Count < set.Count && !sent.Value.Value.AlreadyApplied)
        {
            await output.Notice("not compared with Linear, Sindri has no stored value: " + string.Join(", ", set.Keys.Where(f => !opened.ContainsKey(f)))).ConfigureAwait(false);
        }

        return await Answer(sent.Value, command.Json, sent.Value.Value.Warning, static a => (a.AlreadyApplied ? "nothing to change on " : "edited ") + a.Project.Project).ConfigureAwait(false);
    }

    private async Task<int> Update(LinearProjectArguments.Parsed command, CancellationToken ct)
    {
        var clientId = command.ClientId();
        var body = new PostLinearProjectUpdateBody(clientId, command.Health ?? string.Empty, command.Words[1]);
        var sent = await client.Post<PostLinearProjectUpdateBody, PostLinearProjectUpdateResponse>(Of(command) + "/updates", body, ct).ConfigureAwait(false);
        return sent.IsError
            ? await Unsure(sent.Error, clientId).ConfigureAwait(false)
            : await Answer(sent.Value, command.Json, sent.Value.Value.Warning, static a => $"posted an update on {a.Project} ({a.Update.Id})").ConfigureAwait(false);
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
        if (warning is not null)
        {
            await output.Notice($"warning {warning}: Linear has it, but Sindri didn't store it; don't send it again").ConfigureAwait(false);
        }

        return json ? await output.Raw(answer.Body, 0).ConfigureAwait(false) : await output.Text(line(answer.Value) + "\n", 0).ConfigureAwait(false);
    }
}
