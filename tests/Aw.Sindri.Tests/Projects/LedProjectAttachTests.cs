using System.Globalization;
using Aw.Kernel.Ids;
using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Projects.Sources;
using Aw.Sindri.Features.AttachProject;
using Aw.Sindri.Testing;

namespace Aw.Sindri.Tests.Projects;

/// <summary>#4702: attaching a Linear project that stopped being led carries its typed branches and items; the 20-branch cap counts the carried list and the links together, without the ones named twice.</summary>
[Lane(TestLane.Unit)]
public sealed class LedProjectAttachTests
{
    private const string Item = "ITM-0123456789abcdef0123456789abcdef";
    private static readonly BranchSource _login = new("acme/api", "feat/login", IsPrefix: false);
    private readonly CommandId _command = new SequentialIdGenerator().New<CommandId>();
    private readonly ProjectWriteHarness _h = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static IReadOnlyList<BranchSource> Twenty =>
        [.. Enumerable.Range(1, 20).Select(static n => new BranchSource("acme/api", "feat/b" + n.ToString(CultureInfo.InvariantCulture), IsPrefix: false))];

    [Fact]
    public async Task Twenty_led_branches_and_a_tree_link_naming_one_of_them_attach_with_twenty()
    {
        await SeedLed(Twenty, items: null);
        using var human = _h.Human();

        var result = await _h.Attach().Handle(new AttachProjectRequest(Linear: ProjectRows.LinearKey, Links: ["https://github.com/Acme/API/tree/feat/b7"]), Token);

        Assert.True(result.IsSuccess, result.IsError ? result.Error.ToString() : null);
        Assert.Equal(Twenty, _h.Payload<ProjectAttached>(Assert.Single(_h.Slice.Store.Events)).Branches);
    }

    [Fact]
    public async Task Twenty_led_branches_and_one_new_link_are_refused_naming_the_twenty_carried()
    {
        await SeedLed(Twenty, items: null);
        using var human = _h.Human();

        var result = await _h.Attach().Handle(new AttachProjectRequest(Linear: ProjectRows.LinearKey, Links: ["https://github.com/acme/api/tree/feat/new"]), Token);

        Expect.Equal(SindriErrors.ProjectInvalid.Code, result.Error.Code);
        Assert.Equal("branches: 21 entries (at most 20; 20 carried from the led project)", result.Error.Message);
        Assert.Empty(_h.Slice.Store.Events);
    }

    [Fact]
    public async Task Too_many_typed_branches_on_attach_name_none_carried()
    {
        await SeedLed(Twenty, items: null);
        using var human = _h.Human();
        IReadOnlyList<BranchSource> typed = [.. Twenty, _login];

        var result = await _h.Attach().Handle(new AttachProjectRequest(Linear: ProjectRows.LinearKey, Branches: typed), Token);

        Assert.Equal("branches: 21 entries (at most 20)", result.Error.Message);
    }

    [Fact]
    public async Task Attach_keeps_the_led_items_when_none_are_typed()
    {
        await SeedLed([_login], [Item]);
        using var human = _h.Human();

        var result = await _h.Attach().Handle(new AttachProjectRequest(Linear: ProjectRows.LinearKey), Token);

        Assert.True(result.IsSuccess, result.IsError ? result.Error.ToString() : null);
        var attached = _h.Payload<ProjectAttached>(Assert.Single(_h.Slice.Store.Events));
        Assert.Equal([Item], attached.Items);
        Assert.Equal([_login], attached.Branches);
    }

    [Fact]
    public async Task Branches_typed_on_attach_override_the_led_ones()
    {
        await SeedLed([_login], [Item]);
        using var human = _h.Human();
        var typed = new BranchSource("acme/web", "feat/other", IsPrefix: false);

        var result = await _h.Attach().Handle(new AttachProjectRequest(Linear: ProjectRows.LinearKey, Branches: [typed]), Token);

        Assert.True(result.IsSuccess, result.IsError ? result.Error.ToString() : null);
        var attached = _h.Payload<ProjectAttached>(Assert.Single(_h.Slice.Store.Events));
        Assert.Equal([typed], attached.Branches);
        Assert.Equal([Item], attached.Items);
    }

    private async Task SeedLed(IReadOnlyList<BranchSource> branches, IReadOnlyList<string>? items)
    {
        await _h.Lease();
        await _h.Views.Fold(EventTypes.ProjectLedNoted, new ProjectLedNoted(_command, ProjectRows.LinearKey, Notes: null, Version: 1, branches, items));
    }
}
