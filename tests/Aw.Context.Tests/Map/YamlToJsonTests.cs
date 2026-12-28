using System.Text;
using Aw.Context.Infrastructure.Map;
using Aw.Kernel.Testing;

namespace Aw.Context.Tests.Map;

/// <summary>What a map or review file is refused for before its tree is built (issue 6262).</summary>
[Lane(TestLane.Unit)]
public sealed class YamlToJsonTests
{
    private const string NotPlain = "anchors, aliases and tags aren't allowed in a map file";

    [Fact]
    public async Task Refuses_aliases_inside_a_key_without_growing_them()
    {
        // nine lists of nine aliases each: hashing the key visits 9^9 values
        var yaml = new StringBuilder("? - &a [x,x,x,x,x,x,x,x,x]\n");
        for (var name = 'b'; name <= 'i'; name++)
        {
            _ = yaml.Append("  - &").Append(name).Append(" [").AppendJoin(',', Enumerable.Repeat("*" + (char)(name - 1), 9)).Append("]\n");
        }

        _ = yaml.Append(": 1\n");

        // why the limit: a red run must end, not hold a build slot
        var converting = Task.Run(() => YamlToJson.TryConvert(yaml.ToString(), out _), TestContext.Current.CancellationToken);
        var problem = await converting.WaitAsync(TimeSpan.FromSeconds(5), TimeProvider.System, TestContext.Current.CancellationToken);

        Assert.NotNull(problem);
        Assert.Contains(NotPlain, problem, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("")]
    [InlineData("]")]
    public void Refuses_two_hundred_nested_lists_with_a_line(string close)
    {
        var problem = YamlToJson.TryConvert(new string('[', 200) + string.Concat(Enumerable.Repeat(close, 200)), out _);

        Assert.NotNull(problem);
        Assert.StartsWith("line 1", problem, StringComparison.Ordinal);
        Assert.Contains("nesting is too deep", problem, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("a: !!str x\n")]
    [InlineData("? !t a\n: 1\n")]
    [InlineData("a: 1\n---\nb: &x 2\n")]   // the anchor is in a second document
    public void Refuses_a_tag_or_an_anchor_wherever_it_stands(string yaml)
    {
        var problem = YamlToJson.TryConvert(yaml, out _);

        Assert.NotNull(problem);
        Assert.Contains(NotPlain, problem, StringComparison.Ordinal);
    }

    [Fact]
    public void Accepts_thirty_two_nested_containers()
    {
        var problem = YamlToJson.TryConvert(new string('[', 32) + "1" + new string(']', 32), out var json);

        Assert.Null(problem);
        Assert.Equal(new string('[', 32) + "1" + new string(']', 32), Encoding.UTF8.GetString(json));
    }
}
