using System.Text.Json;
using Aw.Sindri.Ui.ViewModels.Workflows;

namespace Aw.Sindri.Ui.Tests.Workflows;

/// <summary>A stored value with a text of several lines reads as text, not as escaped JSON (issue 6444).</summary>
public sealed class WorkflowJsonTests
{
    [Theory, Trait("Lane", "unit")]
    [InlineData("""{"text":"# Plan\\n1. \\"Do\\" it"}""", "text:\n# Plan\n1. \"Do\" it")]
    [InlineData("""{"ok":true,"plan":{"body":"a\\nb"}}""", "ok: true\n\nplan.body:\na\nb")]
    [InlineData("""["a\\nb","c"]""", "[0]:\na\nb\n\n[1]: c")]
    [InlineData("""{"n":1}""", "{\n  \"n\": 1\n}")]
    public void Long_text_reads_with_its_lines_gh6444(string json, string expected)
    {
        using var document = JsonDocument.Parse(json);

        Assert.Equal(expected, WorkflowJson.Pretty(document.RootElement));
    }
}
