using System.Globalization;
using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Features.GetHomeRow;
using Aw.Sindri.Features.MarkHomeRowDone;
using Aw.Sindri.Features.SnoozeHomeRow;
using Aw.Sindri.Host.Endpoints;

namespace Aw.Sindri.Host.Commands;

/// <summary>
/// 'sindri home done|undo &lt;id&gt; [--version N] [--head-sha S] [--json]' and 'sindri home snooze &lt;id&gt; &lt;when&gt; [--version N] [--unless-replied] [--json]' (home spec §8): clients of POST /sindri/home/rows/{id}/done, /undo and /snooze. They start the control plane first.
/// Without --version the verb reads the row and sends its current version, so a stale write can't happen from the shell by accident. Exit 0 ok, 1 not running, 2 refused or error (SND-HOME-003 names the current version).
/// </summary>
/// <param name="desk">The API client, the start rule and the terminal.</param>
/// <param name="output">Where the verbs write.</param>
internal sealed class HomeVerbs(RecipeDesk desk, Output output)
{
    internal const string DoneUsage = "usage: sindri home done <id> [--version <n>] [--head-sha <sha>] [--json]";
    internal const string UndoUsage = "usage: sindri home undo <id> [--version <n>] [--json]";

    internal const string SnoozeUsage = "usage: sindri home snooze <id> <when> [--version <n>] [--unless-replied] [--json]   (when: later-today, tomorrow, monday, next-week, or text such as 'fri 14:00', 'nov 20', 'in 2h')";

    private static readonly string[] _presets = ["later-today", "tomorrow", "monday", "next-week"];

    internal Task<int> Run(string[] args, CancellationToken ct) => args switch
    {
        ["done", .. var rest] => Write(rest, undo: false, ct),
        ["undo", .. var rest] => Write(rest, undo: true, ct),
        ["snooze", .. var rest] => Snooze(rest, ct),
        _ => output.Error(SindriErrors.InvalidInput.With("sindri home takes done, undo or snooze (" + DoneUsage + "; " + UndoUsage + "; " + SnoozeUsage + ")")),
    };

    private async Task<int> Snooze(string[] args, CancellationToken ct)
    {
        var read = ReadSnooze(args);
        if (read.IsError)
        {
            return await output.Error(read.Error).ConfigureAwait(false);
        }

        var (id, when, version, unlessReplied, json) = read.Value;
        if (await desk.EnsureRunning(ct).ConfigureAwait(false) is { } down)
        {
            return await output.Error(down).ConfigureAwait(false);
        }

        var route = "/sindri/home/rows/" + Uri.EscapeDataString(id);
        var current = version;
        if (current is null)
        {
            var fetched = await desk.Client.Get<GetHomeRowResponse>(route, ct).ConfigureAwait(false);
            if (fetched.IsError)
            {
                return await output.Error(fetched.Error).ConfigureAwait(false);
            }

            current = fetched.Value.Value.Row.Version;
        }


        var isPreset = _presets.Contains(when, StringComparer.Ordinal);
        var body = new HomeWriteBody(current, HeadSha: null, Until: isPreset ? null : when, Preset: isPreset ? when : null, unlessReplied);
        var answer = await desk.Client.Post<HomeWriteBody, SnoozeHomeRowResponse>(route + "/snooze", body, ct).ConfigureAwait(false);
        if (answer.IsError)
        {
            return await output.Error(answer.Error).ConfigureAwait(false);
        }

        var row = answer.Value.Value.Row;
        return json
            ? await output.Raw(answer.Value.Body, 0).ConfigureAwait(false)
            : await output.Text($"{row.Id.Value} is snoozed until {row.SnoozeUntil?.ToLocalTime().ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)} (version {row.Version.ToString(CultureInfo.InvariantCulture)})\n", 0).ConfigureAwait(false);
    }

    private static Result<(string Id, string When, long? Version, bool UnlessReplied, bool Json)> ReadSnooze(string[] args)
    {
        string? id = null;
        long? version = null;
        var unlessReplied = false;
        var json = false;
        var when = new List<string>();
        for (var i = 0; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--json":
                    json = true;
                    break;
                case "--unless-replied":
                    unlessReplied = true;
                    break;
                case "--version" when i + 1 < args.Length:
                    if (!long.TryParse(args[++i], NumberStyles.None, CultureInfo.InvariantCulture, out var parsed) || parsed < 1)
                    {
                        return SindriErrors.InvalidInput.With($"--version is a number of 1 or more ({SnoozeUsage})");
                    }

                    version = parsed;
                    break;
                case var flag when flag.StartsWith('-'):
                    return SindriErrors.InvalidInput.With($"'{flag}' isn't an option here, or it needs a value ({SnoozeUsage})");
                case var word when id is null:
                    id = word;
                    break;
                case var word:
                    when.Add(word);
                    break;
            }
        }

        return id is null || when.Count == 0
            ? SindriErrors.InvalidInput.With("this verb needs a Home row id and a time (" + SnoozeUsage + ")")
            : (id, string.Join(' ', when), version, unlessReplied, json);
    }

    private async Task<int> Write(string[] args, bool undo, CancellationToken ct)
    {
        var usage = undo ? UndoUsage : DoneUsage;
        var read = Read(args, usage, undo);
        if (read.IsError)
        {
            return await output.Error(read.Error).ConfigureAwait(false);
        }

        var (id, version, headSha, json) = read.Value;
        if (await desk.EnsureRunning(ct).ConfigureAwait(false) is { } down)
        {
            return await output.Error(down).ConfigureAwait(false);
        }

        var route = "/sindri/home/rows/" + Uri.EscapeDataString(id);
        if (version is null)
        {
            var current = await desk.Client.Get<GetHomeRowResponse>(route, ct).ConfigureAwait(false);
            if (current.IsError)
            {
                return await output.Error(current.Error).ConfigureAwait(false);
            }

            version = current.Value.Value.Row.Version;
        }

        var answer = await desk.Client.Post<HomeWriteBody, MarkHomeRowDoneResponse>(route + (undo ? "/undo" : "/done"), new HomeWriteBody(version, headSha), ct).ConfigureAwait(false);
        if (answer.IsError)
        {
            return await output.Error(answer.Error).ConfigureAwait(false);
        }

        var row = answer.Value.Value.Row;
        return json
            ? await output.Raw(answer.Value.Body, 0).ConfigureAwait(false)
            : await output.Text($"{row.Id.Value} is {(undo ? "back" : "done")} (version {row.Version.ToString(CultureInfo.InvariantCulture)})\n", 0).ConfigureAwait(false);
    }

    private static Result<(string Id, long? Version, string? HeadSha, bool Json)> Read(string[] args, string usage, bool undo)
    {
        string? id = null;
        long? version = null;
        string? headSha = null;
        var json = false;
        for (var i = 0; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--json":
                    json = true;
                    break;
                case "--version" when i + 1 < args.Length:
                    if (!long.TryParse(args[++i], NumberStyles.None, CultureInfo.InvariantCulture, out var parsed) || parsed < 1)
                    {
                        return SindriErrors.InvalidInput.With($"--version is a number of 1 or more ({usage})");
                    }

                    version = parsed;
                    break;
                case "--head-sha" when !undo && i + 1 < args.Length:
                    headSha = args[++i];
                    break;
                case var flag when flag.StartsWith('-'):
                    return SindriErrors.InvalidInput.With($"'{flag}' isn't an option here, or it needs a value ({usage})");
                case var word when id is null:
                    id = word;
                    break;
                default:
                    return SindriErrors.InvalidInput.With($"'{args[i]}' is one argument too many ({usage})");
            }
        }

        return id is null
            ? SindriErrors.InvalidInput.With("this verb needs a Home row id (" + usage + ")")
            : (id, version, headSha, json);
    }
}
