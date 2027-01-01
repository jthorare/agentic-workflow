using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Remote;
using Aw.Sindri.Core.Workshop;
using Aw.Sindri.Infrastructure.Workshop;
using Aw.Sindri.Testing;
using Aw.Sindri.Tests.Ledger;

namespace Aw.Sindri.Tests.Workshop;

#pragma warning disable MA0136 // a raw string with line ends is the readable form of the made-up files here

/// <summary>Issue 6114: a workshop file is drafted from a checkout's own files, holds no setting's value, and never replaces a file.</summary>
[Lane(TestLane.Unit)]
public sealed class WorkshopDraftTests : IDisposable
{
    // a word that only the settings of the made-up repos hold, so the draft must not hold it
    private const string Marker = "value-that-stays-in-the-repo";

    private readonly TempHome _home = new();
    private readonly FileWorkshopDrafts _drafts = new();

    private string Root => Path.Combine(_home.Path, "shop");

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose() => _home.Dispose();

    [Fact]
    public async Task A_monorepo_gets_the_services_the_install_and_one_server_for_each_app_and_no_setting_value()
    {
        Put("package.json", """{ "workspaces": ["apps/*"], "scripts": { "dev": "turbo dev" } }""");
        Put("package-lock.json", "{}");
        Put("apps/web/package.json", $$"""{ "scripts": { "dev": "SHOP_MODE={{Marker}} vite" } }""");
        Put("apps/web/.env", "SHOP_MODE " + Marker);
        Put("apps/api/package.json", """{ "scripts": { "start": "node server.js" } }""");
        Put("compose.yaml", $"services:\n  db:\n    image: postgres\n    environment:\n      SHOP_MODE: {Marker}\n  web:\n    build: .\n");

        var draft = await Draft();

        Assert.Equal(
            ["services: docker compose -f compose.yaml up -d --wait db", "install: npm ci", "api: npm run start", "web*: npm run dev -- --port {port} [apps/web/.env]"],
            draft.Plan.Steps.Select(Line), StringComparer.Ordinal);
        Assert.Equal(["apps/api/package.json", "apps/web/package.json", "compose.yaml", "package-lock.json"], draft.From, StringComparer.Ordinal);
        Assert.Contains(draft.Notes, static n => n.Contains("Left out, because the repo builds them: web.", StringComparison.Ordinal));
        Assert.Contains(draft.Notes, static n => n.Contains("PORT for 'api'", StringComparison.Ordinal));
        Assert.DoesNotContain(Marker, string.Join('\n', [.. draft.Plan.Steps.SelectMany(static s => s.Run), .. draft.Notes]), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_dotnet_web_project_runs_under_its_profile_on_sindris_port()
    {
        Put("src/Shop.Api/Shop.Api.csproj", "<Project />");
        Put("src/Shop.Api/Properties/launchSettings.json", $$"""
            // a comment, as the templates have
            { "profiles": {
              "IIS": { "commandName": "IISExpress" },
              "http": { "commandName": "Project", "applicationUrl": "http://localhost:5001", "environmentVariables": { "SHOP_MODE": "{{Marker}}" } } } }
            """);

        var draft = await Draft();

        Assert.Equal("shop-api*: dotnet run --project src/Shop.Api/Shop.Api.csproj --launch-profile http -- --urls http://127.0.0.1:{port}", Assert.Single(draft.Plan.Steps.Select(Line)));
    }

    [Theory]
    [InlineData("process-compose.yaml")]
    [InlineData("process-compose.yml")]
    public async Task Process_compose_names_the_processes_without_copying_commands_or_running_them(string file)
    {
        Put(file, $"processes:\n  web:\n    command: touch {Marker}\n  api:\n    command: serve\n  -bad:\n    command: other\n");

        var draft = await Draft();

        Assert.Equal($"process-compose*: process-compose up -f {file} --tui=false --no-server --disable-dotenv", Line(Assert.Single(draft.Plan.Steps)));
        Assert.Equal(file, Assert.Single(draft.From));
        Assert.Contains(draft.Notes, static note => note.Contains("api, web", StringComparison.Ordinal));
        Assert.DoesNotContain(Marker, string.Join(' ', draft.Notes), StringComparison.Ordinal);
        Assert.False(File.Exists(Path.Combine(Root, Marker)));
    }

    [Fact]
    public async Task A_process_file_alongside_a_package_is_summarized_without_starting_the_app_twice()
    {
        Put("package.json", """{ "scripts": { "dev": "vite" } }""");
        Put("process-compose.yml", $"processes:\n  web:\n    command: {Marker}\n");

        var draft = await Draft();

        _ = Assert.Single(draft.Plan.Steps, static step => step.Kind == WorkshopStepKind.Server);
        Assert.Contains("process-compose.yml", draft.From, StringComparer.Ordinal);
        Assert.Contains(draft.Notes, static note => note.Contains("web", StringComparison.Ordinal));
        Assert.DoesNotContain(Marker, string.Join(' ', draft.Notes), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_repo_that_says_nothing_has_no_draft()
    {
        Put("README.md", "a repo");

        var draft = await _drafts.Draft(Root, Token);

        Assert.Equal(SindriErrors.WorkshopNothingToDraft.Code, draft.Error.Code);
    }

    [Fact]
    public async Task A_package_that_is_a_link_out_of_the_checkout_is_not_read()
    {
        var outside = Path.Combine(_home.Path, "other");
        _ = Directory.CreateDirectory(outside);
        await File.WriteAllTextAsync(Path.Combine(outside, "package.json"), """{ "scripts": { "dev": "node a.js" } }""", Token);
        Put("package.json", """{ "workspaces": ["apps/*"] }""");
        _ = Directory.CreateDirectory(Path.Combine(Root, "apps", "web"));
        _ = File.CreateSymbolicLink(Path.Combine(Root, "apps", "web", "package.json"), Path.Combine(outside, "package.json"));

        var draft = await _drafts.Draft(Root, Token);

        Assert.True(draft.IsError);
    }

    [Fact]
    public async Task The_written_file_is_read_back_as_the_same_steps_and_is_never_replaced()
    {
        Put("package.json", """{ "scripts": { "dev": "node server.js" } }""");
        var draft = await Draft();

        var written = await _drafts.Write(Root, draft.Plan, Token);
        var read = await new FileWorkshopFiles().Read(Root, Token);
        var second = await _drafts.Write(Root, draft.Plan, Token);

        Assert.False(written.IsError, written.IsError ? written.Error.Message : null);
        Assert.Equal(draft.Plan.Hash, read.Value.Hash);
        Assert.Equal(SindriErrors.WorkshopFileExists.Code, second.Error.Code);
        Assert.True((await Draft()).Exists);
    }

    [Fact]
    public async Task A_workshop_folder_that_is_a_link_takes_no_file()
    {
        var outside = Path.Combine(_home.Path, "elsewhere");
        _ = Directory.CreateDirectory(outside);
        Put("package.json", """{ "scripts": { "dev": "node server.js" } }""");
        _ = Directory.CreateSymbolicLink(Path.Combine(Root, ".agentic-workflow"), outside);
        var draft = await Draft();

        var written = await _drafts.Write(Root, draft.Plan, Token);

        Assert.True(written.IsError);
        Assert.Empty(Directory.EnumerateFileSystemEntries(outside));
    }

    [Theory]
    [InlineData("session")]
    [InlineData("launched")]
    [InlineData("phone")]
    public async Task Only_the_owner_at_this_computer_writes_a_draft(string who)
    {
        using var rig = await WorkshopRig.Create();
        File.Delete(Path.Combine(rig.Repo.Path, WorkshopPlan.RelativePath));
        await File.WriteAllTextAsync(Path.Combine(rig.Repo.Path, "package.json"), """{ "scripts": { "dev": "node server.js" } }""", Token);
        var hash = (await _drafts.Draft(rig.Repo.Path, Token)).Value.Plan.Hash;
        var caller = who switch
        {
            "session" => new CallerContextBuilder().Session().InRepo("demo").Build(),
            "launched" => new CallerContextBuilder().Launched().InRepo("demo").Build(),
            _ => CallerContext.Remote(DeviceId.From("dev_" + new string('1', 32)), new SequentialIdGenerator()),
        };

        Assert.Equal(SindriErrors.AuthRefused.Code, (await rig.WriteDraft(hash, caller)).Error.Code);
        Assert.False(File.Exists(Path.Combine(rig.Repo.Path, WorkshopPlan.RelativePath)));
        Assert.Equal(hash, (await rig.WriteDraft(hash, WorkshopRig.Human())).Value.Hash);
    }

    private static string Line(WorkshopStep step) =>
        $"{step.Name}{(step.Open ? "*" : string.Empty)}: {string.Join(' ', step.Run)}{(step.Settings is { } file ? $" [{file}]" : string.Empty)}";

    private async Task<WorkshopDraft> Draft()
    {
        var draft = await _drafts.Draft(Root, Token);
        Assert.False(draft.IsError, draft.IsError ? draft.Error.Message : null);
        return draft.Value;
    }

    private void Put(string relative, string text)
    {
        var path = Path.Combine(Root, relative);
        _ = Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
    }
}
