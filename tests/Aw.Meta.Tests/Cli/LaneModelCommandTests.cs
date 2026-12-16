namespace Aw.Meta.Tests.Cli;

[System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
public sealed class LaneModelCommandTests : IDisposable
{
    private readonly CliHarness _cli = new();

    private async Task Ready(string routing)
    {
        var path = _cli.File("team.json");
        await File.WriteAllTextAsync(path, $$"""{"team":"t1","repo":"/r","lanes":["meta","api"]{{routing}}}""", TestContext.Current.CancellationToken);
        _cli.SetEnv("AW_META_CONFIG", path);
    }

    private const string Models = ""","routing":{"models":{"claude-code":["claude-fable-5-2","claude-opus-5-5"]}}""";

    [Fact, Trait("Lane", "integration")]
    public async Task A_model_the_config_does_not_list_is_a_usage_error_naming_the_listed_ones()
    {
        await Ready(Models);

        var result = await _cli.Run("lane-model", "api", "--model", "claude-haiku-5-5", "--dry-run");

        Assert.Equal(2, result.Exit);
        Assert.Contains("AW-META-001", result.Err, StringComparison.Ordinal);
        Assert.Contains("claude-fable-5-2, claude-opus-5-5", result.Err, StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "integration")]
    public async Task An_unknown_lane_is_AW_META_016_with_exit_2()
    {
        await Ready(Models);

        var result = await _cli.Run("lane-model", "nope", "--model", "claude-opus-5-5", "--dry-run");

        Assert.Equal(2, result.Exit);
        Assert.Contains("AW-META-016", result.Err, StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "integration")]
    public async Task A_lane_with_no_live_session_is_refused_with_exit_1_and_AW_META_031_and_nothing_is_typed()
    {
        await Ready(Models);

        var result = await _cli.Run("lane-model", "api", "--model", "claude-opus-5-5");

        Assert.Equal(1, result.Exit);
        Assert.Contains("AW-META-031: lane api: no live Claude session", result.Err, StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "integration")]
    public async Task The_model_option_is_required()
    {
        await Ready(Models);

        var result = await _cli.Run("lane-model", "api");

        Assert.Equal(2, result.Exit);
        Assert.Contains("usage: aw-meta lane-model", result.Err, StringComparison.Ordinal);
    }

    public void Dispose() => _cli.Dispose();
}
