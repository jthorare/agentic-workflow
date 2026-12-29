using System.Net;
using System.Text.Json.Nodes;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.Tests.Agents.Page;

namespace Aw.Sindri.Ui.Tests.Agents.NewAgent;

/// <summary>Which rows of the warning stay when the session list can't be read, can't be seen or says a session ended (issue 6113).</summary>
public sealed partial class NewAgentShellTests
{
    [Theory]
    [InlineData("proc-unreadable", true)]
    [InlineData("unsupported-platform", true)]
    [InlineData("disabled", false)]
    public Task A_list_that_cannot_be_seen_keeps_the_rows_unless_the_collector_is_off_6113(string detail, bool kept) => UiThread.Run(async () =>
    {
        var shell = await OnAgents();
        var (_, second) = TwoRunning(shell);
        Serve();
        await OpenOn(shell, second.Id);
        Assert.True(shell.NewAgent.Similar.HasRows);

        _server.SessionAnswer = RouteAnswer.Problem("sessions", detail);
        await Round(shell);
        await shell.SimilarRead;

        Assert.Equal(kept, shell.NewAgent.Similar.HasRows);
    }, Token);

    [Fact]
    public Task A_session_the_list_says_has_ended_goes_while_a_source_fails_6113() => UiThread.Run(async () =>
    {
        var shell = await OnAgents();
        var (_, second) = TwoRunning(shell);
        Serve();
        await OpenOn(shell, second.Id);
        Assert.True(shell.NewAgent.Similar.HasRows);

        ServeEnded(second.Ref, underAnotherId: null);
        await Round(shell);
        await shell.SimilarRead;

        Assert.False(shell.NewAgent.Similar.HasRows);
    }, Token);

    // a Claude record that can't be opened: the running process is listed under its process id, and its own id is listed as ended
    [Fact]
    public Task An_ended_id_whose_process_is_still_listed_keeps_its_row_6113() => UiThread.Run(async () =>
    {
        var shell = await OnAgents();
        var (_, second) = TwoRunning(shell);
        Serve();
        await OpenOn(shell, second.Id);

        ServeEnded(second.Ref, underAnotherId: "pid-1-1");
        await Round(shell);
        await shell.SimilarRead;

        Assert.Equal(second.Ref, Assert.Single(shell.NewAgent.Similar.Rows).Ref);
    }, Token);

    // a list with a failed source, in which this session is in the recently ended; its process can stay, under another id
    private void ServeEnded(string reference, string? underAnotherId)
    {
        var problems = AgentsPageFixture.Golden("sessions", "problems-source-failed")["problems"]!.DeepClone();
        var edited = AgentsPageFixture.Edited(list =>
        {
            var row = AgentsPageFixture.Row(list, reference);
            list["recentlyEnded"] = new JsonArray(new JsonObject { ["session"] = row.DeepClone(), ["endedAt"] = "2026-10-16T12:04:00Z", ["resume"] = null });
            if (underAnotherId is null)
            {
                AgentsPageFixture.Remove(list, reference);
            }
            else
            {
                row["ref"] = (string?)row["provider"] + "/" + underAnotherId;
                row["id"] = underAnotherId;
            }

            list["problems"] = problems;
        });
        _server.SessionAnswer = new RouteAnswer(HttpStatusCode.OK, edited.ToJsonString());
    }
}
