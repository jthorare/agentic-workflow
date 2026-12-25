using System.Net;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Api.Linear;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels.Missions;

namespace Aw.Sindri.Ui.Tests.Missions;

/// <summary>MissionMilestoneViewModel: read-only loading, stage display, error/stale, and safe Linear links (issue 6110).</summary>
[Lane(TestLane.Unit)]
public sealed class MissionMilestoneViewModelTests
{
    private static readonly Uri _url = new("http://127.0.0.1:7410/");
    private const string MilestoneKey = "linear:milestone/11111111-1111-4111-8111-111111111111";

    private const string GoodBody = """
        {
          "milestone": {
            "key": "linear:milestone/11111111-1111-4111-8111-111111111111",
            "name": "Ship checkout",
            "project": "Checkout",
            "url": "https://linear.app/acme/project/checkout",
            "targetDate": "2026-04-15"
          },
          "issues": [
            { "key": "ENG-1", "title": "S1: Schema", "state": "Done", "stateType": "completed" },
            { "key": "ENG-2", "title": "Server", "state": "Todo", "stateType": "unstarted", "drifted": true }
          ]
        }
        """;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Loading_without_a_milestone_key_shows_the_empty_state_without_calling_the_API()
    {
        var api = new FakeSindriApi();
        var vm = new MissionMilestoneViewModel(api, new FakeLauncher());

        await vm.Load(_url, milestoneKey: null, Token);

        Assert.True(vm.IsEmpty);
        Assert.False(vm.IsShown);
        Assert.Equal(0, api.LinearMilestoneCalls);
    }

    [Fact]
    public async Task A_milestone_with_issues_left_unread_says_there_are_more()
    {
        var body = GoodBody.Replace("\"issues\":", "\"hasMoreIssues\": true, \"issues\":", StringComparison.Ordinal);
        var vm = new MissionMilestoneViewModel(new FakeSindriApi { LinearMilestoneAnswer = new RouteAnswer(HttpStatusCode.OK, body) }, new FakeLauncher());

        await vm.Load(_url, MilestoneKey, Token);

        Assert.Equal("Showing 2 issues; Linear has more", vm.LinkedCountText);
    }

    [Fact]
    public async Task Loading_a_milestone_displays_its_summary_issues_and_safe_Linear_link()
    {
        var api = new FakeSindriApi { LinearMilestoneAnswer = new RouteAnswer(HttpStatusCode.OK, GoodBody) };
        var launcher = new FakeLauncher();
        var vm = new MissionMilestoneViewModel(api, launcher);

        await vm.Load(_url, MilestoneKey, Token);

        Assert.True(vm.IsShown);
        Assert.Equal(("Ship checkout", "Checkout · Target 2026-04-15", "2 issues in Linear"), (vm.Name, vm.MetaText, vm.LinkedCountText));
        Assert.True(vm.CanOpenInLinear);
        Assert.Equal(2, vm.Stages.Count);
        Assert.Equal(("ENG-1", "Done", false), (vm.Stages[0].IssueKey, vm.Stages[0].StatusWord, vm.Stages[0].IsDrifted));
        Assert.Equal(("ENG-2", "Todo", true), (vm.Stages[1].IssueKey, vm.Stages[1].StatusWord, vm.Stages[1].IsDrifted));

        Assert.True(await vm.OpenInLinear(Token));
        Assert.Equal(["https://linear.app/acme/project/checkout"], launcher.Opened, StringComparer.Ordinal);
    }

    [Fact]
    public void Showing_server_matched_stages_displays_linked_counts_drift_and_unlinked_rows()
    {
        var vm = new MissionMilestoneViewModel(new FakeSindriApi(), new FakeLauncher());
        var milestone = new LinearMilestoneSummary(MilestoneKey, "Ship checkout", "Checkout", "https://linear.app/acme/project/checkout", "2026-04-15");
        MissionMilestoneStageItem[] stages =
        [
            new("S1", "Schema", "ENG-1", "Done", IsDrifted: false),
            new("S2", "Server", "ENG-2", "Todo", IsDrifted: true),
            new("S3", "Screen"),
        ];

        vm.Show(milestone, stages);

        Assert.True(vm.IsShown);
        Assert.Equal("2 of 3 stages in Linear", vm.LinkedCountText);
        Assert.Equal(("ENG-1", "Done", false), (vm.Stages[0].IssueKey, vm.Stages[0].StatusWord, vm.Stages[0].IsDrifted));
        Assert.Equal(("ENG-2", "Todo", true), (vm.Stages[1].IssueKey, vm.Stages[1].StatusWord, vm.Stages[1].IsDrifted));
        Assert.Equal((null, "Not in Linear", false), (vm.Stages[2].IssueKey, vm.Stages[2].StatusWord, vm.Stages[2].IsDrifted));

        vm.Show(milestone: null, []);
        Assert.True(vm.IsEmpty);
        Assert.Empty(vm.Stages);
    }

    [Fact]
    public async Task A_failed_first_read_shows_error_and_Retry_recovers_while_a_failed_refresh_keeps_old_content()
    {
        var api = new FakeSindriApi { LinearMilestoneAnswer = RouteAnswer.Problem(HttpStatusCode.ServiceUnavailable, "SND-LINEAR-010", "Linear is unreachable") };
        var vm = new MissionMilestoneViewModel(api, new FakeLauncher());

        await vm.Load(_url, MilestoneKey, Token);
        Assert.True(vm.IsFailed);
        Assert.False(vm.IsShown);
        Assert.Contains("Linear is unreachable", vm.FailedText, StringComparison.Ordinal);

        api.LinearMilestoneAnswer = new RouteAnswer(HttpStatusCode.OK, GoodBody);
        await vm.Retry(Token);
        Assert.True(vm.IsShown);
        Assert.False(vm.IsFailed);
        Assert.False(vm.IsStale);

        api.LinearMilestoneAnswer = RouteAnswer.Problem(HttpStatusCode.ServiceUnavailable, "SND-LINEAR-010", "Timed out");
        await vm.Retry(Token);
        Assert.True(vm.IsShown);
        Assert.True(vm.IsStale);
        Assert.Equal("Ship checkout", vm.Name);
    }

    [Fact]
    public async Task A_non_Linear_url_is_not_clickable_and_untrusted_text_is_cleaned()
    {
        const string untrusted = """
            {
              "milestone": {
                "key": "linear:milestone/11111111-1111-4111-8111-111111111111",
                "name": "Ship\u202E\u0007 checkout",
                "project": "Checkout\nLine2",
                "url": "https://evil.example/phish"
              },
              "issues": []
            }
            """;
        var api = new FakeSindriApi { LinearMilestoneAnswer = new RouteAnswer(HttpStatusCode.OK, untrusted) };
        var launcher = new FakeLauncher();
        var vm = new MissionMilestoneViewModel(api, launcher);

        await vm.Load(_url, MilestoneKey, Token);

        Assert.False(vm.CanOpenInLinear);
        Assert.False(await vm.OpenInLinear(Token));
        Assert.Empty(launcher.Opened);
        Assert.DoesNotContain("\u202E", vm.Name, StringComparison.Ordinal);
        Assert.DoesNotContain("\n", vm.MetaText, StringComparison.Ordinal);
    }
}
