using System.Text.Json;
using Aw.Kernel;
using Aw.Sindri.Features.LinearIssues;
using Aw.Sindri.Host.Endpoints;

namespace Aw.Sindri.Host.Commands;

/// <summary>
/// 'sindri linear project create|edit|update' (boards spec D5, #4980): the owner's writes on Linear projects, clients of the /sindri/linear/projects routes. 'create' and 'update' send a fresh client id unless --client-id names the one an
/// unconfirmed write (SND-LINEAR-011) printed, so a retry never doubles it. 'edit' sends only the fields given and no opened values, so the last writer wins. The routes refuse an agent session (SND-AUTH-002).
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
    /// <returns>0 done, 1 not running, 2 refused or any other error.</returns>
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
        var body = new CreateLinearProjectRequest(
            command.ClientId, command.Words[0], command.Values["--team"], command.One("--description"), command.One("--lead"), command.Day("--start"), command.Day("--target"));
        var sent = await client.Post<CreateLinearProjectRequest, CreateLinearProjectResponse>(Route, body, ct).ConfigureAwait(false);
        return await Answer(sent, command.Json, static a => $"created {a.Project.Project}{(a.Project.Url is { } url ? "  " + url : string.Empty)}").ConfigureAwait(false);
    }

    private async Task<int> Edit(LinearProjectArguments.Parsed command, CancellationToken ct)
    {
        var sent = await client.Post<ChangeLinearProjectBody, LinearProjectChangeApplied>(Of(command) + "/change", new ChangeLinearProjectBody(Set: Set(command)), ct).ConfigureAwait(false);
        return await Answer(sent, command.Json, static a => (a.AlreadyApplied ? "nothing to change on " : "edited ") + a.Project.Project).ConfigureAwait(false);
    }

    private async Task<int> Update(LinearProjectArguments.Parsed command, CancellationToken ct)
    {
        var body = new PostLinearProjectUpdateBody(command.ClientId, command.Health ?? string.Empty, command.Words[1]);
        var sent = await client.Post<PostLinearProjectUpdateBody, PostLinearProjectUpdateResponse>(Of(command) + "/updates", body, ct).ConfigureAwait(false);
        return await Answer(sent, command.Json, static a => $"posted an update on {a.Project} ({a.Update.Id})").ConfigureAwait(false);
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

    private async Task<int> Answer<T>(Result<ApiAnswer<T>> sent, bool json, Func<T, string> line)
    {
        if (sent.IsError)
        {
            return await output.Error(sent.Error).ConfigureAwait(false);
        }

        return json ? await output.Raw(sent.Value.Body, 0).ConfigureAwait(false) : await output.Text(line(sent.Value.Value) + "\n", 0).ConfigureAwait(false);
    }
}
