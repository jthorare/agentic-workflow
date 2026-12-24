using Aw.Kernel.Testing;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Sandbox;
using Aw.Sindri.Core.Sandbox.Plan;

namespace Aw.Sindri.Tests.Sandbox.Plan;

/// <summary>Pure extraction and allowlisting of external HTTP/HTTPS MCP server hostnames from JSON and TOML MCP configs.</summary>
[Lane(TestLane.Unit)]
public sealed class McpHostExtractorTests
{
    [Fact]
    public void Json_extracts_url_serverUrl_and_httpUrl_and_filters_loopback_link_local_and_stdio()
    {
        const string Json = """{"mcpServers":{"vitalize":{"serverUrl":"https://Skippy.Vitalize-Perview.com/mcp"},"linear":{"url":"https://mcp.linear.app:443/mcp"},"posthog":{"httpUrl":"https://mcp.posthog.com/mcp"},"sindri":{"url":"http://127.0.0.1:7410/sindri/mcp"},"local":{"url":"http://localhost:8080/mcp"},"sublocal":{"url":"http://app.localhost:8080/mcp"},"meta":{"url":"http://169.254.169.254/latest/meta-data"},"unspec":{"url":"http://0.0.0.0:8080/mcp"},"ws":{"url":"wss://ws.example.com/mcp"},"serena":{"command":"uvx","args":["serena"]}}}""";

        var hosts = McpHostExtractor.ExtractFromJson(Json);

        Assert.Equal(["mcp.linear.app", "mcp.posthog.com", "skippy.vitalize-perview.com"], hosts);
    }

    [Fact]
    public void Json_scopes_claude_projects_to_the_matching_repo_path_when_given()
    {
        const string Json = """{"mcpServers":{"global":{"url":"https://mcp.linear.app/mcp"}},"projects":{"/work/web/":{"mcpServers":{"repo":{"url":"https://api.buildkite.com/mcp"}}},"/work/other":{"mcpServers":{"other":{"url":"https://other.example.com/mcp"}}}}}""";

        Assert.Equal(["api.buildkite.com", "mcp.linear.app"], McpHostExtractor.ExtractFromJson(Json, "/work/web"));
        Assert.Equal(["api.buildkite.com", "mcp.linear.app", "other.example.com"], McpHostExtractor.ExtractFromJson(Json));
    }

    [Fact]
    public void Toml_extracts_table_dotted_and_inline_mcp_server_urls()
    {
        var toml = string.Join(
            '\n',
            "# user config",
            "[mcp_servers.vitalize]",
            """url = "https://skippy.vitalize-perview.com/mcp" # inline comment""",
            """[mcp_servers."linear-prod"]""",
            "server_url = 'https://mcp.linear.app/mcp'",
            "[mcp_servers.sindri]",
            """url = "http://127.0.0.1:7410/sindri/mcp" """,
            "[mcp_servers]",
            """posthog = { http_url = "https://mcp.posthog.com/mcp" }""",
            "[other]",
            """mcp_servers.buildkite.url = "https://ignored-nested.example.com/mcp" """);
        const string TopDotted = """mcp_servers.buildkite.url = "https://api.buildkite.com/mcp" """;

        Assert.Equal(["mcp.linear.app", "mcp.posthog.com", "skippy.vitalize-perview.com"], McpHostExtractor.ExtractFromToml(toml));
        Assert.Equal(["api.buildkite.com"], McpHostExtractor.ExtractFromToml(TopDotted));
    }

    [Fact]
    public void HostGroups_includes_mcp_group_when_hosts_are_supplied_and_respects_omit()
    {
        var input = new GroupsInput(Settings: null, Repo: null, AgentId.From("antigravity"), WriteScope: false, Attended: false, GithubCredentials.None, Omit: null)
        {
            McpHosts = ["mcp.linear.app", "169.254.169.254", "skippy.vitalize-perview.com"],
        };

        var groups = HostGroups.Resolve(input);

        var mcp = Assert.Single(groups, g => g.Name == "mcp");
        Assert.Equal(["mcp.linear.app", "skippy.vitalize-perview.com"], mcp.Hosts);
        Assert.Equal("mcp", HostGroups.Allowing(groups, "skippy.vitalize-perview.com")?.Name);

        var omitted = HostGroups.Resolve(input with { Omit = ["mcp"] });
        Assert.DoesNotContain(omitted, g => g.Name == "mcp");
    }
}
