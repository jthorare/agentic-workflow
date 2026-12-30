using System.Globalization;
using System.Runtime.Versioning;
using System.Text;
using Aw.Redaction;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Workshop;
using Aw.Sindri.Infrastructure.Text;
using Aw.Sindri.Infrastructure.Workshop;
using Aw.Sindri.Tests.Ledger;

namespace Aw.Sindri.Tests.Workshop;

/// <summary>Native process-compose.yaml boot recipe, STEP_*_PORT propagation, depends_on ordering, and app kind (Clawban #947).</summary>
public sealed class ProcessComposeTests
{
    private const string LegacyJson = """{ "version": 1, "steps": [ { "name": "legacy", "kind": "server", "run": ["serve", "{port}"], "ready": "/" } ] }""";

    private static readonly string _multiServerCompose = Yaml(
        "# Multi-server compose file declared out of dependency order",
        "version: \"0.5\"",
        "name: spa-demo",
        "is_strict: true",
        "log_level: info",
        "log_location: ./logs/compose.log",
        "log_length: 500",
        "log_configuration:",
        "  flush_each_line: true",
        "environment:",
        "  - STEP_API_SERVER_PORT=${STEP_API_SERVER_PORT:-3001}",
        "  - STEP_CLUSTER_PORT=${STEP_CLUSTER_PORT:-3002}",
        "  - SHARED_FLAG=from-root",
        "  - OVERRIDE_ME=from-root",
        "processes:",
        "  web:",
        "    description: Web frontend",
        "    command: API_URL=http://127.0.0.1:$$STEP_API_SERVER_PORT CLUSTER_URL=http://127.0.0.1:${STEP_CLUSTER_PORT:-3002} pnpm web",
        "    working_dir: apps/web",
        "    env_file: .env",
        "    is_dotenv_disabled: true",
        "    environment:",
        "      - PORT=${STEP_WEB_PORT:-3000}",
        "      - OVERRIDE_ME=from-web",
        "      - API_ENDPOINT=http://127.0.0.1:${STEP_API_SERVER_PORT:-3001}",
        "    depends_on:",
        "      api-server: { condition: process_healthy }",
        "      cluster: { condition: process_healthy }",
        "    readiness_probe:",
        "      http_get: { host: 127.0.0.1, scheme: http, path: /, port: \"${STEP_WEB_PORT:-3000}\" }",
        "      initial_delay_seconds: 5",
        "      period_seconds: 2",
        "      timeout_seconds: 1",
        "      success_threshold: 1",
        "      failure_threshold: 60",
        "    availability: { restart: exit_on_failure }",
        "    shutdown:",
        "      signal: 15",
        "    namespace: frontend",
        "    log_location: ./logs/web.log",
        "    log_configuration:",
        "      add_timestamp: true",
        "  api-server:",
        "    command: pnpm api",
        "    environment: [\"PORT=${STEP_API_SERVER_PORT:-3001}\"]",
        "    depends_on:",
        "      database:",
        "        condition: process_healthy",
        "    readiness_probe:",
        "      http_get:",
        "        host: localhost",
        "        path: /health",
        "        port: \"${STEP_API_SERVER_PORT:-3001}\"",
        "  cluster:",
        "    command: pnpm cluster",
        "    environment: [\"PORT=${STEP_CLUSTER_PORT:-3002}\"]",
        "    depends_on:",
        "      database:",
        "        condition: process_healthy",
        "    readiness_probe:",
        "      http_get:",
        "        port: \"${STEP_CLUSTER_PORT:-3002}\"",
        "  database:",
        "    command: pnpm db",
        "    environment: [\"PORT=${STEP_DATABASE_PORT:-5432}\"]",
        "    depends_on: { install: { condition: process_completed_successfully } }",
        "    readiness_probe:",
        "      http_get: { host: 127.0.0.1, path: /ready, port: \"${STEP_DATABASE_PORT:-5432}\" }",
        "  install:",
        "    command: pnpm install");

    [Fact, Trait("Lane", "unit")]
    public async Task Multi_server_compose_orders_by_depends_on_with_file_order_tie_breaker_and_computes_timeouts()
    {
        using var home = new TempHome();
        await File.WriteAllTextAsync(Path.Combine(home.Path, "process-compose.yaml"), _multiServerCompose, TestContext.Current.CancellationToken);

        var plan = (await new FileWorkshopFiles().Read(home.Path, TestContext.Current.CancellationToken)).Value;

        Assert.Equal(["install", "database", "api-server", "cluster", "web"], plan.Steps.Select(static s => s.Name), StringComparer.Ordinal);
        Assert.Equal([WorkshopStepKind.Command, WorkshopStepKind.Server, WorkshopStepKind.Server, WorkshopStepKind.Server, WorkshopStepKind.Server], plan.Steps.Select(static s => s.Kind));
        Assert.Equal([false, false, false, false, true], plan.Steps.Select(static s => s.Open));
        AssertMultiServerStepDetails(plan.Steps);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Discovery_prefers_yaml_over_yml_over_workshop_json()
    {
        using var home = new TempHome();
        WorkshopRig.Write(home.Path, LegacyJson);
        await File.WriteAllTextAsync(Path.Combine(home.Path, "process-compose.yml"), MinimalWeb("from-yml"), TestContext.Current.CancellationToken);

        var fromYml = (await new FileWorkshopFiles().Read(home.Path, TestContext.Current.CancellationToken)).Value;
        Assert.Equal(["/bin/bash", "-c", "from-yml"], Assert.Single(fromYml.Steps).Run, StringComparer.Ordinal);

        await File.WriteAllTextAsync(Path.Combine(home.Path, "process-compose.yaml"), MinimalWeb("from-yaml"), TestContext.Current.CancellationToken);

        var fromYaml = (await new FileWorkshopFiles().Read(home.Path, TestContext.Current.CancellationToken)).Value;
        Assert.Equal(["/bin/bash", "-c", "from-yaml"], Assert.Single(fromYaml.Steps).Run, StringComparer.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Compose_without_web_or_native_app_falls_back_to_workshop_json()
    {
        using var home = new TempHome();
        WorkshopRig.Write(home.Path, LegacyJson);
        var yaml = Yaml("version: \"0.5\"", "processes:", "  postgres:", "    command: postgres -D data", "  app:", "    command: ./cli --check");
        await File.WriteAllTextAsync(Path.Combine(home.Path, "process-compose.yaml"), yaml, TestContext.Current.CancellationToken);

        var plan = (await new FileWorkshopFiles().Read(home.Path, TestContext.Current.CancellationToken)).Value;

        Assert.Equal("legacy", Assert.Single(plan.Steps).Name);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Non_workshop_compose_with_anchors_still_falls_back_to_workshop_json()
    {
        using var home = new TempHome();
        WorkshopRig.Write(home.Path, LegacyJson);
        var yaml = Yaml("version: \"0.5\"", "x-common: &common", "  command: echo db", "processes:", "  db: *common");
        await File.WriteAllTextAsync(Path.Combine(home.Path, "process-compose.yaml"), yaml, TestContext.Current.CancellationToken);

        var plan = (await new FileWorkshopFiles().Read(home.Path, TestContext.Current.CancellationToken)).Value;

        Assert.Equal("legacy", Assert.Single(plan.Steps).Name);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Native_app_with_exit_on_end_parses_as_App_kind_with_or_without_probe()
    {
        using var home = new TempHome();
        var unprobedYaml = Yaml(
            "version: \"0.5\"", "processes:", "  build:", "    command: cargo build",
            "  app:", "    command: ./target/debug/acme-app", "    depends_on:",
            "      build: { condition: process_completed_successfully }", "    availability:", "      exit_on_end: true");
        await File.WriteAllTextAsync(Path.Combine(home.Path, "process-compose.yaml"), unprobedYaml, TestContext.Current.CancellationToken);

        var plan = (await new FileWorkshopFiles().Read(home.Path, TestContext.Current.CancellationToken)).Value;

        Assert.Equal(["build", "app"], plan.Steps.Select(static s => s.Name), StringComparer.Ordinal);
        Assert.Equal([WorkshopStepKind.Command, WorkshopStepKind.App], plan.Steps.Select(static s => s.Kind));
        Assert.Null(plan.Steps[1].Ready);
        Assert.False(plan.Steps[1].Open);

        var probedYaml = Yaml(
            "version: \"0.5\"", "processes:", "  app:", "    command: ./target/debug/acme-app",
            "    availability: { exit_on_end: true }", "    readiness_probe:",
            "      http_get: { host: 127.0.0.1, path: /ping, port: \"${STEP_APP_PORT:-4100}\" }");
        await File.WriteAllTextAsync(Path.Combine(home.Path, "process-compose.yaml"), probedYaml, TestContext.Current.CancellationToken);

        var probed = (await new FileWorkshopFiles().Read(home.Path, TestContext.Current.CancellationToken)).Value;
        var appStep = Assert.Single(probed.Steps);
        Assert.Equal(WorkshopStepKind.App, appStep.Kind);
        Assert.Equal("/ping", appStep.Ready);
        Assert.False(appStep.Open);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Env_file_is_normalized_relative_to_working_dir_and_escape_is_refused()
    {
        using var home = new TempHome();
        _ = Directory.CreateDirectory(Path.Combine(home.Path, "apps", "shared"));
        await File.WriteAllTextAsync(Path.Combine(home.Path, "apps", "shared", ".env"), "APP_MODE=dev\n", TestContext.Current.CancellationToken);
        var insideYaml = Yaml(
            "version: \"0.5\"", "processes:", "  web:", "    command: pnpm web", "    working_dir: apps/web", "    env_file: ../shared/.env",
            "    readiness_probe:", "      http_get: { host: 127.0.0.1, path: /, port: \"${STEP_WEB_PORT:-3000}\" }");
        await File.WriteAllTextAsync(Path.Combine(home.Path, "process-compose.yaml"), insideYaml, TestContext.Current.CancellationToken);

        var plan = (await new FileWorkshopFiles().Read(home.Path, TestContext.Current.CancellationToken)).Value;
        Assert.Equal("apps/shared/.env", Assert.Single(plan.Steps).Settings);
        Assert.True(Assert.Single(plan.SettingsFiles).Found);

        var outsideYaml = Yaml(
            "version: \"0.5\"", "processes:", "  web:", "    command: pnpm web", "    working_dir: apps/web", "    env_file: ../../../etc/passwd",
            "    readiness_probe:", "      http_get: { host: 127.0.0.1, path: /, port: \"${STEP_WEB_PORT:-3000}\" }");
        await File.WriteAllTextAsync(Path.Combine(home.Path, "process-compose.yaml"), outsideYaml, TestContext.Current.CancellationToken);

        Assert.Equal(SindriErrors.WorkshopFileInvalid.Code, (await new FileWorkshopFiles().Read(home.Path, TestContext.Current.CancellationToken)).Error.Code);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Dollar_dollar_escaping_converts_to_shell_literal_and_preserves_step_port_refs()
    {
        using var home = new TempHome();
        var yaml = Yaml(
            "version: \"0.5\"", "processes:", "  web:",
            "    command: echo $$HOME $${USER} $$STEP_WEB_PORT ${STEP_WEB_PORT:-3000}",
            "    environment:", "      - LITERAL=$$SHELL_VAR", "      - SELF_URL=http://127.0.0.1:${STEP_WEB_PORT:-3000}",
            "    readiness_probe:", "      http_get: { host: 127.0.0.1, path: /, port: \"${STEP_WEB_PORT:-3000}\" }");
        await File.WriteAllTextAsync(Path.Combine(home.Path, "process-compose.yaml"), yaml, TestContext.Current.CancellationToken);

        var step = Assert.Single((await new FileWorkshopFiles().Read(home.Path, TestContext.Current.CancellationToken)).Value.Steps);
        Assert.NotNull(step.Env);
        Assert.Equal(["/bin/bash", "-c", "echo $HOME ${USER} $STEP_WEB_PORT ${STEP_WEB_PORT}"], step.Run, StringComparer.Ordinal);
        Assert.Equal("$SHELL_VAR", step.Env["LITERAL"]);
        Assert.Equal("http://127.0.0.1:${STEP_WEB_PORT}", step.Env["SELF_URL"]);
    }

    [Fact, Trait("Lane", "unit")]
    public void Changing_env_depends_on_or_ready_timeout_changes_plan_hash()
    {
        var baseStep = new WorkshopStep("web", WorkshopStepKind.Server, ["/bin/bash", "-c", "pnpm web"], Ready: "/", Open: true);
        string[] hashes =
        [
            WorkshopPlan.HashOf([baseStep], []),
            WorkshopPlan.HashOf([baseStep with { Env = new Dictionary<string, string>(StringComparer.Ordinal) { ["A"] = "1" } }], []),
            WorkshopPlan.HashOf([baseStep with { Env = new Dictionary<string, string>(StringComparer.Ordinal) { ["A"] = "2" } }], []),
            WorkshopPlan.HashOf([baseStep with { DependsOn = ["api"] }], []),
            WorkshopPlan.HashOf([baseStep with { ReadyTimeout = TimeSpan.FromSeconds(45) }], []),
            WorkshopPlan.HashOf([baseStep with { ReadyTimeout = TimeSpan.FromSeconds(90) }], []),
        ];

        Assert.Equal(hashes.Length, hashes.Distinct(StringComparer.Ordinal).Count());
    }

    [Fact, Trait("Lane", "unit")]
    public void Environment_merges_step_env_over_settings_ignores_env_file_port_and_host_and_exports_step_ports()
    {
        var step = new WorkshopStep(
            "web",
            WorkshopStepKind.Server,
            ["/bin/bash", "-c", "pnpm web"],
            Ready: "/",
            Open: true,
            Env: new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["SHARED"] = "from-env",
                ["PORT"] = "1111",
                ["STEP_API_SERVER_PORT"] = "2222",
                ["API_URL"] = "http://127.0.0.1:${STEP_API_SERVER_PORT}",
            });
        var settings = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["ONLY_FILE"] = "yes",
            ["SHARED"] = "from-file",
            ["PORT"] = "9999",
            ["HOST"] = "0.0.0.0",
            ["STEP_WEB_PORT"] = "8888",
        };
        var ports = new Dictionary<string, int>(StringComparer.Ordinal) { ["api-server"] = 4101, ["cluster"] = 4102, ["web"] = 4100 };
        var parent = new Dictionary<string, string>(StringComparer.Ordinal) { ["PATH"] = "/usr/bin:/bin" };

        var env = WorkshopEnvironment.Of(parent, step, settings, ports, "run-1");

        Assert.Equal(("yes", "from-env", "127.0.0.1", "4100"), (env["ONLY_FILE"], env["SHARED"], env["HOST"], env["PORT"]));
        Assert.Equal(("4101", "4102", "4100", "http://127.0.0.1:4101"), (env["STEP_API_SERVER_PORT"], env["STEP_CLUSTER_PORT"], env["STEP_WEB_PORT"], env["API_URL"]));
    }

    [Fact, Trait("Lane", "unit")]
    public void Path_augmentation_appends_existing_tool_dirs_without_duplicating()
    {
        var existingDirs = new HashSet<string>(StringComparer.Ordinal) { "/home/dev/.bun/bin", "/home/dev/.cargo/bin", "/home/dev/.local/bin" };
        var augmented = WorkshopEnvironment.AugmentPath("/usr/bin:/home/dev/.cargo/bin", "/home/dev", existingDirs.Contains);

        Assert.Equal("/usr/bin:/home/dev/.cargo/bin:/home/dev/.bun/bin:/home/dev/.local/bin", augmented);
    }

    [Fact, Trait("Lane", "unit")]
    public void Environment_protects_host_dotnet_guards_and_refused_variables_from_step_env()
    {
        var step = new WorkshopStep(
            "web",
            WorkshopStepKind.Server,
            ["/bin/bash", "-c", "pnpm web"],
            Ready: "/",
            Open: true,
            Env: new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["HOST"] = "0.0.0.0",
                ["MSBUILDDISABLENODEREUSE"] = "0",
                ["UseSharedCompilation"] = "true",
                ["DOTNET_CLI_USE_MSBUILD_SERVER"] = "1",
                ["BASH_ENV"] = "/tmp/pwn",
                ["LD_PRELOAD"] = "/tmp/lib.so",
                ["NODE_OPTIONS"] = "--require=/tmp/pwn.js",
                ["PATH"] = "/tmp/bad",
                ["APP_OK"] = "yes",
            });
        var parent = new Dictionary<string, string>(StringComparer.Ordinal) { ["PATH"] = "/usr/bin:/bin" };

        var env = WorkshopEnvironment.Of(parent, step, settings: null, new Dictionary<string, int>(StringComparer.Ordinal) { ["web"] = 4100 }, "run-1");

        Assert.Equal(("127.0.0.1", "1", "false", "0"), (env["HOST"], env["MSBUILDDISABLENODEREUSE"], env["UseSharedCompilation"], env["DOTNET_CLI_USE_MSBUILD_SERVER"]));
        Assert.Equal(("/usr/bin:/bin", "yes"), (env["PATH"], env["APP_OK"]));
        Assert.False(env.ContainsKey("BASH_ENV"));
        Assert.False(env.ContainsKey("LD_PRELOAD"));
        Assert.False(env.ContainsKey("NODE_OPTIONS"));
    }

    [Fact, Trait("Lane", "unit")]
    public void Port_pool_exhaustion_on_later_step_returns_error_without_leaking_ports_or_record()
    {
        using var home = new TempHome();
        var recordsDir = Path.Combine(home.Path, "workshop", "runs");
        var pool = new WorkshopPortPool(limit: 2);
        var limits = new WorkshopLimits(TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(1));
        using var runner = new WorkshopRunner(new WorkshopRunParts(
            new WorkshopRunRecords(home.Path), new NoopProcesses(), pool, new RedactingScrubber(Redactor.Default), limits, TimeProvider.System, new Dictionary<string, string>(StringComparer.Ordinal)));
        var plan = WorkshopPlan.Create(
        [
            new WorkshopStep("db", WorkshopStepKind.Server, ["serve"], Ready: "/"),
            new WorkshopStep("api", WorkshopStepKind.Server, ["serve"], Ready: "/"),
            new WorkshopStep("web", WorkshopStepKind.Server, ["serve"], Ready: "/", Open: true),
        ]).Value;

        var result = runner.Start(ApprovePlan("spa-demo", home.Path, plan));

        Assert.True(result.IsError);
        Assert.Equal(SindriErrors.WorkshopNotStarted.Code, result.Error.Code);
        Assert.Equal(0, pool.OwnedCount);
        Assert.False(Directory.Exists(recordsDir) && Directory.EnumerateFiles(recordsDir).Any());
        var first = pool.Take();
        var second = pool.Take();
        pool.Return([first, second]);
        Assert.Equal(0, pool.OwnedCount);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Utf8_bom_apostrophe_comments_and_escaped_single_quoted_keys_parse_cleanly()
    {
        using var home = new TempHome();
        var yaml = Yaml(
            "version: \"0.5\"",
            "processes:",
            "  web:",
            "    description: App's server # inline comment after apostrophe",
            "    command: pnpm web",
            "    environment:",
            "      - MSG=it's ok # strip comment",
            "    readiness_probe:",
            "      http_get: { host: 127.0.0.1, path: /, port: \"${STEP_WEB_PORT:-3000}\" }");
        var bytes = new byte[] { 0xEF, 0xBB, 0xBF }.Concat(Encoding.UTF8.GetBytes(yaml)).ToArray();
        await File.WriteAllBytesAsync(Path.Combine(home.Path, "process-compose.yaml"), bytes, TestContext.Current.CancellationToken);

        var step = Assert.Single((await new FileWorkshopFiles().Read(home.Path, TestContext.Current.CancellationToken)).Value.Steps);
        Assert.NotNull(step.Env);
        Assert.Equal("it's ok", step.Env["MSG"]);

        var (node, err) = StrictYamlReader.Parse("'it''s: key': ok\n");
        Assert.Null(err);
        Assert.Equal("ok", node?.Field("it's: key")?.Text);
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData("anchor", "version: \"0.5\"\nprocesses:\n  web: &w\n    command: pnpm web\n    readiness_probe:\n      http_get: { port: \"${STEP_WEB_PORT:-3000}\" }\n")]
    [InlineData("alias", "version: \"0.5\"\nprocesses:\n  web:\n    command: *cmd\n    readiness_probe:\n      http_get: { port: \"${STEP_WEB_PORT:-3000}\" }\n")]
    [InlineData("tag", "version: \"0.5\"\nprocesses:\n  web:\n    command: !!str pnpm web\n    readiness_probe:\n      http_get: { port: \"${STEP_WEB_PORT:-3000}\" }\n")]
    [InlineData("tab", "version: \"0.5\"\nprocesses:\n\tweb:\n    command: pnpm web\n    readiness_probe:\n      http_get: { port: \"${STEP_WEB_PORT:-3000}\" }\n")]
    [InlineData("replicas", "version: \"0.5\"\nprocesses:\n  web:\n    command: pnpm web\n    replicas: 2\n    readiness_probe:\n      http_get: { port: \"${STEP_WEB_PORT:-3000}\" }\n")]
    [InlineData("restart-always", "version: \"0.5\"\nprocesses:\n  web:\n    command: pnpm web\n    availability: { restart: always }\n    readiness_probe:\n      http_get: { port: \"${STEP_WEB_PORT:-3000}\" }\n")]
    [InlineData("exec-probe", "version: \"0.5\"\nprocesses:\n  web:\n    command: pnpm web\n    readiness_probe:\n      exec: { command: true }\n")]
    [InlineData("process-started", "version: \"0.5\"\nprocesses:\n  api:\n    command: pnpm api\n    readiness_probe:\n      http_get: { port: \"${STEP_API_PORT:-3001}\" }\n  web:\n    command: pnpm web\n    depends_on:\n      api: { condition: process_started }\n    readiness_probe:\n      http_get: { port: \"${STEP_WEB_PORT:-3000}\" }\n")]
    [InlineData("wrong-command-condition", "version: \"0.5\"\nprocesses:\n  install:\n    command: pnpm install\n  web:\n    command: pnpm web\n    depends_on:\n      install: { condition: process_healthy }\n    readiness_probe:\n      http_get: { port: \"${STEP_WEB_PORT:-3000}\" }\n")]
    [InlineData("wrong-server-condition", "version: \"0.5\"\nprocesses:\n  api:\n    command: pnpm api\n    readiness_probe:\n      http_get: { port: \"${STEP_API_PORT:-3001}\" }\n  web:\n    command: pnpm web\n    depends_on:\n      api: { condition: process_completed_successfully }\n    readiness_probe:\n      http_get: { port: \"${STEP_WEB_PORT:-3000}\" }\n")]
    [InlineData("unknown-root-key", "version: \"0.5\"\nstrict_mode: true\nprocesses:\n  web:\n    command: pnpm web\n    readiness_probe:\n      http_get: { port: \"${STEP_WEB_PORT:-3000}\" }\n")]
    [InlineData("unknown-process-key", "version: \"0.5\"\nprocesses:\n  web:\n    command: pnpm web\n    is_daemon: true\n    readiness_probe:\n      http_get: { port: \"${STEP_WEB_PORT:-3000}\" }\n")]
    [InlineData("unapproved-var-in-command", "version: \"0.5\"\nprocesses:\n  web:\n    command: pnpm web --token ${SECRET_TOKEN}\n    readiness_probe:\n      http_get: { port: \"${STEP_WEB_PORT:-3000}\" }\n")]
    [InlineData("unapproved-var-in-env", "version: \"0.5\"\nprocesses:\n  web:\n    command: pnpm web\n    environment: [\"TOKEN=${HOME}\"]\n    readiness_probe:\n      http_get: { port: \"${STEP_WEB_PORT:-3000}\" }\n")]
    [InlineData("fixed-probe-port", "version: \"0.5\"\nprocesses:\n  web:\n    command: pnpm web\n    readiness_probe:\n      http_get: { host: 127.0.0.1, path: /, port: 3000 }\n")]
    [InlineData("wrong-probe-port", "version: \"0.5\"\nprocesses:\n  web:\n    command: pnpm web\n    readiness_probe:\n      http_get: { host: 127.0.0.1, path: /, port: \"${STEP_API_PORT:-3000}\" }\n")]
    [InlineData("bad-probe-host", "version: \"0.5\"\nprocesses:\n  web:\n    command: pnpm web\n    readiness_probe:\n      http_get: { host: 0.0.0.0, path: /, port: \"${STEP_WEB_PORT:-3000}\" }\n")]
    [InlineData("bad-probe-scheme", "version: \"0.5\"\nprocesses:\n  web:\n    command: pnpm web\n    readiness_probe:\n      http_get: { scheme: https, path: /, port: \"${STEP_WEB_PORT:-3000}\" }\n")]
    [InlineData("web-without-probe", "version: \"0.5\"\nprocesses:\n  web:\n    command: pnpm web\n")]
    [InlineData("orphan-command", "version: \"0.5\"\nprocesses:\n  orphan:\n    command: echo hi\n  web:\n    command: pnpm web\n    readiness_probe:\n      http_get: { port: \"${STEP_WEB_PORT:-3000}\" }\n")]
    [InlineData("exit-on-end-on-web", "version: \"0.5\"\nprocesses:\n  web:\n    command: pnpm web\n    availability: { exit_on_end: true }\n    readiness_probe:\n      http_get: { port: \"${STEP_WEB_PORT:-3000}\" }\n")]
    [InlineData("depend-on-unprobed-app", "version: \"0.5\"\nprocesses:\n  app:\n    command: ./acme-app\n    availability: { exit_on_end: true }\n  web:\n    command: pnpm web\n    depends_on:\n      app: { condition: process_completed_successfully }\n    readiness_probe:\n      http_get: { port: \"${STEP_WEB_PORT:-3000}\" }\n")]
    [InlineData("depends-on-cycle", "version: \"0.5\"\nprocesses:\n  api:\n    command: pnpm api\n    depends_on: { web: { condition: process_healthy } }\n    readiness_probe:\n      http_get: { port: \"${STEP_API_PORT:-3001}\" }\n  web:\n    command: pnpm web\n    depends_on: { api: { condition: process_healthy } }\n    readiness_probe:\n      http_get: { port: \"${STEP_WEB_PORT:-3000}\" }\n")]
    [InlineData("depends-on-list", "version: \"0.5\"\nprocesses:\n  install:\n    command: pnpm install\n  web:\n    command: pnpm web\n    depends_on: [install]\n    readiness_probe:\n      http_get: { port: \"${STEP_WEB_PORT:-3000}\" }\n")]
    [InlineData("var-in-working-dir", "version: \"0.5\"\nprocesses:\n  web:\n    command: pnpm web\n    working_dir: $HOME/web\n    readiness_probe:\n      http_get: { port: \"${STEP_WEB_PORT:-3000}\" }\n")]
    [InlineData("duplicate-key", "version: \"0.5\"\nprocesses:\n  web:\n    command: pnpm web\n    command: pnpm other\n    readiness_probe:\n      http_get: { port: \"${STEP_WEB_PORT:-3000}\" }\n")]
    [InlineData("invalid-env-key", "version: \"0.5\"\nprocesses:\n  web:\n    command: pnpm web\n    environment: [\"1BAD=ok\"]\n    readiness_probe:\n      http_get: { port: \"${STEP_WEB_PORT:-3000}\" }\n")]
    [InlineData("refused-env-bash-env", "version: \"0.5\"\nprocesses:\n  web:\n    command: pnpm web\n    environment: [\"BASH_ENV=/tmp/pwn\"]\n    readiness_probe:\n      http_get: { port: \"${STEP_WEB_PORT:-3000}\" }\n")]
    [InlineData("refused-env-ld-preload", "version: \"0.5\"\nprocesses:\n  web:\n    command: pnpm web\n    environment: [\"LD_PRELOAD=/tmp/lib.so\"]\n    readiness_probe:\n      http_get: { port: \"${STEP_WEB_PORT:-3000}\" }\n")]
    [InlineData("refused-env-dyld", "version: \"0.5\"\nprocesses:\n  web:\n    command: pnpm web\n    environment: [\"DYLD_INSERT_LIBRARIES=/tmp/lib.dylib\"]\n    readiness_probe:\n      http_get: { port: \"${STEP_WEB_PORT:-3000}\" }\n")]
    [InlineData("refused-env-path", "version: \"0.5\"\nprocesses:\n  web:\n    command: pnpm web\n    environment: [\"PATH=/tmp/bin\"]\n    readiness_probe:\n      http_get: { port: \"${STEP_WEB_PORT:-3000}\" }\n")]
    [InlineData("refused-env-home", "version: \"0.5\"\nprocesses:\n  web:\n    command: pnpm web\n    environment: [\"HOME=/tmp\"]\n    readiness_probe:\n      http_get: { port: \"${STEP_WEB_PORT:-3000}\" }\n")]
    [InlineData("refused-env-node-options", "version: \"0.5\"\nprocesses:\n  web:\n    command: pnpm web\n    environment: [\"NODE_OPTIONS=--require=/tmp/pwn.js\"]\n    readiness_probe:\n      http_get: { port: \"${STEP_WEB_PORT:-3000}\" }\n")]
    [InlineData("refused-env-host", "version: \"0.5\"\nprocesses:\n  web:\n    command: pnpm web\n    environment: [\"HOST=0.0.0.0\"]\n    readiness_probe:\n      http_get: { port: \"${STEP_WEB_PORT:-3000}\" }\n")]
    [InlineData("refused-env-msbuild", "version: \"0.5\"\nprocesses:\n  web:\n    command: pnpm web\n    environment: [\"MSBUILDDISABLENODEREUSE=0\"]\n    readiness_probe:\n      http_get: { port: \"${STEP_WEB_PORT:-3000}\" }\n")]
    [InlineData("refused-env-shared-comp", "version: \"0.5\"\nprocesses:\n  web:\n    command: pnpm web\n    environment: [\"UseSharedCompilation=true\"]\n    readiness_probe:\n      http_get: { port: \"${STEP_WEB_PORT:-3000}\" }\n")]
    [InlineData("refused-env-dotnet-server", "version: \"0.5\"\nprocesses:\n  web:\n    command: pnpm web\n    environment: [\"DOTNET_CLI_USE_MSBUILD_SERVER=1\"]\n    readiness_probe:\n      http_get: { port: \"${STEP_WEB_PORT:-3000}\" }\n")]
    [InlineData("env-file-repo-root-dot", "version: \"0.5\"\nprocesses:\n  web:\n    command: pnpm web\n    env_file: .\n    readiness_probe:\n      http_get: { port: \"${STEP_WEB_PORT:-3000}\" }\n")]
    [InlineData("env-file-repo-root-parent", "version: \"0.5\"\nprocesses:\n  web:\n    command: pnpm web\n    working_dir: apps/web\n    env_file: ../..\n    readiness_probe:\n      http_get: { port: \"${STEP_WEB_PORT:-3000}\" }\n")]
    [InlineData("tab-in-key-trailing", "version: \"0.5\"\nprocesses:\n  web\t:\n    command: pnpm web\n    readiness_probe:\n      http_get: { port: \"${STEP_WEB_PORT:-3000}\" }\n")]
    [InlineData("invalid-timeout-seconds-zero", "version: \"0.5\"\nprocesses:\n  web:\n    command: pnpm web\n    readiness_probe:\n      http_get: { port: \"${STEP_WEB_PORT:-3000}\" }\n      timeout_seconds: 0\n")]
    [InlineData("invalid-timeout-seconds-text", "version: \"0.5\"\nprocesses:\n  web:\n    command: pnpm web\n    readiness_probe:\n      http_get: { port: \"${STEP_WEB_PORT:-3000}\" }\n      timeout_seconds: fast\n")]
    [InlineData("invalid-success-threshold-zero", "version: \"0.5\"\nprocesses:\n  web:\n    command: pnpm web\n    readiness_probe:\n      http_get: { port: \"${STEP_WEB_PORT:-3000}\" }\n      success_threshold: 0\n")]
    [InlineData("invalid-unicode-escape-space", "version: \"0.5\"\nprocesses:\n  web:\n    command: \"echo \\u 041\"\n    readiness_probe:\n      http_get: { port: \"${STEP_WEB_PORT:-3000}\" }\n")]
    public async Task Strict_compose_refuses_unsupported_features(string caseName, string yaml)
    {
        using var home = new TempHome();
        await File.WriteAllTextAsync(Path.Combine(home.Path, "process-compose.yaml"), yaml, TestContext.Current.CancellationToken);

        var result = await new FileWorkshopFiles().Read(home.Path, TestContext.Current.CancellationToken);

        Assert.True(result.IsError, $"Expected refusal for case '{caseName}'");
        Assert.Equal(SindriErrors.WorkshopFileInvalid.Code, result.Error.Code);
    }

    [Fact, Trait("Lane", "integration"), UnsupportedOSPlatform("windows")]
    public async Task Env_file_symlink_escape_and_oversized_file_are_refused()
    {
        using var repo = new TempHome();
        using var outside = new TempHome();
        await File.WriteAllTextAsync(Path.Combine(outside.Path, "secret.env"), "FOO=bar\n", TestContext.Current.CancellationToken);
        _ = File.CreateSymbolicLink(Path.Combine(repo.Path, ".env"), Path.Combine(outside.Path, "secret.env"));
        var yaml = Yaml(
            "version: \"0.5\"", "processes:", "  web:", "    command: pnpm web", "    env_file: .env",
            "    readiness_probe:", "      http_get: { host: 127.0.0.1, path: /, port: \"${STEP_WEB_PORT:-3000}\" }");
        await File.WriteAllTextAsync(Path.Combine(repo.Path, "process-compose.yaml"), yaml, TestContext.Current.CancellationToken);

        Assert.Equal(SindriErrors.WorkshopFileInvalid.Code, (await new FileWorkshopFiles().Read(repo.Path, TestContext.Current.CancellationToken)).Error.Code);

        File.Delete(Path.Combine(repo.Path, ".env"));
        await File.WriteAllTextAsync(Path.Combine(repo.Path, ".env"), "BIG=" + new string('x', 65 * 1024) + "\n", TestContext.Current.CancellationToken);

        Assert.Equal(SindriErrors.WorkshopFileInvalid.Code, (await new FileWorkshopFiles().Read(repo.Path, TestContext.Current.CancellationToken)).Error.Code);
    }

    [Fact, Trait("Lane", "integration")]
    public async Task Multi_server_compose_runs_in_dependency_order_with_preallocated_step_ports_and_env_precedence()
    {
        await using var rig = new RunnerRig();
        var ct = TestContext.Current.CancellationToken;
        var (fakeHome, bunBin, cargoBin, localBin) = CreateFakeToolHome(rig.Outside);
        var orderFile = Path.Combine(rig.Worktree, "order.log");
        await WriteMultiServerFixture(rig.Worktree, orderFile, ct);

        var plan = (await new FileWorkshopFiles().Read(rig.Worktree, ct)).Value;
        var approved = ApprovePlan("spa-demo", rig.Worktree, plan);
        var runner = rig.Runner(new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["PATH"] = Environment.GetEnvironmentVariable("PATH") ?? "/usr/bin:/bin",
            ["HOME"] = fakeHome,
        });

        var started = runner.Start(approved).Value;
        var ready = await RunnerRig.Until(runner, started.Id, WorkshopRunState.Ready);

        var order = (await File.ReadAllLinesAsync(orderFile, ct)).Where(static l => l.Length > 0).ToArray();
        Assert.Equal(["install", "database", "cluster", "api-server", "web"], order, StringComparer.Ordinal);
        AssertMultiServerRuntimeOutput(ready, bunBin, cargoBin, localBin);
    }

    [Fact, Trait("Lane", "integration")]
    public async Task Native_app_kind_becomes_ready_without_url_and_clean_exit_stops_run()
    {
        await using var rig = new RunnerRig();
        var ct = TestContext.Current.CancellationToken;
        var quitFile = Path.Combine(rig.Worktree, "quit");
        await File.WriteAllTextAsync(Path.Combine(rig.Worktree, "app.py"), "import os, sys, time\nwhile not os.path.exists(sys.argv[1]):\n    time.sleep(0.05)\n", ct);
        var compose = Yaml(
            "version: \"0.5\"", "processes:", "  prep:", "    command: echo prepared",
            "  app:", $"    command: python3 app.py {quitFile}", "    depends_on:",
            "      prep: { condition: process_completed_successfully }", "    availability:", "      exit_on_end: true");
        await File.WriteAllTextAsync(Path.Combine(rig.Worktree, "process-compose.yaml"), compose, ct);

        var plan = (await new FileWorkshopFiles().Read(rig.Worktree, ct)).Value;
        var runner = rig.Runner();
        var started = runner.Start(ApprovePlan("acme-app", rig.Worktree, plan)).Value;
        var ready = await RunnerRig.Until(runner, started.Id, WorkshopRunState.Ready);

        Assert.Null(ready.Url);
        Assert.Equal([WorkshopStepState.Done, WorkshopStepState.Ready], ready.Steps.Select(static s => s.State));

        await File.WriteAllTextAsync(quitFile, "bye", ct);
        var over = await RunnerRig.Over(runner, started.Id);

        Assert.Equal(WorkshopRunState.Stopped, over.State);
        Assert.Empty(rig.Marked(started.Id));
    }

    [Fact, Trait("Lane", "integration")]
    public async Task Per_step_ready_timeout_from_compose_overrides_runner_default()
    {
        await using var rig = new RunnerRig();
        var ct = TestContext.Current.CancellationToken;
        var yaml = Yaml(
            "version: \"0.5\"", "processes:", "  web:", "    command: python3 -c \"import time; time.sleep(60)\"",
            "    readiness_probe:", "      http_get: { host: 127.0.0.1, path: /health, port: \"${STEP_WEB_PORT:-3000}\" }",
            "      initial_delay_seconds: 0", "      period_seconds: 1", "      failure_threshold: 2");
        await File.WriteAllTextAsync(Path.Combine(rig.Worktree, "process-compose.yaml"), yaml, ct);

        var plan = (await new FileWorkshopFiles().Read(rig.Worktree, ct)).Value;
        Assert.Equal(TimeSpan.FromSeconds(2), Assert.Single(plan.Steps).ReadyTimeout);

        var runner = rig.Runner(ready: TimeSpan.FromSeconds(30));
        var started = runner.Start(ApprovePlan("spa-demo", rig.Worktree, plan)).Value;
        var over = await RunnerRig.Over(runner, started.Id);

        Assert.Equal(WorkshopRunState.Failed, over.State);
        Assert.Contains("didn't answer", over.Detail, StringComparison.Ordinal);
    }

    private static void AssertMultiServerStepDetails(IReadOnlyList<WorkshopStep> steps)
    {
        var install = steps[0];
        var api = steps[2];
        var cluster = steps[3];
        var web = steps[4];
        Assert.NotNull(install.Env);
        Assert.NotNull(api.Env);
        Assert.NotNull(api.DependsOn);
        Assert.NotNull(web.Env);
        Assert.NotNull(web.DependsOn);

        Assert.Equal(["/bin/bash", "-c", "pnpm install"], install.Run, StringComparer.Ordinal);
        Assert.Null(install.ReadyTimeout);
        Assert.Equal("from-root", install.Env["SHARED_FLAG"]);
        Assert.Equal(("/health", TimeSpan.FromSeconds(30)), (api.Ready, api.ReadyTimeout));
        Assert.Equal(["database"], api.DependsOn, StringComparer.Ordinal);
        Assert.False(api.Env.ContainsKey("PORT"));
        Assert.Equal(("/", TimeSpan.FromSeconds(30)), (cluster.Ready, cluster.ReadyTimeout));
        Assert.Equal(["/bin/bash", "-c", "API_URL=http://127.0.0.1:$STEP_API_SERVER_PORT CLUSTER_URL=http://127.0.0.1:${STEP_CLUSTER_PORT} pnpm web"], web.Run, StringComparer.Ordinal);
        Assert.Equal(("apps/web", "apps/web/.env", TimeSpan.FromSeconds(125)), (web.Dir, web.Settings, web.ReadyTimeout));
        Assert.Equal(["api-server", "cluster"], web.DependsOn, StringComparer.Ordinal);
        Assert.Equal(("from-web", "from-root", "http://127.0.0.1:${STEP_API_SERVER_PORT}"), (web.Env["OVERRIDE_ME"], web.Env["SHARED_FLAG"], web.Env["API_ENDPOINT"]));
        Assert.False(web.Env.ContainsKey("PORT"));
        Assert.False(web.Env.ContainsKey("STEP_API_SERVER_PORT"));
    }

    private static (string Home, string BunBin, string CargoBin, string LocalBin) CreateFakeToolHome(string outside)
    {
        var fakeHome = Directory.CreateDirectory(Path.Combine(outside, "home")).FullName;
        var bunBin = Directory.CreateDirectory(Path.Combine(fakeHome, ".bun", "bin")).FullName;
        var cargoBin = Directory.CreateDirectory(Path.Combine(fakeHome, ".cargo", "bin")).FullName;
        var localBin = Directory.CreateDirectory(Path.Combine(fakeHome, ".local", "bin")).FullName;
        return (fakeHome, bunBin, cargoBin, localBin);
    }

    private static async Task WriteMultiServerFixture(string worktree, string orderFile, CancellationToken ct)
    {
        var webDir = Directory.CreateDirectory(Path.Combine(worktree, "apps", "web")).FullName;
        await File.WriteAllTextAsync(Path.Combine(webDir, ".env"), "FROM_FILE=filevalue123\nOVERRIDE=from-file\nPORT=3100\nHOST=0.0.0.0\nSTEP_WEB_PORT=3200\n", ct);

        var serverPy = "import http.server, os; " +
            "open(os.environ['ORDER_FILE'], 'a').write(os.environ['STEP_NAME'] + '\\n'); " +
            "print('ENV:' + os.environ['STEP_NAME'] + ':' + os.environ['PORT'] + ':' + os.environ.get('STEP_DATABASE_PORT','') + ':' + os.environ.get('STEP_API_SERVER_PORT','') + ':' + os.environ.get('STEP_CLUSTER_PORT','') + ':' + os.environ.get('STEP_WEB_PORT','') + ':' + os.environ.get('HOST','') + ':' + str(len(os.environ.get('FROM_FILE',''))) + ':' + os.environ.get('OVERRIDE','') + ':' + os.environ.get('API_LINK',''), flush=True); " +
            "http.server.HTTPServer(('127.0.0.1', int(os.environ['PORT'])), http.server.SimpleHTTPRequestHandler).serve_forever()\n";
        await File.WriteAllTextAsync(Path.Combine(worktree, "serve.py"), serverPy, ct);
        await File.WriteAllTextAsync(Path.Combine(worktree, "process-compose.yaml"), MultiServerRuntimeCompose(orderFile), ct);
    }

    private static string MultiServerRuntimeCompose(string orderFile) => Yaml(
        "version: \"0.5\"",
        "environment:",
        $"  - ORDER_FILE={orderFile}",
        "  - OVERRIDE=from-root",
        "processes:",
        "  web:",
        "    command: echo \"SHELL=$$STEP_API_SERVER_PORT\" && echo \"PATH=$$PATH\" && python3 ../../serve.py",
        "    working_dir: apps/web",
        "    env_file: .env",
        "    environment:",
        "      - STEP_NAME=web",
        "      - OVERRIDE=from-web",
        "      - API_LINK=http://127.0.0.1:${STEP_API_SERVER_PORT:-3001}",
        "      - PORT=${STEP_WEB_PORT:-3000}",
        "    depends_on: { api-server: { condition: process_healthy }, cluster: { condition: process_healthy } }",
        "    readiness_probe: { http_get: { host: 127.0.0.1, path: /, port: \"${STEP_WEB_PORT:-3000}\" } }",
        "  cluster:",
        "    command: python3 serve.py",
        "    environment: [\"STEP_NAME=cluster\", \"PORT=${STEP_CLUSTER_PORT:-3002}\"]",
        "    depends_on: { database: { condition: process_healthy } }",
        "    readiness_probe: { http_get: { host: 127.0.0.1, path: /, port: \"${STEP_CLUSTER_PORT:-3002}\" } }",
        "  api-server:",
        "    command: python3 serve.py",
        "    environment: [\"STEP_NAME=api-server\", \"PORT=${STEP_API_SERVER_PORT:-3001}\"]",
        "    depends_on: { database: { condition: process_healthy } }",
        "    readiness_probe: { http_get: { host: 127.0.0.1, path: /, port: \"${STEP_API_SERVER_PORT:-3001}\" } }",
        "  database:",
        "    command: python3 serve.py",
        "    environment: [\"STEP_NAME=database\", \"PORT=${STEP_DATABASE_PORT:-5432}\"]",
        "    depends_on: { install: { condition: process_completed_successfully } }",
        "    readiness_probe: { http_get: { host: 127.0.0.1, path: /, port: \"${STEP_DATABASE_PORT:-5432}\" } }",
        "  install:",
        "    command: echo \"install\" >> \"$$ORDER_FILE\" && echo \"PORTS=$$STEP_DATABASE_PORT,$$STEP_API_SERVER_PORT,$$STEP_CLUSTER_PORT,$$STEP_WEB_PORT\"");

    private static void AssertMultiServerRuntimeOutput(WorkshopRun ready, string bunBin, string cargoBin, string localBin)
    {
        var dbPort = ready.Steps[1].Port ?? 0;
        var clusterPort = ready.Steps[2].Port ?? 0;
        var apiPort = ready.Steps[3].Port ?? 0;
        var webPort = ready.Steps[4].Port ?? 0;
        Assert.True(dbPort > 0 && clusterPort > 0 && apiPort > 0 && webPort > 0);
        Assert.Contains(string.Create(CultureInfo.InvariantCulture, $"PORTS={dbPort},{apiPort},{clusterPort},{webPort}"), ready.Steps[0].Lines, StringComparer.Ordinal);
        Assert.Contains(string.Create(CultureInfo.InvariantCulture, $"SHELL={apiPort}"), ready.Steps[4].Lines, StringComparer.Ordinal);

        var webEnvLine = Assert.Single(ready.Steps[4].Lines, static l => l.StartsWith("ENV:web:", StringComparison.Ordinal));
        Assert.Equal(string.Create(CultureInfo.InvariantCulture, $"ENV:web:{webPort}:{dbPort}:{apiPort}:{clusterPort}:{webPort}:127.0.0.1:12:from-web:http://127.0.0.1:{apiPort}"), webEnvLine);

        var pathLine = Assert.Single(ready.Steps[4].Lines, static l => l.StartsWith("PATH=", StringComparison.Ordinal));
        Assert.Contains(bunBin, pathLine, StringComparison.Ordinal);
        Assert.Contains(cargoBin, pathLine, StringComparison.Ordinal);
        Assert.Contains(localBin, pathLine, StringComparison.Ordinal);
        Assert.Equal(string.Create(CultureInfo.InvariantCulture, $"http://127.0.0.1:{webPort}/"), ready.Url);
    }

    private static ApprovedWorkshop ApprovePlan(string repo, string worktree, WorkshopPlan plan) =>
        ApprovedWorkshop.Of(
            new WorkshopTarget(repo, worktree, worktree),
            plan,
            new WorkshopOrigin(Commit: null, Doubt: null),
            new WorkshopApproval(repo, worktree, plan.Hash, DateTimeOffset.UnixEpoch, "human:cli")).Value;

    private static string MinimalWeb(string command) => Yaml(
        "version: \"0.5\"",
        "processes:",
        "  web:",
        $"    command: {command}",
        "    readiness_probe:",
        "      http_get: { host: 127.0.0.1, path: /, port: \"${STEP_WEB_PORT:-3000}\" }");

    private static string Yaml(params string[] lines) => string.Join('\n', lines);

    private sealed class NoopProcesses : IWorkshopProcesses
    {
        public string Boot => "test";

        public IReadOnlyList<WorkshopProcess>? Read(string run) => [];

        public long? Started(int pid) => null;

        public IReadOnlyList<WorkshopListener> Listeners(int port) => [];

        public bool Signal(WorkshopProcess process, int signal) => false;
    }
}
