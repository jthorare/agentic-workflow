using System.Globalization;
using System.Reflection;
using System.Runtime.CompilerServices;
using Aw.Architecture.Tests.Rules;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Remote;

namespace Aw.Architecture.Tests;

[Trait("Lane", "integration")]
public sealed class RemoteScopeSyncTests
{
    private static readonly Assembly _features = Assembly.Load("Aw.Sindri.Features");
    private static readonly Type[] _types = [.. _features.GetTypes().Where(t => !t.IsNested)];

    // These commands rely on the command chain or a domain-specific gate. A new write must opt in explicitly.
    private static readonly HashSet<string> _chain = new(StringComparer.Ordinal)
    {
        "CreateBoard", "SetBoardBindingState", "ArchiveBoard", "MoveBoardCard", "ReopenBoardCard",
        "UpsertBoardCard", "LinkBoardCard", "SetBoardCardDetails", "ArchiveBoardCard", "SetBoardCardHandsOff", "SyncBoardLinear",
        "ReplyToCard", "Decide", "AnswerQuestion", "WakeCardAgent", "RestartMate", "AnswerMateAsk", "AttachProject",
        "ChangeProject", "DetachProject", "HideProject", "SendReviewFix", "ChangeLinearIssue", "CommentLinearIssue", "CreateLinearIssue",
    };

    private static readonly HashSet<string> _local = new(StringComparer.Ordinal)
    {
        "StartWorkshop", "StopWorkshop", "MintPairCode", "RevokeDevice", "TurnRemoteOn", "TurnRemoteOff",
        "StopProcess", "RestartProcess", "SetProfileKey", "SaveProfile", "AddRepo", "RemoveRepo", "SetConnection",
        "AddConnection", "SignInConnection", "ReplaceConnectionKey", "TestConnection", "RenameConnection", "SaveLinearConnection",
        "RemoveLinearWriteKey", "ConnectAccount", "DisconnectAccount", "SkipSetupStep", "InitProfile", "ValidateProfile",
        "RerunWorkflowRun", "ArmWorkflowTimer", "MarkWorkflowRunSeen", "ApproveWorkshop", "WriteWorkshopDraft",
        "RemoveConnection", "RunWorkflow", "ResumeWorkflow", "CancelWorkflowRun", "RegisterMcp", "PushSandbox",
        "RunReviewAction", "SetBoardMergePermission", "SetCardMergePermission", "AddTodo",
    };

    // Some catalog rows mark the owner on a paired device as OwnerOnly too.
    private static readonly Dictionary<string, string> _person = new(StringComparer.Ordinal)
    {
        ["SaveBoardBinding"] = nameof(OwnerCaller.IsPerson),
        ["MergeCard"] = nameof(OwnerCaller.IsPerson),
        ["ReleaseCardReply"] = nameof(OwnerCaller.IsPerson),
        ["CancelCardWake"] = nameof(OwnerCaller.IsPerson),
        ["SwitchMate"] = nameof(OwnerCaller.IsPerson),
        ["AcceptProofBaseline"] = nameof(OwnerCaller.RefusalUnlessPerson),
        ["SetStandingInstructions"] = nameof(OwnerCaller.RefusalUnlessPerson),
        ["SetReviewLogin"] = nameof(OwnerCaller.RefusalUnlessPerson),
        ["PostReviewFinding"] = nameof(OwnerCaller.RefusalUnlessAppPerson),
        ["SubmitPullReview"] = nameof(OwnerCaller.RefusalUnlessAppPerson),
    };

    private static readonly Dictionary<string, string> _chat = new(StringComparer.Ordinal)
    {
        ["MessageSession"] = "SessionChatCaller",
        ["MessageMate"] = "MateChatCaller",
    };

    private static readonly Dictionary<string, string> _focus = new(StringComparer.Ordinal)
    {
        ["FocusSession"] = "HandleSession",
        ["FocusRexSession"] = "HandleBlock",
    };

    // These OwnerOnly writes take the device ID from the paired caller, never from the request.
    private static bool IsPushAddress(string name) =>
        string.Equals(name, "SetPushAddress", StringComparison.Ordinal) || string.Equals(name, "ClearPushAddress", StringComparison.Ordinal);

    [Fact]
    public void The_scope_contains_only_catalog_actions_and_never_local_commands()
    {
        var rows = HostIntrospection.Catalog().Rows.ToLookup(r => r.Action.Value.Split(':')[0], StringComparer.Ordinal);
        var listed = Assert.IsType<HashSet<string>>(typeof(RemoteScope).GetField("_allowed", BindingFlags.NonPublic | BindingFlags.Static)?.GetValue(null));
        foreach (var name in listed)
        {
            Assert.True(rows.Contains(name), $"{ScopeLine(name)}: {name} needs a catalog row or removal from RemoteScope.");
            var localOwner = rows[name].Any(r => r.OwnerOnly) && !_person.ContainsKey(name) && !_chat.ContainsKey(name) && !IsPushAddress(name);
            Assert.False(_local.Contains(name) || localOwner,
                $"{ScopeLine(name)}: {name} is local. Remove it from RemoteScope and use OwnerCaller.RefusalUnlessOwner in {name}Service.");
        }
    }

    [Fact]
    public void Every_remote_write_uses_its_expected_caller_check()
    {
        foreach (var row in HostIntrospection.Catalog().Rows.Where(r => RemoteScope.Allows(r.Action)))
        {
            var name = row.Action.Value.Split(':')[0];
            if (string.Equals(name, "PairDevice", StringComparison.Ordinal) || string.Equals(name, "IssueSocketTicket", StringComparison.Ordinal))
            {
                continue; // Pairing and socket tickets have their own credential checks.
            }

            var serviceName = _focus.ContainsKey(name) ? "FocusRexSessionService" : name + "Service";
            var service = _types.SingleOrDefault(t => t.Name == serviceName);
            Assert.True(service is not null, $"{ScopeLine(name)}: map {name} to its service. Expected {serviceName}.");
            var calls = Calls(name, service);
            CheckOwner(name, service, calls);
            if (_chat.TryGetValue(name, out var wrapper))
            {
                Assert.True(CallsMethod(calls, wrapper, "Refusal")
                    && IlScan.CalledMethods(_types.Single(t => t.Name == wrapper)).Any(m => m.DeclaringType == typeof(ChatOwner) && m.Name == nameof(ChatOwner.Refusal)),
                    $"{ScopeLine(name)}: {name} in {serviceName} must use {wrapper}.Refusal and ChatOwner.Refusal.");
            }
        }
    }

    private static IReadOnlySet<MethodBase> Calls(string name, Type service)
    {
        if (!_focus.TryGetValue(name, out var method))
        {
            return IlScan.CalledMethods(service);
        }

        // Checking the whole service would let the block check mask a missing session check.
        var handler = service.GetMethod(method, BindingFlags.NonPublic | BindingFlags.Instance);
        var state = handler?.GetCustomAttribute<AsyncStateMachineAttribute>()?.StateMachineType;
        Assert.True(state is not null, $"{ScopeLine(name)}: check {name} in {service.Name}.{method}.");
        return IlScan.CalledMethods(state);
    }

    private static bool CallsMethod(IReadOnlySet<MethodBase> calls, string type, string method) =>
        calls.Any(m => m.DeclaringType?.Name == type && m.Name == method);

    private static void CheckOwner(string name, Type service, IReadOnlySet<MethodBase> calls)
    {
        var owner = calls.Where(m => m.DeclaringType == typeof(OwnerCaller)).Select(m => m.Name).ToHashSet(StringComparer.Ordinal);
        // BoardColumnBindingTests checks that only the proof fields require the owner at the computer.
        if (string.Equals(name, "SetBoardSettings", StringComparison.Ordinal))
        {
            Assert.True(owner.SetEquals([nameof(OwnerCaller.RefusalUnlessOwner)])
                && CallsMethod(calls, "BoardCardCalls", "Caller"),
                $"{ScopeLine(name)}: {service.Name} must use BoardCardCalls.Caller and reserve OwnerCaller.RefusalUnlessOwner for proof settings.");
            return;
        }

        var expected = _person.GetValueOrDefault(name, nameof(OwnerCaller.RefusalUnlessPaired));
        foreach (var local in owner.Intersect([nameof(OwnerCaller.Refusal), nameof(OwnerCaller.RefusalUnlessOwner)], StringComparer.Ordinal))
        {
            Assert.Fail($"{SourceLine(service, "OwnerCaller." + local + "(")}: {name} in {service.Name} must use OwnerCaller.{expected} instead of OwnerCaller.{local}.");
        }

        if (IsPushAddress(name))
        {
            Assert.True(CallsMethod(calls, "PushCaller", "Device"),
                $"{ScopeLine(name)}: {name} in {service.Name} must call PushCaller.Device.");
        }
        else if (!_chain.Contains(name) && !_chat.ContainsKey(name))
        {
            Assert.True(owner.Contains(expected), $"{ScopeLine(name)}: {name} in {service.Name} must call OwnerCaller.{expected}.");
        }
    }

    [Fact]
    public void Every_paired_check_has_a_remote_command_or_read()
    {
        foreach (var type in _types)
        {
            if (!IlScan.CalledMethods(type).Any(m => m.DeclaringType == typeof(OwnerCaller) && m.Name == nameof(OwnerCaller.RefusalUnlessPaired)))
            {
                continue;
            }

            var name = type.Name.EndsWith("Service", StringComparison.Ordinal) ? type.Name[..^7] : type.Name;
            var open = name == "GetLiveLinearProject"
                ? RemoteScope.AllowsRead("/sindri/linear/projects/{project}")
                : RemoteScope.Allows(ActionId.From(name));
            Assert.True(open, $"{SourceLine(type, "OwnerCaller.RefusalUnlessPaired(")}: {name} in {type.Name} is local. Use OwnerCaller.RefusalUnlessOwner.");
        }

        Assert.True(RemoteScope.Allows(ActionId.From("FocusSession")), "FocusRexSessionService.HandleSession needs FocusSession in RemoteScope.");
    }

    private static readonly string[] _scope = File.ReadAllLines(Path.Combine(Solution.RepoRoot, "src/Sindri/Aw.Sindri.Core/Remote/RemoteScope.cs"));

    private static string ScopeLine(string name) =>
        string.Create(CultureInfo.InvariantCulture, $"RemoteScope.cs:{Array.FindIndex(_scope, line => line.Contains("\"" + name + "\"", StringComparison.Ordinal)) + 1}");

    private static string SourceLine(Type type, string needle)
    {
        var root = Path.Combine(Solution.RepoRoot, "src", "Sindri", type.Assembly.GetName().Name!);
        var file = Directory.EnumerateFiles(root, type.Name + ".cs", SearchOption.AllDirectories).FirstOrDefault();
        if (file is null)
        {
            return type.Name + ".cs:1";
        }

        var line = Array.FindIndex(File.ReadAllLines(file), text => text.Contains(needle, StringComparison.Ordinal));
        return string.Create(CultureInfo.InvariantCulture, $"{Path.GetRelativePath(Solution.RepoRoot, file)}:{Math.Max(1, line + 1)}");
    }
}
