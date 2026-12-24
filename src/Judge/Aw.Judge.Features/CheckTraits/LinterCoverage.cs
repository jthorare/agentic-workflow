using Aw.Judge.Core.Ports;

namespace Aw.Judge.Features.CheckTraits;

/// <summary>
/// Whether a repo runs a linter, so a trait that duplicates the linter's rule is not worth a model call. A linter counts
/// only when the repo has both its config file and a sign it is installed (a package.json dependency, a global.json or Directory.Build.props,
/// a pyproject table); a stray config alone does not, except ruff, whose own config file (ruff.toml) is enough. An unknown linter name never counts: the trait still runs.
/// </summary>
/// <param name="files">The repo's files.</param>
/// <param name="root">The repo's top-level directory.</param>
internal sealed class LinterCoverage(ITraitFiles files, string root)
{
    private static readonly string[] _eslintConfigs = ["eslint.config.js", "eslint.config.mjs", "eslint.config.cjs", "eslint.config.ts", ".eslintrc.json", ".eslintrc.js", ".eslintrc.cjs", ".eslintrc.yml", ".eslintrc.yaml"];

    /// <summary>Whether the repo runs this linter.</summary>
    /// <param name="linter">The name a trait gives in covered_by_linter.</param>
    /// <returns>True when its config and its installation are both there.</returns>
    internal bool Runs(string linter) => linter.Trim().ToLowerInvariant() switch
    {
        "oxlint" => (Has(".oxlintrc.json") || Has("oxlint.json")) && Mentions("package.json", "\"oxlint\""),
        "eslint" => _eslintConfigs.Any(Has) && Mentions("package.json", "\"eslint\""),
        "dotnet-format" => Has(".editorconfig") && (Has("global.json") || Has("Directory.Build.props")),
        "ruff" => Has("ruff.toml") || Has(".ruff.toml") || Mentions("pyproject.toml", "[tool.ruff"),
        _ => false,
    };

    private bool Has(string name) => files.ReadText(Path.Combine(root, name)) is not null;

    private bool Mentions(string name, string text) => files.ReadText(Path.Combine(root, name))?.Contains(text, StringComparison.Ordinal) == true;
}
