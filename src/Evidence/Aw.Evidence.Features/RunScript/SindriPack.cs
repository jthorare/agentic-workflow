using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Aw.Evidence.Core.Files;
using Aw.Evidence.Core.Runs;
using Aw.Evidence.Core.Visual;
using Aw.Kernel;
using StepStatus = Aw.Evidence.Core.Steps.StepStatus;

namespace Aw.Evidence.Features.RunScript;

/// <summary>Writes a run as one screen of an 'evidence-pack/v1', the pack that a Sindri board's proof command leaves. Runs that share a folder add up to one pack.</summary>
/// <param name="files">The files.</param>
internal sealed class SindriPack(IRunFiles files)
{
    private const string Schema = "evidence-pack/v1";

    private const string PackFile = "pack.json";

    /// <summary>Adds the run to the pack.</summary>
    /// <param name="target">The pack.</param>
    /// <param name="summary">The run.</param>
    /// <param name="baseline">The accepted picture the run was compared with, or null.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>Success, or the file that could not be read or written.</returns>
    internal async ValueTask<Result<Unit>> AddAsync(SindriPackTarget target, RunSummary summary, string? baseline, CancellationToken cancellationToken)
    {
        var made = await files.CreateDirectoryAsync(target.Directory, cancellationToken).ConfigureAwait(false);
        if (made.IsError)
        {
            return made.Error;
        }

        var pack = await ExistingAsync(target, cancellationToken).ConfigureAwait(false);
        var first = Screens(pack).Count == 0;
        var after = summary.Steps.LastOrDefault(static s => s.Status == StepStatus.Passed)?.Screenshot;
        foreach (var (from, side) in new[] { (baseline, "before"), (after, "after") })
        {
            var copied = from is null ? Unit.Value : await CopyAsync(from, target, side, first, cancellationToken).ConfigureAwait(false);
            if (copied.IsError)
            {
                return copied.Error;
            }
        }

        Add(pack, target, summary);
        return await files.WriteAsync(RunPath.Combine(target.Directory, PackFile), Encoding.UTF8.GetBytes(pack.ToJsonString()),
            cancellationToken).ConfigureAwait(false);
    }

    // the pack of the runs before this one, or a new one: a pack of another card or commit is never added to
    private async ValueTask<JsonObject> ExistingAsync(SindriPackTarget target, CancellationToken cancellationToken)
    {
        var read = await files.ReadAsync(RunPath.Combine(target.Directory, PackFile), cancellationToken).ConfigureAwait(false);
        try
        {
            if (read.IsSuccess && JsonNode.Parse(read.Value) is JsonObject pack && Is(pack, "schema", Schema) && Is(pack, "card_id", target.Card)
                && Is(pack, "head", target.Head)
                && pack["outcomes"] is JsonArray && pack["visuals"] is JsonArray)
            {
                return pack;
            }
        }
        catch (JsonException)
        {
            // a file that is no pack is replaced
        }

        return new JsonObject
        {
            ["schema"] = Schema,
            ["card_id"] = target.Card,
            ["head"] = target.Head,
            ["verdict"] = "PASS",
            ["outcomes"] = new JsonArray(),
            ["visuals"] = new JsonArray(),
        };
    }

    private async ValueTask<Result<Unit>> CopyAsync(string from, SindriPackTarget target, string side, bool first, CancellationToken cancellationToken)
    {
        var png = await files.ReadAsync(from, cancellationToken).ConfigureAwait(false);
        if (png.IsError)
        {
            return png.Error;
        }

        var written = await files.WriteAsync(RunPath.Combine(target.Directory, $"visual-{target.BaselineKey}-{side}.png"), png.Value,
            cancellationToken).ConfigureAwait(false);
        return written.IsError || !first ? written
            // why: a pack's own before and after are what every reader of a pack shows first
            : await files.WriteAsync(RunPath.Combine(target.Directory, side + ".png"), png.Value, cancellationToken).ConfigureAwait(false);
    }

    private static void Add(JsonObject pack, SindriPackTarget target, RunSummary summary)
    {
        var passed = summary.VisualRedesignPassed();
        var screens = Screens(pack);
        var outcomes = (JsonArray)pack["outcomes"]!;   // why: ExistingAsync gives both lists
        for (var i = screens.Count - 1; i >= 0; i--)
        {
            // a screen that runs again replaces its first run
            if (screens[i] is JsonObject old && Is(old, "baselineKey", target.BaselineKey))
            {
                screens.RemoveAt(i);
                outcomes.RemoveAt(i);
            }
        }

        outcomes.Add((JsonNode)new JsonObject
        {
            ["headline"] = $"The screen {target.BaselineKey} works and looks right",
            ["metric"] = "screen",
            ["before"] = summary.Visual.DiffScore is null ? "no accepted picture" : "accepted picture",
            ["after"] = summary.Visual.DiffScore is { } score ? string.Create(CultureInfo.InvariantCulture, $"{score * 100:0.0}% changed") : "new screen",
            ["delta"] = string.Empty,
            ["evidenceRef"] = $"visual-{target.BaselineKey}-after.png",
            ["kind"] = "objective",
            ["shape"] = "invariant",
            ["improved"] = passed,
        });
        screens.Add((JsonNode)new JsonObject
        {
            ["baselineKey"] = target.BaselineKey,
            ["diffScore"] = summary.Visual.DiffScore,
            ["pageLintCount"] = summary.LintFindings.Count,
            ["judgeVerdict"] = Word(summary.Visual.Verdict),
        });
        pack["verdict"] = outcomes.All(static o => o?["improved"]?.GetValue<bool>() == true) ? "PASS" : "FAIL";
    }

    private static JsonArray Screens(JsonObject pack) => (JsonArray)pack["visuals"]!;   // why: ExistingAsync gives the list

    private static string Word(Verdict verdict) => verdict switch
    {
        Verdict.Unchanged => "unchanged",
        Verdict.LooksRight => "looks-right",
        Verdict.LooksOff => "looks-off",
        Verdict.Sloppy => "sloppy",
        Verdict.Unchecked or _ => "unchecked",
    };

    private static bool Is(JsonObject json, string name, string expected) => json[name] is JsonValue value && value.TryGetValue<string>(out var text)
        && text == expected;
}
