using System.Net;
using System.Text.Json;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.FixProofs;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Lease;
using Aw.Sindri.Core.Ledger;
using Aw.Sindri.Tests.ApiGoldens;
using Aw.Sindri.Tests.Jobs;
using Microsoft.Extensions.DependencyInjection;
using static Aw.Sindri.Tests.Callers.CallerRequests;

namespace Aw.Sindri.Tests.Boards;

/// <summary>GET /sindri/boards/{board}/numbers as shipped: a session reads names fenced, 'public=1' holds no name, and any other value of 'public' but 0 is refused.</summary>
public sealed class BoardNumbersRouteTests
{
    private const string Board = "Attack board name";
    private const string Title = "Attack card title";
    private const string Flow = "secretflow";
    private const string Step = "secretstep";
    private const string Fence = """<untrusted source="sindri:board">""";

    [Fact(Timeout = 120_000), Trait("Lane", "integration")]
    public async Task The_shipped_numbers_route_fences_names_for_a_session_and_leaves_them_out_of_the_public_form()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var host = await GoldenHost.Start(temporary: true, ct);
        await ViewScenarios.Approve(host, ct);
        await ViewScenarios.CatchUp(host, ct);
        var human = Human(host.Token.Value);
        var board = await Id(host, "/sindri/boards", $$"""{"name":"{{Board}}"}""", "board", human, ct);
        var card = await Id(host, "/sindri/board-cards", $$"""{"board":"{{board}}","title":"{{Title}}","linearIssue":"11111111-2222-3333-4444-555555555555"}""", "card", human, ct);
        await Run(host, card, "1", kind: "board_binding", ct);
        await Run(host, card, "2", kind: "rerun", ct);
        var route = $"/sindri/boards/{board}/numbers";

        using (AsSession())
        {
            var read = await host.Http.Ask(Get(route, Human(host.Token.Value)));
            Assert.Equal(HttpStatusCode.OK, read.Status);
            using var doc = JsonDocument.Parse(read.Body);
            var numbers = doc.RootElement.GetProperty("numbers");
            var rescued = numbers.GetProperty("rescues").GetProperty("named")[0];
            var repeated = numbers.GetProperty("repeats").GetProperty("named")[0];
            foreach (var name in (JsonElement[])[doc.RootElement.GetProperty("board"), rescued.GetProperty("title"), repeated.GetProperty("workflow"), repeated.GetProperty("step")])
            {
                Assert.StartsWith(Fence, name.GetString(), StringComparison.Ordinal);
            }
        }

        var numbersOnly = await host.Http.Ask(Get(route + "?public=1", human));
        Assert.Equal(HttpStatusCode.OK, numbersOnly.Status);
        foreach (var name in (string[])[Board, Title, Flow, Step])
        {
            Assert.DoesNotContain(name, numbersOnly.Body, StringComparison.Ordinal);
        }

        var named = await host.Http.Ask(Get(route + "?public=0", human));
        Assert.Contains(Title, named.Body, StringComparison.Ordinal);

        var refused = await host.Http.Ask(Get(route + "?public=true", human));
        Assert.Contains("SND-CLI-003", refused.Body, StringComparison.Ordinal);
        Assert.DoesNotContain(Title, refused.Body, StringComparison.Ordinal);
    }

    [Fact(Timeout = 60_000), Trait("Lane", "integration")]
    public async Task Proof_comparisons_are_fenced_on_all_session_reads_and_absent_from_public_numbers()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var host = await JobHost.Start(ct, pump: false);
        await ViewScenarios.Approve(host, ct);
        await ViewScenarios.CatchUp(host, ct);
        var human = Human(host.Token.Value);
        var board = await Id(host, "/sindri/boards", """{"name":"Proofs"}""", "board", human, ct);
        var id = await Id(host, "/sindri/board-cards", $$"""{"board":"{{board}}","title":"Proof","column":"In Progress"}""", "card", human, ct);
        var card = BoardCardId.From(id);
        var outcome = new ProofOutcome("Smaller", "Size", "65.8", "9.4", "-86%", "pack.json", ProofOutcomeKind.Objective, Unit: "KB");
        var check = FrozenProofCheck.Of(card, "{}", DateTimeOffset.UnixEpoch, "owner");
        var store = host.App.Services.GetRequiredService<IProofStore>();
        _ = (await store.Freeze(check, ct)).Value;
        ProofRun[] runs = [.. Enumerable.Range(1, 3).SelectMany(n => new[] { new ProofRun(ProofSide.Old, n, ProofAnswer.Failed, "miss"), new ProofRun(ProofSide.New, n, ProofAnswer.Passed, Reason: null) })];
        var proof = new FixProof(card, check.Hash, "old", "new", DateTimeOffset.UnixEpoch, ProofVerdict.Fixed, "fixed", runs, []) { Outcomes = [outcome] };
        _ = (await store.Add(proof, new Dictionary<ProofSide, ReadOnlyMemory<byte>>(), ct)).Value;
        var pending = new BoardCardProofRecorded(card, BoardId.From(board), proof.Kind, "new", check.Hash,
            proof.Verdict, outcome, 1, 1, HasPictures: false, outcome.EvidenceRef, "sindri:test",
            NeedsSubjectiveSignoff: true, SubjectiveApprovedBy: null, SubjectiveApprovedAt: null, "host:sindri");
        var route = $"/sindri/boards/{board}";
        await ApproveAndCheckPending(host, pending, route, ct);
        var boards = await Read(host, route);
        var numbers = await Read(host, route + "/numbers");
        var counts = numbers.GetProperty("numbers").GetProperty("proofs");
        Assert.Equal(0, counts.GetProperty("subjectivePending").GetInt32());
        Assert.Equal(1, counts.GetProperty("proven").GetInt32());
        var detail = $"/sindri/board-cards/{id}";
        var single = await Read(host, detail);
        var history = await Read(host, detail + "/proof");
        AssertFenced(boards.GetProperty("board").GetProperty("cards")[0].GetProperty("card").GetProperty("proofSummary").GetProperty("primaryOutcome"));
        AssertFenced(numbers.GetProperty("numbers").GetProperty("proofs").GetProperty("topOutcomes")[0]);
        AssertFenced(single.GetProperty("card").GetProperty("proofSummary").GetProperty("primaryOutcome"));
        AssertFenced(history.GetProperty("proof").GetProperty("outcomes")[0]);
        var totals = await Read(host, route + "/numbers?public=1");
        Assert.False(totals.GetProperty("numbers").GetProperty("proofs").TryGetProperty("topOutcomes", out _));
    }

    private static async Task ApproveAndCheckPending(GoldenHost host, BoardCardProofRecorded pending, string route, CancellationToken ct)
    {
        await ViewScenarios.Append(host, EventTypes.BoardCardProofRecorded, pending, "pending", ct);
        await ViewScenarios.CatchUp(host, ct);
        var waiting = (await Read(host, route + "/numbers")).GetProperty("numbers").GetProperty("proofs");
        Assert.Equal(1, waiting.GetProperty("subjectivePending").GetInt32());
        Assert.Equal(1, waiting.GetProperty("unproven").GetInt32());
        Assert.Equal(0, waiting.GetProperty("proven").GetInt32());
        Assert.Equal(0, waiting.GetProperty("topOutcomes").GetArrayLength());

        var approved = pending with { NeedsSubjectiveSignoff = false, SubjectiveApprovedBy = "owner", SubjectiveApprovedAt = DateTimeOffset.UnixEpoch };
        await ViewScenarios.Append(host, EventTypes.BoardCardProofRecorded, approved, "proof", ct);
        await ViewScenarios.CatchUp(host, ct);
    }

    private static async Task<JsonElement> Read(GoldenHost host, string path)
    {
        var response = await host.Http.Ask(Get(path, ItemScenarios.Session("demo")));
        Assert.True(response.Status == HttpStatusCode.OK, $"{path} returned {response.Status} {response.Body}");
        using var doc = JsonDocument.Parse(response.Body);
        return doc.RootElement.Clone();
    }

    private static void AssertFenced(JsonElement outcome)
    {
        foreach (var (name, word) in new[] { ("headline", "Smaller"), ("metric", "Size"), ("before", "65.8"), ("after", "9.4"), ("delta", "-86%"), ("evidenceRef", "pack.json"), ("unit", "KB") })
        {
            Assert.Equal(Fence + word + "</untrusted>", outcome.GetProperty(name).GetString());
        }
    }

    private static async Task<string> Id(GoldenHost host, string path, string body, string of, (string Name, string Value)[] caller, CancellationToken ct)
    {
        var made = await host.Http.Ask(Post(path, body, caller));
        Assert.Equal(HttpStatusCode.OK, made.Status);
        await ViewScenarios.CatchUp(host, ct);
        using var doc = JsonDocument.Parse(made.Body);
        return doc.RootElement.GetProperty(of).GetProperty("id").GetString()!;
    }

    // a run of the card that reaches one step, recorded as the engine records it
    private static async Task Run(GoldenHost host, string card, string occurrence, string kind, CancellationToken ct)
    {
        var run = WorkflowRunId.From($"{Flow}@1:{occurrence}");
        var trigger = $$"""{"kind":"{{kind}}","by":"human:cli","payload":{"cardId":"{{card}}"} }""";
        await Record(host, EventTypes.WorkflowRunStarted, new WorkflowRunStartedPayload(run, WorkflowId.From("WF-" + new string('a', 32)), 1, trigger, "service:workflow", WorkflowRunMode.Live), "start:" + occurrence, ct);
        await Record(host, EventTypes.WorkflowNodeStarted, new WorkflowNodeStartedPayload(run, NodeId.From(Step), 0, "service:workflow"), "step:" + occurrence, ct);
    }

    private static async Task Record<TPayload>(GoldenHost host, string type, TPayload payload, string key, CancellationToken ct)
    {
        var services = host.App.Services;
        var entry = services.GetRequiredService<EventFactory>().Entry(type, payload, "w15:" + key);
        var appended = await services.GetRequiredService<ILedgerStore>().Append(entry, services.GetRequiredService<HeldLease>().Current!, ct);
        Assert.True(appended.IsSuccess, appended.IsError ? appended.Error.ToString() : null);
    }
}
