using Aw.Kernel.Testing;
using Aw.Sindri.Infrastructure.Launch;

namespace Aw.Sindri.Tests.Launch;

/// <summary>Codex, Claude, Antigravity and Cursor model readers carry each model's effort levels and default (issue 5696).</summary>
[Lane(TestLane.Unit)]
public sealed class CodexModelsEffortTests
{
    [Fact]
    public void Codex_reader_keeps_supported_reasoning_levels_and_default_from_debug_models_json()
    {
        const string json = """{"models":[{"slug":"gpt-5.4","display_name":"GPT-5.4","visibility":"list","priority":2,"default_reasoning_level":"medium","supported_reasoning_levels":[{"effort":"low","description":"Fast"},{"effort":"medium","description":"Balanced"},{"effort":"high","description":"Deep"},{"effort":"xhigh","description":"Max"}]},{"slug":"gpt-5.2","display_name":"GPT-5.2","visibility":"list","priority":10}]}""";

        var models = CodexModels.Read(json);

        var withEffort = models.Single(static m => string.Equals(m.Slug, "gpt-5.4", StringComparison.Ordinal));
        Assert.Equal(["low", "medium", "high", "xhigh"], withEffort.Efforts, StringComparer.Ordinal);
        Assert.Equal("medium", withEffort.DefaultEffort);
        var withoutEffort = models.Single(static m => string.Equals(m.Slug, "gpt-5.2", StringComparison.Ordinal));
        Assert.Null(withoutEffort.Efforts);
        Assert.Null(withoutEffort.DefaultEffort);
    }

    [Fact]
    public void Codex_reader_drops_blank_dash_prefixed_and_duplicate_reasoning_levels()
    {
        const string json = """{"models":[{"slug":"gpt-5.4","visibility":"list","default_reasoning_level":"missing","supported_reasoning_levels":[{"effort":""},{"effort":"-bad"},{"effort":"low"},{"effort":"low"},{"effort":"high"}]}]}""";

        var model = Assert.Single(CodexModels.Read(json));

        Assert.Equal(["low", "high"], model.Efforts, StringComparer.Ordinal);
        Assert.Null(model.DefaultEffort);
    }

    [Fact]
    public void Claude_and_antigravity_models_carry_their_documented_efforts_with_no_default_and_cursor_carries_none()
    {
        var claude = ClaudeModels.Catalog;
        var agy = AntigravityModels.Read("gemini-4-neon-high\tGemini Neon (High)\n");
        var cursor = CursorModels.Read("auto - Auto\n");

        Assert.All(claude, static m =>
        {
            Assert.Equal(["low", "medium", "high", "xhigh", "max"], m.Efforts, StringComparer.Ordinal);
            Assert.Null(m.DefaultEffort);
        });
        Assert.All(agy, static m =>
        {
            Assert.Equal(["none", "low", "medium", "high", "xhigh", "max"], m.Efforts, StringComparer.Ordinal);
            Assert.Null(m.DefaultEffort);
        });
        Assert.All(cursor, static m =>
        {
            Assert.Null(m.Efforts);
            Assert.Null(m.DefaultEffort);
        });
    }
}
