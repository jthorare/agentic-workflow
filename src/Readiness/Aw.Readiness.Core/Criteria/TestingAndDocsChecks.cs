using System.Globalization;

namespace Aw.Readiness.Core.Criteria;

/// <summary>Testing and Documentation criteria for the C# template.</summary>
internal static class TestingAndDocsChecks
{
    private const string Agents = "AGENTS.md";
    private const int AgentByteLimit = 12288;
    private const int RuleByteLimit = 20480;
    private const string OneCommand = "dotnet test --solution AgenticWorkflow.slnx";

    internal static IEnumerable<CatalogueEntry> Entries()
    {
        yield return CatalogueEntry.Of(new("TS-1", Pillar.Testing, 1), "Unit tests exist (unit lane)",
            "add a test with Trait(\"Lane\", \"unit\") under tests/ (spec §4b.5)", c => Lane(c, "unit", "Unit"));
        yield return CatalogueEntry.Of(new("TS-2", Pillar.Testing, 3), "Integration tests exist (integration lane)",
            "add a test with Trait(\"Lane\", \"integration\") under tests/ (real SQLite or WebApplicationFactory)", c => Lane(c, "integration", "Integration"));
        yield return CatalogueEntry.Of(new("TS-3", Pillar.Testing, 3), "Tests runnable locally (one command)",
            $"list '{OneCommand}' in AGENTS.md", c => Verdict.When(c.Contains(Agents, OneCommand),
                $"AGENTS.md lists '{OneCommand}'", $"AGENTS.md doesn't list '{OneCommand}'"));
        yield return CatalogueEntry.Of(new("TS-4", Pillar.Testing, 4), "Fast CI feedback (PR CI, affected areas, lane budgets)",
            "run dotnet test on pull_request with changed-area detection and the per-test lane cap (Aw.LaneCap.Testing)", FastCi);
        yield return CatalogueEntry.Of(new("TS-5", Pillar.Testing, 4), "Flaky test detection (quarantine)",
            "add the quarantine job (spec §4e B11: in on 2 flaky failures in 7 days, out after 20 green runs)",
            c => Verdict.When(c.WorkflowsContaining("quarantine").Count > 0, RepoContext.Named(c.WorkflowsContaining("quarantine"), "quarantine job in"),
                "no workflow runs a quarantine job"));
        yield return CatalogueEntry.Of(new("DOC-1", Pillar.Documentation, 2), "AGENTS.md (covers the C# build)",
            "list dotnet commands in AGENTS.md (up to 12288 bytes) and keep each .agents/rules/*.md within 20480 bytes", AgentDocs);
        yield return CatalogueEntry.Of(new("DOC-2", Pillar.Documentation, 1), "README",
            "add README.md at the root", c => Verdict.When(c.Has("README.md"), "README.md present", "no README.md"));
        yield return CatalogueEntry.Of(new("DOC-3", Pillar.Documentation, 4), "Documentation freshness checked automatically",
            "run the installed rule, Serena and documentation checks in CI", DocFreshness);
    }

    private static Verdict Lane(RepoContext c, string trait, string attribute)
    {
        var files = c.FilesContaining("tests", ".cs", $"Trait(\"Lane\", \"{trait}\")")
            .Concat(c.FilesContaining("tests", ".cs", $"[Lane(TestLane.{attribute})]"))
            .Distinct(StringComparer.Ordinal).ToList();
        return Verdict.When(files.Count > 0, string.Create(CultureInfo.InvariantCulture, $"{files.Count} test files in the {trait} lane"),
            $"no test under tests/ carries the {trait} lane");
    }

    private static Verdict FastCi(RepoContext c)
    {
        string[] needles = ["pull_request", "dotnet test", "changed-areas", "LaneCap"];
        var missing = needles.Where(n => c.WorkflowsContaining(n).Count == 0).ToList();
        return Verdict.When(missing.Count == 0,
            "CI is configured to run dotnet test on pull_request with changed-area detection and the per-test lane cap (config only: no run or its time is checked)",
            $"no workflow has: {string.Join(", ", missing)}");
    }

    private static Verdict AgentDocs(RepoContext c)
    {
        const string rules = ".agents/rules";
        var bytes = c.Tree.ByteLength(Agents);
        if (bytes is null or > AgentByteLimit)
        {
            return SizeFailure(Agents, bytes, AgentByteLimit);
        }

        if (!c.Contains(Agents, "dotnet"))
        {
            return Verdict.Fail("AGENTS.md doesn't mention the C# build (dotnet)");
        }

        var evidence = string.Create(CultureInfo.InvariantCulture, $"{Agents} lists dotnet commands ({bytes} bytes)");
        if (c.Has(rules))
        {
            var paths = c.Tree.TryFiles(rules, ".md");
            if (paths is null)
            {
                return Verdict.Fail($"cannot list all rules under {rules}");
            }

            foreach (var path in paths)
            {
                var size = c.Tree.ByteLength(path);
                if (size is null or > RuleByteLimit)
                {
                    return SizeFailure(path, size, RuleByteLimit);
                }
            }

            evidence += "; each .agents/rules/*.md is within 20480 bytes";
        }

        return Verdict.Pass(evidence);
    }

    private static Verdict SizeFailure(string path, long? bytes, int limit) =>
        Verdict.Fail(bytes is null ? $"missing or unreadable {path}" :
            string.Create(CultureInfo.InvariantCulture, $"{path} is {bytes} bytes (limit {limit})"));

    private static Verdict DocFreshness(RepoContext c)
    {
        string[] checks = ["scripts/sync-rules.sh --check", "scripts/check-serena-config.sh", "scripts/check-doc-budgets.sh"];
        var required = checks.Where(command => c.Has(command.Split(' ')[0])).ToList();
        if (required.Count == 0)
        {
            return Verdict.Pass("no toolkit documentation checks installed");
        }

        var commands = c.Tree.Files(RepoContext.WorkflowDirectory, ".yml")
            .Concat(c.Tree.Files(RepoContext.WorkflowDirectory, ".yaml"))
            .SelectMany(path => RunCommands(c.Tree.ReadText(path) ?? "")).ToList();
        var missing = required.Where(check => !commands.Exists(command =>
            command.Equals(check, StringComparison.Ordinal) || command.StartsWith(check + " ", StringComparison.Ordinal))).ToList();
        return Verdict.When(missing.Count == 0, $"CI runs {string.Join(", ", required)}",
            $"no workflow runs {string.Join(", ", missing)}");
    }

    // Only a step's own run key counts. Nested env/with values are data.
    private static IEnumerable<string> RunCommands(string workflow)
    {
        var lines = workflow.Split('\n');
        var keyIndent = -1;
        for (var i = 0; i < lines.Length; i++)
        {
            var line = lines[i].TrimStart();
            if (line.StartsWith("- ", StringComparison.Ordinal))
            {
                line = line[2..].TrimStart();
                keyIndent = lines[i].Length - line.Length;
            }

            var indent = lines[i].Length - line.Length;
            if (indent != keyIndent || !line.StartsWith("run:", StringComparison.Ordinal))
            {
                continue;
            }

            var command = line[4..].Trim();
            if (!command.StartsWith('|') && !command.StartsWith('>'))
            {
                yield return NormalizeCommand(command);
                continue;
            }

            var block = BlockLines(lines, i + 1, indent).ToList();
            i += block.Count;
            if (command.StartsWith('>'))
            {
                yield return NormalizeCommand(string.Join(' ', block));
                continue;
            }

            foreach (var item in block)
            {
                yield return NormalizeCommand(item);
            }
        }
    }

    private static IEnumerable<string> BlockLines(string[] lines, int start, int indent)
    {
        for (var i = start; i < lines.Length; i++)
        {
            var line = lines[i].TrimStart();
            if (line.Length != 0 && lines[i].Length - line.Length <= indent)
            {
                yield break;
            }

            yield return line.TrimEnd();
        }
    }

    private static string NormalizeCommand(string line)
    {
        line = line.Trim().Trim('"', '\'');
        line = line.StartsWith("bash ", StringComparison.Ordinal) ? line[5..].TrimStart() : line;
        return line.StartsWith("./", StringComparison.Ordinal) ? line[2..] : line;
    }
}
