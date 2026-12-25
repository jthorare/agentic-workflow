using System.Text.Json.Nodes;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.Navigation;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.Tests.Views;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Agents;

namespace Aw.Sindri.Ui.Frames.Tests.Views;

/// <summary>Focus dispatch is conditional on both the session host and the command catalog (#2811).</summary>
[Lane(TestLane.Integration)]
[Collection(HeadlessWindows.Name)]
public sealed class AgentsFocusTerminalTests : FrameHost
{
    [Theory]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public Task Only_a_supported_terminal_and_ready_catalog_can_dispatch_focus(bool supported, bool ready) => OnUi(async () =>
    {
        const string reference = "codex/bbbbbbbb-0000-4000-8000-000000000002";
        var answer = RouteAnswer.Api("sessions-id", "codex-hook");
        var body = JsonNode.Parse(answer.Body)!; // why: the fixture contains the session
        body["session"]!["focus"] = new JsonObject { ["possible"] = supported, ["method"] = supported ? "fake" : "none", ["why"] = supported ? null : "not-built" }; // why: guaranteed by the fixture
        Server.SessionOneBody = (_, _) => answer with { Body = body.ToJsonString() };
        if (!ready)
        {
            var catalog = JsonNode.Parse(Server.Catalog.Body)!;
            catalog["rows"]!.AsArray().First(c => string.Equals(c?["action"]?.GetValue<string>(), "FocusSession", StringComparison.Ordinal))!["ui"] = "pending:CO-4a";
            Server.Catalog = Server.Catalog with { Body = catalog.ToJsonString() };
        }

        var (window, shell) = await Connected(width: 1000, height: 1000);
        var sent = new List<string>();
        shell.AgentSheet.SetFocusSender((target, _) =>
        {
            sent.Add(target);
            return Task.FromResult<Result<CommandAcceptedView>>(new CommandAcceptedView("focus", 1));
        });
        shell.GoTo(PageId.Agents);
        Settle(window);
        shell.Agents.RequestOpen(new SessionOpenRequestedEventArgs(new DeepLink(DeepLinkKind.Session, reference)));
        await Until(window, () => shell.IsSheetShown && !shell.AgentSheet.IsLoading);
        Settle(window);

        Assert.Equal(FramePhase.Shown, shell.AgentSheet.Phase);
        var button = Named<Button>(window, "SessionFocus");
        Assert.Equal("Focus terminal", button.Content);
        Assert.Equal(supported && ready, button.IsEffectivelyVisible);
        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Assert.Equal(supported && ready ? reference : string.Empty, string.Join(',', sent));
    });
}
