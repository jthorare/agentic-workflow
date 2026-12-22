commit 5a5854a0e797a89ddf7353f5a23f464e83c649ec
Author: jthorare <joi.thorarensen@vitalize.care>
Date:   Tue Dec 22 13:24:34 2026 -0800

    wip: takeover snapshot of feat/snd-ledger-reply-and-stage

diff --git a/tests/Aw.Sindri.Tests/Launch/CardStageLaunchTests.cs b/tests/Aw.Sindri.Tests/Launch/CardStageLaunchTests.cs
index f8b5bfb0ef..043f526b1f 100644
--- a/tests/Aw.Sindri.Tests/Launch/CardStageLaunchTests.cs
+++ b/tests/Aw.Sindri.Tests/Launch/CardStageLaunchTests.cs
@@ -49,6 +49,36 @@ public sealed class CardStageLaunchTests
         await CheckOwners(home.Path, connection, host, new Launcher(parts, stages), stages);
     }
 
+    // Why the product launcher gets no CardStageLaunches yet: nothing sends a later turn to the stage's session, so a second
+    // agent node of one bound run waits on a slot that never frees, even after the first agent exited. The follow-up that
+    // delivers turns changes this expectation and wires the check in.
+    [Fact]
+    public async Task A_second_agent_node_of_a_bound_run_has_no_way_in_yet()
+    {
+        using var home = new TempHome();
+        var clock = new FakeTimeProvider(KnownInstants.Epoch);
+        var settings = new SindriSettings(home.Path, Path.Combine(home.Path, "profile.yaml"));
+        using var database = new LedgerDatabase(settings, clock);
+        var cancellation = TestContext.Current.CancellationToken;
+        Assert.True((await database.Writable(cancellation)).IsSuccess);
+        using var connection = new SqliteConnection($"Data Source={settings.LedgerPath};Pooling=False");
+        connection.Open();
+        Seed(connection);
+        var parts = new LauncherParts(new AgentCatalog([AgentEntries.ClaudeCode]), static _ => new FakeSessionHost(), new FakeTerminalViewer(), new LauncherOptions(home.Path), clock)
+        {
+            ResolveBin = static (_, _) => ValueTask.FromResult<string?>(null),
+        };
+        var launcher = new Launcher(parts, new CardStageLaunches(database));
+        var first = Request(home.Path, "flow@1:2");
+        _ = Assert.IsType<StartedLaunch>(await launcher.Launch(first, cancellation));
+        CheckLifecycleStarted(connection, first);
+        Append(connection, "ended", "session.ended", "json_object('launchId',$launch,'reason','exit')", first);
+
+        var second = await launcher.Launch(Request(home.Path, "flow@1:2", node: "review"), cancellation);
+
+        Assert.Equal("SND-LAUNCH-020", Assert.IsType<FailedLaunch>(second).Error.Code);
+    }
+
     private static ValueTask<AgentSettings?> MoveDuringApproval(SqliteConnection connection)
     {
         Move(connection, 3, "In Progress");
@@ -83,24 +113,37 @@ public sealed class CardStageLaunchTests
         command.CommandText = "SELECT stage_id FROM card_stage_session WHERE launch_id=$launch";
         _ = command.Parameters.AddWithValue("$launch", exit.Launch.Value);
         Assert.Equal("In Progress", command.ExecuteScalar());
-        command.CommandText = "INSERT INTO events(id,type,schema_version,occurred_at,actor,tenant,ring,correlation_id,epoch,idempotency_key,payload_json) " +
-            "VALUES ('started','launch.started',1,'2026-11-01T08:00:00.0000000Z','service:host','local',0,'launch',1,'launch.outcome:'||$launch," +
-            "json_object('launchId',$launch,'sessionId','provider-1'))";
-        _ = command.ExecuteNonQuery();
+        CheckLifecycleStarted(connection, exit);
+    }
+
+    private static void CheckLifecycleStarted(SqliteConnection connection, LaunchRequest launch)
+    {
+        Append(connection, "started", "launch.started", "json_object('launchId',$launch,'sessionId','provider-1')", launch);
+        using var command = connection.CreateCommand();
         command.CommandText = "SELECT state || '/' || provider_session FROM card_stage_session WHERE launch_id=$launch";
+        _ = command.Parameters.AddWithValue("$launch", launch.Launch.Value);
         Assert.Equal("live/provider-1", command.ExecuteScalar());
     }
 
+    private static void Append(SqliteConnection connection, string id, string type, string payload, LaunchRequest launch)
+    {
+        using var command = connection.CreateCommand();
+        command.CommandText = "INSERT INTO events(id,type,schema_version,occurred_at,actor,tenant,ring,correlation_id,epoch,idempotency_key,payload_json) " +
+            $"VALUES ('{id}','{type}',1,'2026-11-01T08:00:00.0000000Z','service:host','local',0,'launch',1,'{id}:'||$launch,{payload})";
+        _ = command.Parameters.AddWithValue("$launch", launch.Launch.Value);
+        _ = command.ExecuteNonQuery();
+    }
+
     private static async Task Refused(Launcher launcher, LaunchRequest request)
     {
         var refused = Assert.IsType<FailedLaunch>(await launcher.Launch(request, TestContext.Current.CancellationToken));
         Assert.Equal("SND-CARD-409", refused.Error.Code);
     }
 
-    private static LaunchRequest Request(string home, string run)
+    private static LaunchRequest Request(string home, string run, string node = "build")
     {
-        var node = NodeRunAddress.Of(WorkflowRunId.From(run), NodeId.From("build"));
-        return A.LaunchRequest().WithLaunch(node.Launch()).InDirectory(home).Unattended(new StepArgs(Model: null, Policy: null, new StepRef("build", "agent"))).Build() with { Node = node };
+        var address = NodeRunAddress.Of(WorkflowRunId.From(run), NodeId.From(node));
+        return A.LaunchRequest().WithLaunch(address.Launch()).InDirectory(home).Unattended(new StepArgs(Model: null, Policy: null, new StepRef("build", "agent"))).Build() with { Node = address };
     }
 
     private static void Seed(SqliteConnection connection)
diff --git a/tests/Aw.Sindri.Tests/Launch/CardStageWiringTests.cs b/tests/Aw.Sindri.Tests/Launch/CardStageWiringTests.cs
new file mode 100644
index 0000000000..7196785109
--- /dev/null
+++ b/tests/Aw.Sindri.Tests/Launch/CardStageWiringTests.cs
@@ -0,0 +1,29 @@
+using Aw.Sindri.Core.Graph.Ids;
+using Aw.Sindri.Core.Launch;
+using Aw.Sindri.Host;
+using Aw.Sindri.Testing;
+using Aw.Sindri.Tests.Ledger;
+using Microsoft.Extensions.DependencyInjection;
+using Microsoft.Extensions.Time.Testing;
+
+namespace Aw.Sindri.Tests.Launch;
+
+/// <summary>Stage ownership stays off in the product launcher until something delivers later turns to the stage's session.</summary>
+public sealed class CardStageWiringTests
+{
+    [Fact, Trait("Lane", "integration")]
+    public async Task The_product_launcher_claims_no_card_stage_yet()
+    {
+        using var home = new TempHome();
+        await using var provider = Composition.Compose(new ServiceCollection(), name => name == "AW_STATE_DIR" ? home.Path : null, new FakeTimeProvider())
+            .BuildServiceProvider();
+        var launcher = provider.GetRequiredService<ILauncher>();
+        var node = NodeRunAddress.Of(WorkflowRunId.From("flow@1:1"), NodeId.From("build"));
+        var request = A.LaunchRequest().WithLaunch(node.Launch()).InDirectory(home.Path).Build() with { Agent = AgentId.From("no-such-agent"), Node = node };
+
+        var result = await launcher.Launch(request, TestContext.Current.CancellationToken);
+
+        // The stage check runs first and refuses a node whose run it can't find (SND-CARD-409); without it the launch fails on the agent.
+        Assert.False(string.Equals("SND-CARD-409", Assert.IsType<FailedLaunch>(result).Error.Code, StringComparison.Ordinal));
+    }
+}
