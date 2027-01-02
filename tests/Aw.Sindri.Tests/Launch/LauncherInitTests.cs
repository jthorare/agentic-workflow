using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Infrastructure;
using Aw.Sindri.Infrastructure.Launch;
using Aw.Sindri.Testing;
using Aw.Sindri.Testing.Launch;

namespace Aw.Sindri.Tests.Launch;

/// <summary>The box-local setup (API P10a, U7): the in-memory detection, <c lang="text">launch init</c> and <c lang="text">launch show</c> (launcher spec §4).</summary>
[Lane(TestLane.Unit)]
[System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
public sealed class LauncherInitTests : IDisposable
{
    private const string Aider = """{ "schema": 1, "agents": { "aider": { "label": "Aider", "bin": "aider", "open": ["{bin}"], "sessionId": "none" } } }""";
    private const string BinOnlyOverride = """{ "schema": 1, "agents": { "claude-code": { "override": true, "bin": "/opt/claude/bin/claude" } } }""";

    private readonly string _home = Directory.CreateTempSubdirectory("aw-init-").FullName;

    public void Dispose() => Directory.Delete(_home, recursive: true);

    private string FilePath => Path.Combine(_home, "launcher.json");

    private ReloadingAgentCatalog Catalog() => LauncherStartup.Catalog(name => name == "AW_LAUNCHER_CONFIG" ? FilePath : null, new SindriSettings(_home, Path.Combine(_home, "profile.yaml")) { StateDirectory = _home });

    private static DetectionInputs Detection(Dictionary<string, string> env, params string[] onPath) =>
        new(name => env.GetValueOrDefault(name), (program, _) => ValueTask.FromResult(onPath.Contains(program, StringComparer.Ordinal)), _ => ValueTask.FromResult(false), TerminalTemplates.Load()) { IsMac = false };

    private static readonly Dictionary<string, string> _gui = new(StringComparer.Ordinal) { ["DISPLAY"] = ":97" };

    private LauncherInit Setup(DetectionInputs detection, AgentSettings? approved = null) =>
        new(new LauncherInitParts(Catalog(), detection)
        {
            BuiltinHash = id => LauncherConfigFile.Read(LauncherStartup.Builtins(), user: null).Value.Agents.SingleOrDefault(a => a.Id.Equals(id))?.ArgvHash,
            Approved = _ => ValueTask.FromResult(approved),
            ResolveBin = (bin, _) => ValueTask.FromResult<string?>("/usr/bin/" + bin),
        });

    [Fact]
    public async Task Detection_under_fake_PATH_and_TERM_PROGRAM_and_no_gui()
    {
        var no_gui = await TerminalDetection.Detect(Detection(new Dictionary<string, string>(StringComparer.Ordinal) { ["TERM_PROGRAM"] = "kitty" }, "kitty") with { IsMac = false }, CancellationToken.None);
        var term = await TerminalDetection.Detect(new DetectionInputs(n => n == "DISPLAY" ? ":97" : n == "TERM_PROGRAM" ? "kitty" : null, (_, _) => ValueTask.FromResult(false), _ => ValueTask.FromResult(false), TerminalTemplates.Load()) { IsMac = false }, CancellationToken.None);
        var warp = await TerminalDetection.Detect(Detection(_gui) with { WarpPresent = _ => ValueTask.FromResult(true) }, CancellationToken.None);
        var first = await TerminalDetection.Detect(Detection(_gui, "xterm", "kitty"), CancellationToken.None);
        var macNoDisplay = await TerminalDetection.Detect(Detection(new Dictionary<string, string>(StringComparer.Ordinal), "kitty") with { IsMac = true }, CancellationToken.None);
        var onlyXterm = await TerminalDetection.Detect(Detection(_gui, "xterm"), CancellationToken.None);
        var nothing = await TerminalDetection.Detect(Detection(_gui), CancellationToken.None);

        Expect.Equal("print", no_gui.Kind);
        Expect.Equal("default-terminal", macNoDisplay.Kind);   // macOS always has a GUI session, and without Warp its registered default terminal opens .command files
        Expect.Equal("kitty", term.Template?.Id);
        Expect.Equal("warp", warp.Kind);
        Expect.Equal("kitty", first.Template?.Id);   // terminals.json order, not PATH order
        Expect.Equal("xterm", onlyXterm.Template?.Id);
        Expect.Equal("print", nothing.Kind);
    }

    [Fact]
    public async Task Detection_puts_the_default_terminal_before_an_installed_Warp()
    {
        static ValueTask<bool> warpPresent(CancellationToken _) => ValueTask.FromResult(true);
        var otherDefault = await TerminalDetection.Detect(Detection(new Dictionary<string, string>(_gui, StringComparer.Ordinal) { ["TERM_PROGRAM"] = "kitty" }, "kitty", "warp-terminal") with { WarpPresent = warpPresent }, CancellationToken.None);
        var terminalEnv = await TerminalDetection.Detect(Detection(new Dictionary<string, string>(_gui, StringComparer.Ordinal) { ["TERMINAL"] = "alacritty" }, "alacritty") with { WarpPresent = warpPresent }, CancellationToken.None);
        var inWarp = await TerminalDetection.Detect(Detection(new Dictionary<string, string>(_gui, StringComparer.Ordinal) { ["TERM_PROGRAM"] = "WarpTerminal" }, "kitty") with { WarpPresent = _ => ValueTask.FromResult(false) }, CancellationToken.None);
        var warpTerminalEnv = await TerminalDetection.Detect(Detection(new Dictionary<string, string>(_gui, StringComparer.Ordinal) { ["TERMINAL"] = "/usr/bin/warp-terminal" }, "/usr/bin/warp-terminal") with { WarpPresent = warpPresent }, CancellationToken.None);
        var nothingElse = await TerminalDetection.Detect(Detection(_gui) with { WarpPresent = warpPresent }, CancellationToken.None);
        var warpBeforePathScan = await TerminalDetection.Detect(Detection(_gui, "xterm") with { WarpPresent = warpPresent }, CancellationToken.None);
        var mac = await TerminalDetection.Detect(Detection(new Dictionary<string, string>(StringComparer.Ordinal)) with { IsMac = true, WarpPresent = warpPresent }, CancellationToken.None);

        Expect.Equal("kitty", otherDefault.Template?.Id);
        Expect.Equal("alacritty", terminalEnv.Template?.Id);
        Expect.Equal(("warp", "from $TERM_PROGRAM"), (inWarp.Kind, inWarp.Reason));
        Expect.Equal(("warp", "from $TERMINAL"), (warpTerminalEnv.Kind, warpTerminalEnv.Reason));
        Expect.Equal(("warp", "Warp is installed and no other terminal resolved"), (nothingElse.Kind, nothingElse.Reason));
        Expect.Equal("warp", warpBeforePathScan.Kind);
        Expect.Equal("default-terminal", mac.Kind);
    }

    [Fact]
    public async Task Detection_tries_TERMINAL_then_x_terminal_emulator_before_the_first_on_PATH()
    {
        var known = await TerminalDetection.Detect(Detection(WithTerminal("/usr/bin/alacritty"), "/usr/bin/alacritty", "xterm"), CancellationToken.None);
        var unknown = await TerminalDetection.Detect(Detection(WithTerminal("mytty"), "mytty", "kitty"), CancellationToken.None);
        var missing = await TerminalDetection.Detect(Detection(WithTerminal("gone"), "x-terminal-emulator", "kitty"), CancellationToken.None);
        var alternatives = await TerminalDetection.Detect(Detection(_gui, "x-terminal-emulator", "kitty"), CancellationToken.None);
        var termProgram = await TerminalDetection.Detect(Detection(new Dictionary<string, string>(WithTerminal("mytty"), StringComparer.Ordinal) { ["TERM_PROGRAM"] = "kitty" }, "mytty", "kitty"), CancellationToken.None);

        Expect.Equal("alacritty", known.Template?.Id);
        Expect.Equal(("mytty", "from $TERMINAL"), (unknown.Template?.Bin, unknown.Reason));
        Expect.Sequence(["mytty", "-T", "{title}", "-e", "{cmd...}"], [.. unknown.Template!.Argv]);
        Expect.Equal("x-terminal-emulator", missing.Template?.Bin);
        Expect.Equal("x-terminal-emulator", alternatives.Template?.Bin);
        Expect.Equal("kitty", termProgram.Template?.Id);
    }

    [Fact]
    public async Task Detection_resolves_x_terminal_emulator_through_its_symlink_target()
    {
        static DetectionInputs Alternative(string? target, params string[] onPath) =>
            Detection(_gui, ["x-terminal-emulator", .. onPath]) with { ResolveTarget = (_, _) => ValueTask.FromResult(target) };

        var plain = await TerminalDetection.Detect(Alternative("/usr/bin/mytty"), CancellationToken.None);
        var warp = await TerminalDetection.Detect(Alternative("/opt/warp/warp-terminal"), CancellationToken.None);
        var known = await TerminalDetection.Detect(Alternative("/usr/bin/alacritty"), CancellationToken.None);
        var unresolved = await TerminalDetection.Detect(Alternative(target: null), CancellationToken.None);

        Expect.Equal(("exec-template", "x-terminal-emulator"), (plain.Kind, plain.Template?.Bin));
        Expect.Sequence(["x-terminal-emulator", "-T", "{title}", "-e", "{cmd...}"], [.. plain.Template!.Argv]);
        Expect.Equal("warp", warp.Kind);
        Expect.Equal(("exec-template", "alacritty"), (known.Kind, known.Template?.Id));
        Expect.Equal("x-terminal-emulator", unresolved.Template?.Bin);
    }

    [Fact]
    public async Task Detection_takes_warp_terminal_from_TERM_PROGRAM()
    {
        var named = await TerminalDetection.Detect(Detection(new Dictionary<string, string>(_gui, StringComparer.Ordinal) { ["TERM_PROGRAM"] = "warp-terminal" }), CancellationToken.None);

        Expect.Equal("warp", named.Kind);
    }

    private static Dictionary<string, string> WithTerminal(string terminal) => new(_gui, StringComparer.Ordinal) { ["TERMINAL"] = terminal };

    [Fact]
    public async Task Init_writes_a_0600_file_the_next_read_uses()
    {
        var report = (await Setup(Detection(_gui, "xterm")).Init(new LaunchInitRequest(Viewer: null, Force: false, ToStdout: false), CancellationToken.None)).Value;

        Expect.Equal(FilePath, report.Path);
        Expect.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(FilePath));
        var config = Catalog().Current;
        Expect.Equal("exec-template", config.Viewer?.Kind);
        Expect.Equal("xterm", config.Viewer?.Name);
        Expect.True(config.Problem is null && !config.Unusable, config.Problem ?? string.Empty);
    }

    [Fact]
    public async Task Init_with_viewer_default_terminal_writes_that_section_and_the_next_read_uses_it()
    {
        var report = await Setup(Detection(_gui, "xterm")).Init(new LaunchInitRequest("default-terminal", Force: false, ToStdout: false), CancellationToken.None);

        Expect.True(report.IsSuccess, report.IsError ? report.Error.Message : string.Empty);
        var config = Catalog().Current;
        Expect.Equal("default-terminal", config.Viewer?.Kind);
        Expect.True(config.Viewer?.Name is null && config.Viewer?.Argv is null && config.Problem is null && !config.Unusable);
    }

    [Fact]
    public void A_default_terminal_viewer_loads_without_name_or_argv_and_refuses_either()
    {
        static Result<LauncherConfig> Read(string viewer) => LauncherConfigFile.Read(LauncherStartup.Builtins(), System.Text.Encoding.UTF8.GetBytes($$"""{ "schema": 1, "viewer": {{viewer}} }"""));

        var bare = Read("""{ "kind": "default-terminal" }""");
        var named = Read("""{ "kind": "default-terminal", "name": "Rex" }""");
        var argv = Read("""{ "kind": "default-terminal", "argv": ["rex", "{cmd...}"] }""");

        Expect.Equal("default-terminal", bare.Value.Viewer?.Kind);
        Expect.True(named.IsError && argv.IsError);
        Expect.Equal(SindriErrors.LauncherInvalid.Code, named.Error.Code);
        Expect.Equal(SindriErrors.LauncherInvalid.Code, argv.Error.Code);
    }

    [Fact]
    public void A_rex_viewer_loads_without_name_or_argv_and_refuses_either()
    {
        static Result<LauncherConfig> Read(string viewer) => LauncherConfigFile.Read(LauncherStartup.Builtins(), System.Text.Encoding.UTF8.GetBytes($$"""{ "schema": 1, "viewer": {{viewer}} }"""));

        var bare = Read("""{ "kind": "rex" }""");
        var named = Read("""{ "kind": "rex", "name": "Rex" }""");
        var argv = Read("""{ "kind": "rex", "argv": ["rex", "new", "{cmd...}"] }""");

        Expect.True(bare.IsSuccess, bare.IsError ? bare.Error.Message : string.Empty);
        Expect.Equal("rex", bare.Value.Viewer?.Kind);
        Expect.True(named.IsError && argv.IsError);
        Expect.Equal(SindriErrors.LauncherInvalid.Code, named.Error.Code);
        Expect.True(named.Error.Message.Contains("rex and print take neither", StringComparison.Ordinal), named.Error.Message);
        Expect.True(argv.Error.Message.Contains("rex and print take neither", StringComparison.Ordinal), argv.Error.Message);
    }

    [Fact]
    public async Task Show_says_rex_is_aw_meta_launchs_viewer_and_sindri_prints()
    {
        await File.WriteAllTextAsync(FilePath, """{ "schema": 1, "viewer": { "kind": "rex" } }""", TestContext.Current.CancellationToken);
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(FilePath, UnixFileMode.UserRead | UnixFileMode.UserWrite);   // why: a group-writable launcher.json is a problem of its own (umask 002 boxes)
        }

        var report = (await Setup(Detection(_gui, "xterm")).Show(only: null, CancellationToken.None)).Value;

        Expect.Equal(("rex (aw-meta-launch's viewer; Sindri prints the attach command)", "file"), (report.Terminal, report.TerminalSource));
        Expect.True(report.Problems.Count == 0, string.Join("; ", report.Problems));
    }

    [Fact]
    public async Task Init_with_viewer_rex_is_refused_and_names_aw_meta_launch()
    {
        var refused = await Setup(Detection(_gui, "xterm")).Init(new LaunchInitRequest("rex", Force: false, ToStdout: false), CancellationToken.None);

        Expect.True(refused.IsError && refused.Error.Message.Contains("aw-meta-launch --init-launcher --viewer rex", StringComparison.Ordinal), refused.IsError ? refused.Error.Message : "written");
        Expect.True(!File.Exists(FilePath));
    }

    [Fact]
    public async Task Init_refuses_an_existing_file_without_force_exit_1()
    {
        await File.WriteAllTextAsync(FilePath, Aider, TestContext.Current.CancellationToken);
        var setup = Setup(Detection(_gui, "xterm"));

        var refused = await setup.Init(new LaunchInitRequest(Viewer: null, Force: false, ToStdout: false), CancellationToken.None);
        var forced = await setup.Init(new LaunchInitRequest(Viewer: null, Force: true, ToStdout: false), CancellationToken.None);

        Expect.True(refused.IsError && refused.Error.Kind == ErrorKind.Conflict);
        Expect.True(forced.IsSuccess);
        Expect.Equal("xterm", Catalog().Current.Viewer?.Name);
    }

    [Fact]
    public async Task Init_stdout_writes_nothing()
    {
        var report = (await Setup(Detection(_gui, "xterm")).Init(new LaunchInitRequest(Viewer: null, Force: false, ToStdout: true), CancellationToken.None)).Value;

        Expect.True(report.Path is null && report.Json.Contains("exec-template", StringComparison.Ordinal));
        Expect.True(!File.Exists(FilePath));
    }

    [Fact]
    public async Task Init_viewer_flag_picks_print_or_a_template_and_refuses_an_unknown_name()
    {
        var setup = Setup(Detection(_gui, "xterm"));

        var print = await setup.Init(new LaunchInitRequest("print", Force: false, ToStdout: true), CancellationToken.None);
        var kitty = await setup.Init(new LaunchInitRequest("kitty", Force: false, ToStdout: true), CancellationToken.None);
        var unknown = await setup.Init(new LaunchInitRequest("nope", Force: false, ToStdout: true), CancellationToken.None);

        Expect.Equal("print", print.Value.Viewer);
        Expect.Equal("kitty", kitty.Value.Viewer);
        Expect.True(unknown.IsError && unknown.Error.Kind == ErrorKind.Invalid);
    }

    [Fact]
    public async Task Show_prints_will_park_line_for_unapproved_entries()
    {
        await File.WriteAllTextAsync(FilePath, Aider, TestContext.Current.CancellationToken);

        var report = (await Setup(Detection(_gui)).Show(only: null, CancellationToken.None)).Value;

        var aider = report.Entries.Single(e => e.Id.Value == "aider");
        Expect.True(!aider.StepOk);
        Expect.True(aider.ParkLine is { } line && line.StartsWith("Steps on `aider` will park: approve `agents.aider.stepArgvHash: sha256:", StringComparison.Ordinal) && line.EndsWith(aider.ArgvHash + "`", StringComparison.Ordinal));
        Expect.True(report.Entries.Where(e => e.Source == CatalogSource.Builtin).All(e => e.StepOk && e.ParkLine is null));
    }

    [Fact]
    public async Task Show_bin_only_override_has_no_park_line()
    {
        await File.WriteAllTextAsync(FilePath, BinOnlyOverride, TestContext.Current.CancellationToken);

        var report = (await Setup(Detection(_gui)).Show(AgentId.From("claude-code"), CancellationToken.None)).Value;

        var entry = report.Entries.Single();
        Expect.Equal(CatalogSource.Override, entry.Source);
        Expect.True(entry.StepOk && entry.ParkLine is null);
        Expect.Equal("/opt/claude/bin/claude", entry.Bin);
    }

    [Fact]
    public async Task Show_lists_each_installed_agents_models_cheapest_first_with_their_bands()
    {
        var models = new FakeModelCatalog().With(AgentId.From("claude-code"),
            [new ModelFacts("opus", "Opus", ModelSource.Catalog, 2), new ModelFacts("haiku", "Haiku", ModelSource.Catalog, 0), new ModelFacts("sonnet", "Sonnet", ModelSource.Catalog, 1)]);
        var setup = new LauncherInit(new LauncherInitParts(Catalog(), Detection(_gui))
        {
            Models = models,
            ResolveBin = (bin, _) => ValueTask.FromResult<string?>("/usr/bin/" + bin),
        });

        var entry = (await setup.Show(AgentId.From("claude-code"), CancellationToken.None)).Value.Entries.Single();

        Expect.Equal("haiku:Cheap,sonnet:Standard,opus:Strong", string.Join(',', entry.Models!.Select(static m => m.Model.Slug + ":" + m.Tiers)));
    }

    [Fact]
    public async Task Show_without_a_model_reader_lists_none()
    {
        var entry = (await Setup(Detection(_gui)).Show(AgentId.From("claude-code"), CancellationToken.None)).Value.Entries.Single();

        Expect.True(entry.Models is null);
    }

    [Fact]
    public async Task Show_resolves_the_bin_and_an_approved_hash_is_ok()
    {
        await File.WriteAllTextAsync(FilePath, Aider, TestContext.Current.CancellationToken);
        var first = (await Setup(Detection(_gui)).Show(AgentId.From("aider"), CancellationToken.None)).Value.Entries.Single();
        var approved = new AgentSettings(Targets: new Dictionary<string, AgentLimits>(StringComparer.Ordinal) { ["aider"] = new(StepArgvHash: [first.ArgvHash!]) });

        var report = (await Setup(Detection(_gui), approved).Show(only: null, CancellationToken.None)).Value;

        var aider = report.Entries.Single(e => e.Id.Value == "aider");
        Expect.True(aider.StepOk && aider.ParkLine is null);
        Expect.Equal("/usr/bin/aider", aider.ResolvedBin);
        Expect.Equal(CatalogSource.Added, aider.Source);
        Expect.Equal("detected", report.TerminalSource);
    }

    [Fact]
    public async Task Show_of_an_unknown_id_is_not_found()
    {
        var shown = await Setup(Detection(_gui)).Show(AgentId.From("ghost"), CancellationToken.None);

        Expect.True(shown.IsError && shown.Error.Kind == ErrorKind.NotFound);
    }
}
