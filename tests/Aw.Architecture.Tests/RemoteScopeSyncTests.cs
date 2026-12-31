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
    private static readonly Type[] _types = _features.GetTypes().Where(t => !t.IsNested).ToArray();

    // These commands rely on the command chain or a domain-specific gate. A new write must opt in explicitly.
    private static readonly HashSet<string> _chain = new(StringComparer.Ordinal)
    {
        "CreateBoard", "SetBoardSettings", "SetBoardBindingState", "ArchiveBoard", "MoveBoardCard", "ReopenBoardCard",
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

    [Fact]
    public void The_scope_contains_only_catalog_actions_and_never_local_commands()
    {
        var rows = HostIntrospection.Catalog().Rows;
        var listed = Assert.IsType<HashSet<string>>(typeof(RemoteScope).GetField("_allowed", BindingFlags.NonPublic | BindingFlags.Static)?.GetValue(null));
        foreach (var name in listed)
        {
            var matches = rows.Where(r => r.Action.Value.Split(':')[0] == name).ToList();
            Assert.True(matches.Count > 0, $"{ScopeLine(name)}: {name} needs a catalog row or removal from RemoteScope.");
            // OwnerOnly also marks actions that accept the owner on a paired device.
            Assert.True(!_local.Contains(name) && !matches.Any(r => r.OwnerOnly && name is not ("SetReviewLogin" or "PostReviewFinding" or "SubmitPullReview"
                or "SetStandingInstructions" or "MergeCard" or "SwitchMate" or "MessageSession")),
                $"{ScopeLine(name)}: {name} is local. Remove it from RemoteScope and use OwnerCaller.RefusalUnlessOwner in {name}Service.");
        }
    }

    [Fact]
    public void Every_remote_write_uses_its_expected_caller_check()
    {
        foreach (var row in HostIntrospection.Catalog().Rows.Where(r => RemoteScope.Allows(r.Action)))
        {
            var name = row.Action.Value.Split(':')[0];
            if (name is "PairDevice" or "IssueSocketTicket")
            {
                continue; // Pairing and socket tickets have their own credential checks.
            }

            var serviceName = name == "FocusSession" ? "FocusRexSessionService" : name + "Service";
            var service = _types.SingleOrDefault(t => t.Name == serviceName);
            Assert.True(service is not null, $"{ScopeLine(name)}: map {name} to its service. Expected {serviceName}.");
            var calls = IlScan.CalledMethods(service);
            if (name is "FocusSession" or "FocusRexSession")
            {
                var method = name == "FocusSession" ? "HandleSession" : "HandleBlock";
                var handler = service.GetMethod(method, BindingFlags.NonPublic | BindingFlags.Instance);
                var state = handler?.GetCustomAttribute<AsyncStateMachineAttribute>()?.StateMachineType;
                Assert.True(state is not null, $"{ScopeLine(name)}: check {name} in {serviceName}.{method}.");
                calls = IlScan.CalledMethods(state);
            }

            var owner = calls.Where(m => m.DeclaringType == typeof(OwnerCaller)).Select(m => m.Name).ToHashSet(StringComparer.Ordinal);
            foreach (var local in owner.Where(m => m is nameof(OwnerCaller.Refusal) or nameof(OwnerCaller.RefusalUnlessOwner)))
            {
                Assert.Fail(
                    $"{SourceLine(service, "OwnerCaller." + local + "(")}: {name} in {serviceName} must use OwnerCaller.RefusalUnlessPaired instead of OwnerCaller.{local}.");
            }

            if (name is "MessageSession" or "MessageMate")
            {
                var wrapper = name == "MessageSession" ? "SessionChatCaller" : "MateChatCaller";
                Assert.True(calls.Any(m => m.DeclaringType?.Name == wrapper && m.Name == "Refusal")
                    && IlScan.CalledMethods(_types.Single(t => t.Name == wrapper)).Any(m => m.DeclaringType == typeof(ChatOwner) && m.Name == nameof(ChatOwner.Refusal)),
                    $"{ScopeLine(name)}: {name} in {serviceName} must use {wrapper}.Refusal and ChatOwner.Refusal.");
                continue;
            }

            if (!_chain.Contains(name))
            {
                var expected = name switch
                {
                    "SaveBoardBinding" or "MergeCard" or "ReleaseCardReply" or "CancelCardWake" or "SwitchMate" => nameof(OwnerCaller.IsPerson),
                    "SetStandingInstructions" or "SetReviewLogin" => nameof(OwnerCaller.RefusalUnlessPerson),
                    "PostReviewFinding" or "SubmitPullReview" => nameof(OwnerCaller.RefusalUnlessAppPerson),
                    _ => nameof(OwnerCaller.RefusalUnlessPaired),
                };
                Assert.True(owner.Contains(expected), $"{ScopeLine(name)}: {name} in {serviceName} must call OwnerCaller.{expected}.");
            }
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

    private static string ScopeLine(string name) => SourceLine(typeof(RemoteScope), "\"" + name + "\"");

    private static string SourceLine(Type type, string needle)
    {
        var root = Path.Combine(Solution.RepoRoot, "src", "Sindri", type.Assembly.GetName().Name!);
        var file = Directory.EnumerateFiles(root, type.Name + ".cs", SearchOption.AllDirectories).FirstOrDefault();
        if (file is null)
        {
            return type.Name + ".cs:1";
        }

        var line = Array.FindIndex(File.ReadAllLines(file), text => text.Contains(needle, StringComparison.Ordinal));
        return $"{Path.GetRelativePath(Solution.RepoRoot, file)}:{Math.Max(1, line + 1)}";
    }
}
