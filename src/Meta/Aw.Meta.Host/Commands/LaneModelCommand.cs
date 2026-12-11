using Aw.Kernel.Services;
using Aw.Meta.Core;
using Aw.Meta.Features.LaneModel;
using Microsoft.Extensions.DependencyInjection;

namespace Aw.Meta.Host.Commands;

/// <summary>
/// The 'lane-model' command: move a live Claude lane to another Claude model in its own pane (a usage limit hit one model), keeping its context.
/// A refusal (AW-META-031) or a pane that never confirmed the switch (AW-META-012) exits 1 with the reason on stderr; other errors exit 2.
/// </summary>
internal static class LaneModelCommand
{
    internal static CommandEntry Entry { get; } = new(
        "lane-model",
        new CommandSpec("lane-model <lane> --model <m> [--text <resume line>] [--no-resume] [--dry-run] [--json]", ["model"], ["text"], ["no-resume", "dry-run"], Positionals: 1) { FreeText = ["text"] },
        NeedsConfig: true,
        Run);

    private static async Task<int> Run(CommandContext context)
    {
        var request = new LaneModelRequest(context.Line.Positional(0), context.Line.Value("model"), context.Line["text"], context.Line.Has("no-resume"), context.Line.Has("dry-run"));
        var result = await context.Services.GetRequiredService<IService<LaneModelRequest, LaneModelResponse>>().Handle(request, context.Cancellation).ConfigureAwait(false);
        if (result.IsError)
        {
            var code = CommandOutput.Fail(context, result.Error);
            return result.Error.Code == MetaErrors.ModelSwitchRefused.Code || result.Error.Code == MetaErrors.CommandFailed.Code ? CommandOutput.Attention : code;
        }

        return CommandOutput.Report(context, result, Text);
    }

    private static string Text(LaneModelResponse response) =>
        string.Join(
            Environment.NewLine,
            [
                (response.DryRun ? "dry run: would switch lane " : "switched lane ") + response.Lane + " to model " + response.Model + (response.Confirmation is { } said ? $" (Claude Code: {said})" : string.Empty),
                .. response.Steps.Select(static (s, i) => "  " + (i + 1).ToString(System.Globalization.CultureInfo.InvariantCulture) + ". " + s),
                .. response.Warning is { } warning ? (string[])["warning: " + warning] : [],
            ]);
}
