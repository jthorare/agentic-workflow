using System.Reflection;
using Aw.Kernel.Services;
using Aw.Kernel.Telemetry;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Features.Commands;
using Aw.Sindri.Host;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Tests.Commands.Chain;

/// <summary>The chain as Program composes it (API spec §2.1): no command can skip a decorator, and queries get validation only.</summary>
public sealed class ChainRegistrationTests : IDisposable
{
    private readonly string _stateRoot = Directory.CreateTempSubdirectory("aw-sindri-chain-test-").FullName;
    public void Dispose()
    {
        if (Directory.Exists(_stateRoot))
        {
            Directory.Delete(_stateRoot, recursive: true);
        }
    }


    [Fact, Trait("Lane", "unit")]
    public void Every_registered_command_is_wrapped_gate_audit_authorize_validate_await_views_outermost_first()
    {
        var (services, scope) = Composed();
        using (scope)
        {
            var commands = Registered(services, typeof(ICommand<>));

            Assert.NotEmpty(commands);
            Assert.All(commands.Where(static type => !IsCustomChain(type)), type => Assert.Equal(
                [typeof(CommandGate<,>), typeof(AuditingService<,>), typeof(AuthorizingService<,>), typeof(ValidatingService<,>), typeof(AwaitingViews<,>), null],
                Chain(scope.ServiceProvider.GetRequiredService(type))));
        }
    }

    private static bool IsCustomChain(Type type) =>
        IsCustomProcessChain(type) || IsWorkflowWrite(type) || IsBoardCardGateCommand(type) || IsProofGateSetup(type) || IsWorktreeWrite(type)
        || IsRemoteOff(type) || IsChatCommand(type) || IsSubmitPullReview(type) || IsModelPick(type);

    private static bool IsCustomProcessChain(Type type) =>
        IsStop(type) || IsRestart(type) || IsTestConnection(type) || IsSignInConnection(type) || IsStartSession(type);

    // A stop is audited and authorized like any command but never waits on the gate: once allowed, it cancels the holder (StoppingGate).
    [Fact, Trait("Lane", "unit")]
    public void The_stop_is_wrapped_audit_authorize_validate_then_cancels_the_gate_holder_without_waiting()
    {
        var (services, scope) = Composed();
        using (scope)
        {
            var stop = Assert.Single(Registered(services, typeof(ICommand<>)), IsStop);

            Assert.Equal(
                [typeof(AuditingService<,>), typeof(AuthorizingService<,>), typeof(ValidatingService<,>), typeof(StoppingGate<,>), typeof(AwaitingViews<,>), null],
                Chain(scope.ServiceProvider.GetRequiredService(stop)));
        }
    }

    // A restart holds the gate from its open-set check through its stop, then stops the gate like the stop does (first-run spec decision 11).
    [Fact, Trait("Lane", "unit")]
    public void The_restart_runs_the_whole_chain_inside_a_gate_that_stops_once_serve_is_stopped()
    {
        var (services, scope) = Composed();
        using (scope)
        {
            var restart = Assert.Single(Registered(services, typeof(ICommand<>)), IsRestart);

            Assert.Equal(
                [typeof(StoppingGate<,>), typeof(CommandGate<,>), typeof(AuditingService<,>), typeof(AuthorizingService<,>), typeof(ValidatingService<,>), typeof(AwaitingViews<,>), null],
                Chain(scope.ServiceProvider.GetRequiredService(restart)));
        }
    }

    // The connection test reads a secret and calls a provider (up to 15 s + the probe): holding the gate for that fails every other command with SND-API-009 (#2349). Only its status write takes the gate.
    [Fact, Trait("Lane", "unit")]
    public void The_connection_test_is_audited_and_authorized_but_does_not_hold_the_gate_while_it_probes()
    {
        var (services, scope) = Composed();
        using (scope)
        {
            var test = Assert.Single(Registered(services, typeof(ICommand<>)), IsTestConnection);

            Assert.Equal(
                [typeof(AuditingService<,>), typeof(AuthorizingService<,>), typeof(ValidatingService<,>), typeof(AwaitingViews<,>), null],
                Chain(scope.ServiceProvider.GetRequiredService(test)));
        }
    }

    // The sign-in reads the client secret and waits up to 5 min for the browser: holding the gate for that blocks every other command (#2369). Only its token write takes the gate.
    [Fact, Trait("Lane", "unit")]
    public void The_connection_sign_in_is_audited_and_authorized_but_does_not_hold_the_gate_while_it_waits()
    {
        var (services, scope) = Composed();
        using (scope)
        {
            var signIn = Assert.Single(Registered(services, typeof(ICommand<>)), IsSignInConnection);

            Assert.Equal(
                [typeof(AuditingService<,>), typeof(AuthorizingService<,>), typeof(ValidatingService<,>), typeof(AwaitingViews<,>), null],
                Chain(scope.ServiceProvider.GetRequiredService(signIn)));
        }
    }

    // A start makes a worktree, then a tmux session (up to 64 s): holding the gate that long blocks every other command. Only its ledger write takes the gate (A7, #3380).
    [Fact, Trait("Lane", "unit")]
    public void The_session_start_is_audited_and_authorized_but_does_not_hold_the_gate_while_it_starts()
    {
        var (services, scope) = Composed();
        using (scope)
        {
            var start = Assert.Single(Registered(services, typeof(ICommand<>)), IsStartSession);

            Assert.Equal(
                [typeof(AuditingService<,>), typeof(AuthorizingService<,>), typeof(ValidatingService<,>), typeof(AwaitingViews<,>), null],
                Chain(scope.ServiceProvider.GetRequiredService(start)));
        }
    }

    // A create, an edit and a replace validate the whole graph before they write, and the draft check compiles code nodes (4.3 s cold): they take the gate around the write only (#3571).
    [Fact, Trait("Lane", "unit")]
    public void The_workflow_writes_are_audited_and_authorized_but_do_not_hold_the_gate_while_they_check_the_graph() =>
        AssertUngatedCommands(IsWorkflowWrite, expectedCount: 3);

    // The Linear project sync pulls Linear issues over HTTPS and moves cards under the same per-card gate, so it is ungated too (issue 5524). Board hands-off, move, link and reopen wait on per-card ICardAutomationGate.Owner (which LinearStateMover and BoardSettler hold across Linear HTTPS / git worktree writes); holding the 5 s process-wide CommandGateLock while waiting would fail unrelated commands with SND-API-009.
    [Fact, Trait("Lane", "unit")]
    public void The_board_card_gate_writes_are_audited_and_authorized_but_do_not_hold_the_command_gate_while_waiting_on_a_card() =>
        AssertUngatedCommands(IsBoardCardGateCommand, expectedCount: 14);

    // Whoever types 'sindri remote off' or 'revoke' may have just lost a phone: neither waits behind another command, the one that phone started included (issue 5561).
    [Fact, Trait("Lane", "unit")]
    public void Remote_off_and_revoke_are_audited_and_authorized_but_do_not_wait_on_the_command_gate() =>
        AssertUngatedCommands(IsRemoteOff, expectedCount: 2);

    // It makes workflows, saves the settings and binds columns. Each of those is a command that takes the gate, so holding it here would block the first one.
    [Fact, Trait("Lane", "unit")]
    public void The_proof_gate_setup_is_audited_and_authorized_but_leaves_the_gate_to_its_steps() =>
        AssertUngatedCommands(IsProofGateSetup, expectedCount: 1);

    // A remove and a sweep wait for 'git worktree remove', which takes as long as the tree is big and is never killed on a timer (issue 5497): TrackedWorktreeRemoval takes the gate around its mark and around the record's drop only, and the remove of a session's one-off tree writes nothing under it. A create waits for 'git worktree add' and the checkout the same way (issue 5975): it takes the gate around its claim and around the record's write only.
    [Fact, Trait("Lane", "unit")]
    public void The_worktree_create_remove_and_sweep_are_audited_and_authorized_but_do_not_hold_the_gate_while_git_works() =>
        AssertUngatedCommands(IsWorktreeWrite, expectedCount: 4);

    private static bool IsWorktreeWrite(Type service) => service.GenericTypeArguments[0] == typeof(Features.CreateWorktree.CreateWorktreeRequest)
        || service.GenericTypeArguments[0] == typeof(Features.RemoveWorktree.RemoveWorktreeRequest)
        || service.GenericTypeArguments[0] == typeof(Features.SweepWorktrees.SweepWorktreesRequest)
        || service.GenericTypeArguments[0] == typeof(Features.RemoveSessionWorktree.RemoveSessionWorktreeRequest);

    // A restart starts an agent, which takes seconds, and a paired phone can ask for one; restarts wait for each other inside the service.
    [Fact, Trait("Lane", "unit")]
    public void The_mate_restart_does_not_hold_the_command_gate() => AssertUngatedCommands(IsMateRestart, expectedCount: 1);

    private static bool IsMateRestart(Type service) => service.GenericTypeArguments[0] == typeof(Features.Mate.RestartMateRequest);

    // A switch starts an agent like the restart does, and takes its turn with it inside the service (issue 5696).
    [Fact, Trait("Lane", "unit")]
    public void A_switch_of_the_mates_agent_does_not_hold_the_command_gate() => AssertUngatedCommands(IsMateSwitch, expectedCount: 1);

    private static bool IsMateSwitch(Type service) => service.GenericTypeArguments[0] == typeof(Features.Mate.SwitchMateRequest);

    // A message waits a second for the Mate's input box, and a phone sends it; messages wait for each other inside the service (issue 5668).
    [Fact, Trait("Lane", "unit")]
    public void A_message_to_the_mate_does_not_hold_the_command_gate() => AssertUngatedCommands(IsMateMessage, expectedCount: 1);

    // An ask waits inside the command for the Mate's answer (up to AskMateRequest.MaxTimeoutSeconds): holding the gate would block every other command, the answer included. Asks take turns on MateAskGate (issue 6109).
    [Fact, Trait("Lane", "unit")]
    public void An_ask_to_the_mate_does_not_hold_the_command_gate_while_it_waits() => AssertUngatedCommands(IsMateAsk, expectedCount: 1);

    private static bool IsMateAsk(Type service) => service.GenericTypeArguments[0] == typeof(Features.Mate.AskMateRequest);

    // A message waits for the session's input box, and a phone sends it; messages wait for each other inside the service (issue 7040).
    [Fact, Trait("Lane", "unit")]
    public void A_message_to_a_session_does_not_hold_the_command_gate() => AssertUngatedCommands(IsSessionMessage, expectedCount: 1);

    // Submitting a pull request review calls GitHub over HTTPS and serializes per-marker inside ReviewTurns, so it never holds the 5 s command gate (iOS parity D4).
    [Fact, Trait("Lane", "unit")]
    public void Pull_review_submission_does_not_hold_the_command_gate_while_calling_the_forge() => AssertUngatedCommands(IsSubmitPullReview, expectedCount: 1);

    // A pick asks the agent's own command for its models, which takes up to 10 s (issue 5696); the write is one file.
    [Fact, Trait("Lane", "unit")]
    public void A_model_pick_does_not_hold_the_command_gate() => AssertUngatedCommands(IsModelPick, expectedCount: 1);

    private static bool IsModelPick(Type service) => service.GenericTypeArguments[0] == typeof(Features.PickSessionModel.PickSessionModelRequest);

    private static bool IsSubmitPullReview(Type service) => service.GenericTypeArguments[0] == typeof(Features.SubmitPullReview.SubmitPullReviewRequest);

    private static bool IsSessionMessage(Type service) => service.GenericTypeArguments[0] == typeof(Features.SessionChat.MessageSessionRequest);

    private static bool IsChatCommand(Type service) => IsMateRestart(service) || IsMateSwitch(service) || IsMateMessage(service) || IsMateAsk(service) || IsSessionMessage(service);

    private static bool IsMateMessage(Type service) => service.GenericTypeArguments[0] == typeof(Features.Mate.MessageMateRequest);

    private void AssertUngatedCommands(Func<Type, bool> match, int expectedCount)
    {
        var (services, scope) = Composed();
        using (scope)
        {
            var writes = Registered(services, typeof(ICommand<>)).Where(match).ToList();

            Assert.Equal(expectedCount, writes.Count);
            Assert.All(writes, type => Assert.Equal(
                [typeof(AuditingService<,>), typeof(AuthorizingService<,>), typeof(ValidatingService<,>), typeof(AwaitingViews<,>), null],
                Chain(scope.ServiceProvider.GetRequiredService(type))));
        }
    }

    private static readonly HashSet<Type> _boardCardGateCommands =
    [
        typeof(Features.Boards.SetBoardCardHandsOffRequest),
        typeof(Features.Boards.SetBoardCardDetailsRequest),
        typeof(Features.Boards.MoveBoardCardRequest),
        typeof(Features.Boards.FinishColumnSkillRequest),   // why: it moves the card and sends its agent the next column's skill, like a move (#7006)
        typeof(Features.Boards.LinkBoardCardRequest),
        typeof(Features.Boards.ReopenBoardCardRequest),
        typeof(Features.Boards.ArchiveBoardCardRequest),
        typeof(Features.Boards.ReplyToCardRequest),
        typeof(Features.Boards.ReleaseCardReplyRequest),
        typeof(Features.Boards.SyncBoardLinearRequest),
        typeof(Features.Boards.UpsertBoardCardRequest),
        typeof(Features.Boards.FixProofs.IngestProofPackRequest),
        typeof(Features.Boards.FixProofs.SetCardProofPolicyRequest),
        typeof(Features.Boards.FixProofs.AcceptProofBaselineRequest),
    ];

    private static bool IsProofGateSetup(Type service) => service.GenericTypeArguments[0] == typeof(Features.Boards.EnableBoardProofGateRequest);

    private static bool IsBoardCardGateCommand(Type service) => _boardCardGateCommands.Contains(service.GenericTypeArguments[0]);

    private static bool IsRemoteOff(Type service) => service.GenericTypeArguments[0] == typeof(Features.RemoteAccess.TurnRemoteOffRequest)
        || service.GenericTypeArguments[0] == typeof(Features.RemoteAccess.RevokeDeviceRequest);

    private static bool IsWorkflowWrite(Type service) => service.GenericTypeArguments[0] == typeof(Features.CreateWorkflow.CreateWorkflowRequest)
        || service.GenericTypeArguments[0] == typeof(Features.ApplyWorkflowOps.ApplyWorkflowOpsRequest)
        || service.GenericTypeArguments[0] == typeof(Features.ReplaceWorkflow.ReplaceWorkflowRequest);

    private static bool IsStartSession(Type service) => service.GenericTypeArguments[0] == typeof(Features.StartSession.StartSessionRequest);

    private static bool IsRestart(Type service) => service.GenericTypeArguments[0] == typeof(Features.RestartProcess.RestartProcessRequest);

    private static bool IsStop(Type service) => service.GenericTypeArguments[0] == typeof(Features.StopProcess.StopProcessRequest);

    private static bool IsTestConnection(Type service) => service.GenericTypeArguments[0] == typeof(Features.TestConnection.TestConnectionRequest);

    private static bool IsSignInConnection(Type service) => service.GenericTypeArguments[0] == typeof(Features.AddConnection.SignInConnectionRequest);

    [Fact, Trait("Lane", "unit")]
    public void Every_registered_command_has_a_validator()
    {
        var (services, scope) = Composed();
        using (scope)
        {
            Assert.All(Registered(services, typeof(ICommand<>)), type =>
                Assert.NotNull(scope.ServiceProvider.GetService(typeof(IValidator<>).MakeGenericType(type.GenericTypeArguments[0]))));
        }
    }

    [Fact, Trait("Lane", "unit")]
    public void Queries_are_wrapped_in_validation_only()
    {
        var (services, scope) = Composed();
        using (scope)
        {
            var queries = Registered(services, typeof(IQuery<>));

            Assert.NotEmpty(queries);
            Assert.All(queries, type => Assert.Equal([typeof(QuerySpan<,>), typeof(ValidatingService<,>), null],
                Chain(scope.ServiceProvider.GetRequiredService(type))));
        }
    }

    /// <summary>The IService&lt;TRequest, _&gt; registrations whose request implements <paramref name="marker"/>.</summary>
    private static List<Type> Registered(IServiceCollection services, Type marker) =>
        [.. services.Select(d => d.ServiceType)
            .Where(t => t.IsGenericType && t.GetGenericTypeDefinition() == typeof(IService<,>)
                && t.GenericTypeArguments[0].GetInterfaces().Any(i => i.IsGenericType && i.GetGenericTypeDefinition() == marker))
            .Distinct()];

    /// <summary>The decorators from the outside in, then null for the handler itself.</summary>
    private static List<Type?> Chain(object service)
    {
        var chain = new List<Type?>();
        for (var current = service; current is not null; current = Inner(current))
        {
            chain.Add(IsDecorator(current) ? current.GetType().GetGenericTypeDefinition() : null);
            if (!IsDecorator(current))
            {
                break;
            }
        }

        return chain;
    }

    private static bool IsDecorator(object service)
    {
        for (var type = service.GetType().BaseType; type is not null; type = type.BaseType)
        {
            if (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(Decorated<,>))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Decorated's protected Inner (the Kernel's ValidatingService has no Next).</summary>
    private static object? Inner(object service) =>
        IsDecorator(service)
            ? service.GetType().GetProperty("Inner", BindingFlags.Instance | BindingFlags.NonPublic)?.GetValue(service)
            : null;

    private (IServiceCollection Services, IServiceScope Scope) Composed()
    {
        var services = Composition.Compose(new ServiceCollection(),
            name => name == "AW_STATE_DIR" ? _stateRoot : null, new FakeTimeProvider());
        var provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });
        _ = provider.GetRequiredService<TelemetryRuntime>();
        return (services, new OwningScope(provider));
    }

    /// <summary>A scope that disposes its provider with it.</summary>
    private sealed class OwningScope(ServiceProvider provider) : IServiceScope
    {
        private readonly IServiceScope _scope = provider.CreateScope();

        public IServiceProvider ServiceProvider => _scope.ServiceProvider;

        public void Dispose()
        {
            _scope.Dispose();
            provider.Dispose();
        }
    }
}
