using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Host.Sandbox;

namespace Aw.Sindri.Tests.Sandbox;

/// <summary>Strict read-only allowlist for the host-side `gh` proxy used by non-push sandbox Steps.</summary>
[Lane(TestLane.Unit)]
public sealed class SandboxGhReadPolicyTests
{
    [Theory]
    [InlineData("issue", "view", "5696", "--repo", "jthorare/agentic-workflow")]
    [InlineData("issue", "list", "--state", "open")]
    [InlineData("issue", "status")]
    [InlineData("pr", "view", "5697", "--comments")]
    [InlineData("pr", "list", "--json", "number,title")]
    [InlineData("pr", "diff", "5697")]
    [InlineData("pr", "checks", "5697")]
    [InlineData("pr", "status")]
    [InlineData("repo", "view", "vitalizecare/web-app")]
    [InlineData("run", "view", "12345", "--log")]
    [InlineData("workflow", "list")]
    [InlineData("release", "view", "v1.0.0")]
    [InlineData("label", "list")]
    [InlineData("search", "issues", "sandbox")]
    [InlineData("api", "repos/vitalizecare/web-app/issues/42")]
    [InlineData("api", "-X", "GET", "repos/jthorare/agentic-workflow/pulls/5697")]
    [InlineData("api", "--method=get", "repos/jthorare/agentic-workflow/issues/5696/comments")]
    [InlineData("api", "--hostname", "github.com", "repos/jthorare/agentic-workflow/issues/5696")]
    [InlineData("--version")]
    [InlineData("help", "pr")]
    public void Read_only_commands_are_allowed(params string[] args)
    {
        var result = SandboxGhReadPolicy.Check(args);

        Assert.True(result.IsSuccess);
    }

    [Theory]
    [InlineData("pr", "create", "--title", "nope")]
    [InlineData("pr", "merge", "5697", "--squash")]
    [InlineData("pr", "comment", "5697", "--body", "hi")]
    [InlineData("pr", "edit", "5697", "--title", "x")]
    [InlineData("pr", "close", "5697")]
    [InlineData("pr", "review", "5697", "--approve")]
    [InlineData("issue", "create", "--title", "nope")]
    [InlineData("issue", "close", "5696")]
    [InlineData("issue", "comment", "5696", "--body", "hi")]
    [InlineData("issue", "edit", "5696", "--add-label", "bug")]
    [InlineData("auth", "token")]
    [InlineData("auth", "status")]
    [InlineData("secret", "list")]
    [InlineData("ssh-key", "list")]
    [InlineData("repo", "delete", "owner/repo")]
    [InlineData("pr", "view", "5697", "--web")]
    [InlineData("issue", "view", "5696", "-w")]
    [InlineData("api", "-X", "POST", "repos/a/b/issues")]
    [InlineData("api", "-XDELETE", "repos/a/b/issues/1")]
    [InlineData("api", "--method=PATCH", "repos/a/b/issues/1")]
    [InlineData("api", "-f", "title=hi", "repos/a/b/issues")]
    [InlineData("api", "-Fbody=hi", "repos/a/b/issues")]
    [InlineData("api", "--raw-field=body=hi", "repos/a/b/issues")]
    [InlineData("api", "--input", "body.json", "repos/a/b/issues")]
    [InlineData("api", "graphql", "-q", ".data")]
    [InlineData("api", "/graphql")]
    [InlineData("api", "--hostname", "evil.example", "repos/a/b")]
    public void Mutating_sensitive_or_browser_commands_are_refused(params string[] args)
    {
        var result = SandboxGhReadPolicy.Check(args);

        Assert.True(result.IsError);
        Assert.Equal(SindriErrors.AuthRefused.Code, result.Error.Code);
    }
}
