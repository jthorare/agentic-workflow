using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Automation.Provider;
using Avalonia.Input;
using Aw.Sindri.Ui.Testing;

namespace Aw.Sindri.Ui.Tests.Home;

/// <summary>What a screen reader gets of a group head (issue 7234): the head is an element, its state is in its name alone, and a fold under the focus is told.</summary>
public sealed partial class HomeRowsPageTests
{
    private static List<string?> Told(AutomationPeer peer)
    {
        var told = new List<string?>();
        peer.PropertyChanged += (_, e) =>
        {
            if (e.Property == AutomationElementIdentifiers.NameProperty)
            {
                told.Add(e.NewValue as string);
            }
        };
        return told;
    }

    [Fact]
    public Task A_head_is_one_element_that_says_its_state_once() => OnUi(() =>
    {
        var (page, _) = Show(HomePages.Of(HomePages.Row("a"), Moving("m")), HomePages.Now);

        var peer = ControlAutomationPeer.CreatePeerForElement(Head(page, "Needs you"));

        Assert.Equal((true, AutomationControlType.Group), (peer.IsControlElement(), peer.GetAutomationControlType()));
        Assert.EndsWith(", expanded", peer.GetName(), StringComparison.Ordinal);
        Assert.Null(peer.GetProvider<IExpandCollapseProvider>());   // a state here would be said after the name's own word
        Assert.DoesNotContain(peer.GetChildren(), static c => c.IsControlElement() && !string.IsNullOrEmpty(c.GetName()));
    });

    [Fact]
    public Task A_fold_of_the_focused_head_tells_its_new_name() => OnUi(() =>
    {
        var (page, _) = Show(HomePages.Of(HomePages.Row("a"), Moving("m")), HomePages.Now);
        var head = Head(page, "Needs you");
        var peer = ControlAutomationPeer.CreatePeerForElement(head);
        _ = head.Focus(NavigationMethod.Tab);
        Settle(_windows[0]);
        var told = Told(peer);

        Press(Key.Enter, PhysicalKey.Enter);

        Assert.Equal([peer.GetName()], told, StringComparer.Ordinal);
        Assert.EndsWith(", collapsed", peer.GetName(), StringComparison.Ordinal);
        Assert.Equal(AutomationLiveSetting.Polite, peer.GetLiveSetting());   // macOS announces a name change only of a live element
    });

    [Fact]
    public Task A_fold_of_a_head_without_the_focus_tells_nothing() => OnUi(() =>
    {
        var (page, home) = Show(HomePages.Of(HomePages.Row("a"), Moving("m")), HomePages.Now);
        var told = Told(ControlAutomationPeer.CreatePeerForElement(Head(page, "Needs you")));

        home.Groups[0].IsCollapsed = true;
        Settle(_windows[0]);

        Assert.Empty(told);
    });
}
