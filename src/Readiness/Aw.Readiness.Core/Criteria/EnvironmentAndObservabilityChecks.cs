namespace Aw.Readiness.Core.Criteria;

/// <summary>Development Environment and Debugging and Observability criteria for the C# template.</summary>
internal static class EnvironmentAndObservabilityChecks
{
    private const string Telemetry = "src/Aw.Kernel.Telemetry";

    internal static IEnumerable<CatalogueEntry> Entries()
    {
        yield return CatalogueEntry.Of(new("DE-1", Pillar.DevelopmentEnvironment, 2), "Devcontainer",
            "add .devcontainer/devcontainer.json for humans (spec §4d: never the agent sandbox)", c => Present(c, ".devcontainer/devcontainer.json", ".devcontainer.json"));
        yield return CatalogueEntry.Of(new("DE-2", Pillar.DevelopmentEnvironment, 2), "Environment template",
            "add .env.example covering every variable the packages read", c => Present(c, ".env.example"));
        yield return CatalogueEntry.Of(new("DE-3", Pillar.DevelopmentEnvironment, 2), "Local services setup",
            "keep setup.sh and list '- csharp' under language_servers: when using Serena", LocalSetup);
        yield return CatalogueEntry.Of(new("OBS-1", Pillar.DebuggingAndObservability, 3), "Structured logging (one shared JSON-lines logger)",
            "build Aw.Kernel.Telemetry's JSON-lines logger provider (spec §4b.1, W7)", c => InTelemetry(c, "ILoggerProvider", "a logger provider"));
        yield return CatalogueEntry.Of(new("OBS-2", Pillar.DebuggingAndObservability, 3), "Distributed tracing (OpenTelemetry spans)",
            "register the ActivitySources in Aw.Kernel.Telemetry's tracer provider (AddSource)", c => InTelemetry(c, ".AddSource(", "a tracer provider"));
        yield return CatalogueEntry.Of(new("OBS-3", Pillar.DebuggingAndObservability, 3), "Metrics collection (OpenTelemetry meters)",
            "register the Meters in Aw.Kernel.Telemetry's meter provider (AddMeter)", c => InTelemetry(c, ".AddMeter(", "a meter provider"));
    }

    private static Verdict LocalSetup(RepoContext c)
    {
        const string project = ".serena/project.yml";
        if (!c.Has("setup.sh") || !c.Has(project))
        {
            return Present(c, "setup.sh");
        }

        return Verdict.When(HasCSharpServer(c.Tree.ReadText(project) ?? ""),
            $"setup.sh present and {project} lists the C# server",
            $"{project} lacks a '- csharp' block entry under language_servers:");
    }

    private static bool HasCSharpServer(string config)
    {
        var inServers = false;
        foreach (var raw in config.Split('\n'))
        {
            var hash = raw.IndexOf('#', StringComparison.Ordinal);
            var line = (hash == 0 || (hash > 0 && char.IsWhiteSpace(raw[hash - 1])) ? raw[..hash] : raw).TrimEnd();
            if (line.Length == 0)
            {
                continue;
            }

            var entry = line.TrimStart();
            if (!entry.StartsWith("- ", StringComparison.Ordinal))
            {
                inServers = string.Equals(line, "language_servers:", StringComparison.Ordinal);
            }
            else if (inServers && string.Equals(entry[2..].TrimStart(), "csharp", StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    private static Verdict Present(RepoContext c, params string[] paths)
    {
        var found = c.FirstExisting(paths);
        return Verdict.When(found is not null, $"{found} present", $"no {string.Join(" or ", paths)}");
    }

    private static Verdict InTelemetry(RepoContext c, string marker, string what)
    {
        if (!c.Has($"{Telemetry}/Aw.Kernel.Telemetry.csproj"))
        {
            return Verdict.Fail($"no {Telemetry} project");
        }

        var files = c.FilesContaining(Telemetry, ".cs", marker);
        return files.Count > 0
            ? Verdict.Pass($"Aw.Kernel.Telemetry has {what}: {files[0]}")
            : Verdict.Fail($"Aw.Kernel.Telemetry has no {what} ({marker})");
    }
}
