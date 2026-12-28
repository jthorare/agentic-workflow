using System.Net;
using System.Text.Json.Nodes;
using Aw.Judge.Core.Secrets;
using Aw.Judge.Infrastructure.Providers;
using Aw.Judge.Testing;
using Aw.Kernel.Testing;

namespace Aw.Judge.Tests.Providers;

// choose's criteria are the caller's text, and Jev is a third party.
[Lane(TestLane.Unit)]
public sealed class JevCriteriaRedactionTests
{
    [Fact]
    public async Task A_secret_in_a_criterion_does_not_leave_the_machine()
    {
        var handler = FakeHttpHandler.Answering(HttpStatusCode.OK, """{"answers":{"decision":{"type":"choice","choice":"send","confidence":0.9}}}""");
        var secrets = new FakeSecretSource(new Dictionary<SecretName, string> { [SecretName.TypeSafeApiKey] = "jev-test-key" });
        using var provider = new JevProvider(new HttpClient(handler), secrets, new FakeInputRedactor());
        var question = Questions.Text with
        {
            Criteria = new Dictionary<string, string>(StringComparer.Ordinal) { ["send"] = "uses " + SampleSecrets.GitHubToken },
        };

        _ = await provider.Decide(question, Questions.Input, Questions.Budget, TestContext.Current.CancellationToken);

        var body = Assert.Single(handler.Requests).Body;
        var criteria = JsonNode.Parse(body)!["questions"]!["decision"]!["criteria"]!;   // why: the provider always sends this question with its criteria
        Assert.DoesNotContain(SampleSecrets.GitHubToken, body, StringComparison.Ordinal);
        Assert.Equal("uses " + FakeInputRedactor.Placeholder, criteria["send"]!.GetValue<string>());
        Assert.Equal("batch", criteria["batch"]!.GetValue<string>());
    }
}
