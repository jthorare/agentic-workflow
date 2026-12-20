using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text.Json.Nodes;
using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Auth;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Remote;
using Aw.Sindri.Testing.Workflow;
using Aw.Sindri.Tests.Callers;
using Aw.Sindri.Tests.Graph.Blocks;
using Aw.Sindri.Tests.Ledger;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Aw.Sindri.Tests.Remote;

/// <summary>The owner approves a high-risk command on a paired phone: the answer goes in over the remote port, and the command that waits for it runs.</summary>
[Lane(TestLane.Integration)]
public sealed class RemoteApprovalTests
{
    [Fact(Timeout = 60_000)]
    public async Task A_paired_devices_yes_lets_the_high_risk_command_run()
    {
        var ct = TestContext.Current.CancellationToken;
        using var home = new TempHome();
        var port = FreePort();
        var answerer = new FakeGraphRunAnswerer();
        await using var app = await CallerHost.Start(n => n switch { "AW_SINDRI_HOME" => home.Path, RemotePorts.Variable => port.ToString(CultureInfo.InvariantCulture), _ => null }, new HumanToken("token-of-this-start"),
            more: services => _ = services.Replace(ServiceDescriptor.Singleton<IGraphRunAnswerer>(answerer)));
        Assert.True((await app.Services.GetRequiredService<IRemoteListener>().Open(ct)).IsSuccess);
        var store = app.Services.GetRequiredService<IPairedDeviceStore>();
        _ = (await store.Mint(RemoteSecrets.Hash("test-code"), RemoteSecrets.CodeLife, ct)).Value;
        _ = (await store.Pair(RemoteSecrets.Hash("test-code"), RemoteSecrets.Hash("test-credential-of-this-host"), "phone", ct)).Value;
        var run = WorkflowRunId.Of(WorkflowSlug.From("deploy"), 1, 1);
        _ = (await app.Services.GetRequiredService<IWorkflowRunStore>().Insert(new WorkflowRun(run, WorkflowId.From("WF-00000000000000000000000000000001"), 1, "{\"kind\":\"manual\"}",
            WorkflowRunStatus.Running, Outputs: null, Error: null, ItemId: null, KnownInstants.Epoch, EndedAt: null), ct)).Value;
        using var phone = new HttpClient { BaseAddress = new Uri(string.Create(CultureInfo.InvariantCulture, $"http://127.0.0.1:{port}")), Timeout = TimeSpan.FromSeconds(15) };

        var answered = await phone.Ask(CallerRequests.Post($"/sindri/workflow-runs/{Uri.EscapeDataString(run.Value)}/nodes/ask/answer", "{\"text\":\"approve\"}", RemoteHost.Bearer("test-credential-of-this-host")));

        Assert.Equal(HttpStatusCode.OK, answered.Status);
        var given = Assert.Single(answerer.Answers);
        var commands = new CountingCommands();
        var config = new JsonObject { ["command"] = new JsonArray("terraform", "apply"), ["cwd"] = "/work/infra", ["risk"] = "high", ["approvalNode"] = "ask" };
        var gate = await new CommandGateBlock(commands).Execute(BlockFakes.Context(config, new(StringComparer.Ordinal) { ["ask.answeredBy"] = given.By, ["ask.answer"] = given.Text }), ct);
        Assert.Equal(["succeeded"], gate.Value.Taken, StringComparer.Ordinal);
        Assert.Equal(1, commands.Runs);
    }

    private static int FreePort()
    {
        using var probe = new TcpListener(IPAddress.Loopback, 0);
        probe.Start();
        return ((IPEndPoint)probe.LocalEndpoint).Port;
    }

    private sealed class CountingCommands : ICommandGatePort
    {
        public int Runs { get; private set; }

        public ValueTask<Result<CommandGateRun>> Run(CommandGateAsk ask, CancellationToken cancellationToken)
        {
            Runs++;
            return ValueTask.FromResult<Result<CommandGateRun>>(new CommandGateRun(0, string.Empty, string.Empty));
        }
    }
}
