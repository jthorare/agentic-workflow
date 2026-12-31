using System.Reflection;
using System.Text.Json.Nodes;
using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.Tests.Theme;

namespace Aw.Sindri.Ui.Tests.Api;

public sealed partial class GoldenContractTests
{
    [Fact]
    public void Ui_scenarios_add_examples_missing_from_the_server_suite()
    {
        var files = GoldenFiles.All().ToList();
        var api = files.Where(g => g.Kind == "Api").ToDictionary(g => (g.Slug, g.Scenario));
        var scenarios = files.Where(g => g.Kind == "UiScenarios").ToList();
        Assert.NotEmpty(api);
        Assert.NotEmpty(scenarios);
        foreach (var scenario in scenarios)
        {
            if (api.TryGetValue((scenario.Slug, scenario.Scenario), out var original))
            {
                var server = JsonNode.Parse(GoldenFiles.Api(original.Slug, original.Scenario));
                var ui = JsonNode.Parse(GoldenFiles.UiScenarios(scenario.Slug, scenario.Scenario));
                Assert.False(JsonNode.DeepEquals(server, ui), $"Reuse Golden/Api/{scenario.Slug}/{scenario.Scenario}.json");
            }
        }
    }

    [Fact]
    public void The_app_json_context_only_registers_local_files()
    {
        var file = Path.Combine(UiSource.Root, "src/Sindri/Aw.Sindri.Ui/Api/SindriUiJsonContext.cs");
        var lines = File.ReadAllLines(file);
        Assert.True(lines.Length < 50);
        Assert.Equal(2, lines.Count(line => line.StartsWith("[JsonSerializable(", StringComparison.Ordinal)));
    }

    [Fact]
    public void Api_records_belong_to_contracts_except_for_local_files()
    {
        var local = typeof(ISindriApi).Assembly.GetTypes()
            .Where(t => !t.IsNested && t.Namespace?.StartsWith("Aw.Sindri.Ui.Api", StringComparison.Ordinal) == true)
            .Where(t => t.GetMethod("<Clone>$", BindingFlags.Public | BindingFlags.Instance) is not null)
            .Select(t => t.Name).Order(StringComparer.Ordinal);
        Assert.Equal(["ControlRecord", "PreferencesFile"], local);
    }
}
