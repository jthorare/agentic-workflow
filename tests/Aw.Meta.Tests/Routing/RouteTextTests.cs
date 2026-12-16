using Aw.Meta.Core.Routing;
using Aw.Meta.Features.Routing;
using Aw.Meta.Host.Commands;

namespace Aw.Meta.Tests.Routing;

public sealed class RouteTextTests
{
    private static readonly RouteModelHint _hint = new("ui", "opus", "sonnet", "limited: session limit, resets 2026-10-15 05:30:00Z");

    [Fact, Trait("Lane", "unit")]
    public void A_model_hint_prints_its_line_with_the_command_to_run_and_is_not_nothing_to_switch()
    {
        var text = RouteCommand.Text(new RouteResponse([], [], Applied: false, Attention: true, ModelHints: [_hint]));

        Assert.Equal("switch ui from claude-code/opus to claude-code/sonnet because limited: session limit, resets 2026-10-15 05:30:00Z; run: aw-meta lane-model ui --model sonnet", text);
    }

    [Fact, Trait("Lane", "unit")]
    public void Hints_come_after_the_provider_moves_and_before_the_keep_lines()
    {
        var move = new RouteSuggestion("ui", "claude-code", "opus", "codex", "gpt-5.5", "limited");
        var text = RouteCommand.Text(new RouteResponse([move], [new RouteSkip("api", "no equivalent")], Applied: false, Attention: true, ModelHints: [_hint]));

        var lines = text.Split(Environment.NewLine);
        Assert.Equal(3, lines.Length);
        Assert.StartsWith("switch ui from claude-code/opus to codex/", lines[0], StringComparison.Ordinal);
        Assert.Contains("lane-model ui --model sonnet", lines[1], StringComparison.Ordinal);
        Assert.StartsWith("keep api:", lines[2], StringComparison.Ordinal);
    }
}
