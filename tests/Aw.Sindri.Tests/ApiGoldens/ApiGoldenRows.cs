using Aw.Kernel.Testing;

namespace Aw.Sindri.Tests.ApiGoldens;

/// <summary>
/// API P1's response bodies per route and scenario against their golden files (UI spec E-17, plan P1 unit E), one class per route group so
/// xUnit runs the groups in parallel (owner, 2026-10-18: the single serial class set the package's lane time). Each row starts its own
/// <see cref="GoldenHost"/>, so a row's answer never depends on which rows ran before it and the groups share nothing.
/// </summary>
internal static class ApiGoldenRows
{
    private static readonly NormalizationRule _profileHash = new("profileHash", "\"profileHash\": \"[0-9a-f]{64}\"", "\"profileHash\": \"<hash>\"");   // the profile names the temp home, so its hash differs every run
    private static readonly NormalizationRule _fileHash = new("fileHash", "\"fileHash\": \"[0-9a-f]{64}\"", "\"fileHash\": \"<file-hash>\"");   // the pins read's file hash, over the same temp-home profile

    public static TheoryData<string, string> Of(string group)
    {
        var rows = new TheoryData<string, string>();
        foreach (var (slug, scenario) in ApiScenarios.Groups[group])
        {
            rows.Add(slug, scenario);
        }

        return rows;
    }

    /// <summary>The rows of <paramref name="group"/> whose index in <see cref="Of(string)"/>'s order is <paramref name="shard"/> modulo <paramref name="shards"/>, so a big group splits into classes xUnit runs in parallel and every row lands in exactly one.</summary>
    public static TheoryData<string, string> Of(string group, int shard, int shards)
    {
        var rows = new TheoryData<string, string>();
        var all = ApiScenarios.Groups[group];
        for (var i = shard; i < all.Count; i += shards)
        {
            rows.Add(all[i].Slug, all[i].Scenario);
        }

        return rows;
    }

    /// <summary>The items of <paramref name="rows"/> whose index is <paramref name="shard"/> modulo <paramref name="shards"/>; the shards together hold every row exactly once.</summary>
    public static List<(string Slug, string Scenario)> Slice(IReadOnlyList<(string Slug, string Scenario)> rows, int shard, int shards)
    {
        var slice = new List<(string Slug, string Scenario)>();
        for (var i = shard; i < rows.Count; i += shards)
        {
            slice.Add(rows[i]);
        }

        return slice;
    }

    public static async Task Match(string slug, string scenario, CancellationToken ct)
    {
        await using var host = await ApiScenarios.Start(slug, scenario, ct);

        var body = await ApiScenarios.Body(host, slug, scenario, ct);

        if (string.Equals(slug, "context-pages-preview", StringComparison.Ordinal))
        {
            ApiGolden.Match(body, host.Home, slug, scenario, [_profileHash]);
            return;
        }

        if (string.Equals(slug, "context-pins", StringComparison.Ordinal))
        {
            ApiGolden.Match(body, host.Home, slug, scenario, [_fileHash]);
            return;
        }

        if (string.Equals(slug, "skills", StringComparison.Ordinal))
        {
            ApiGolden.Match(body, host.Home, slug, scenario, [new NormalizationRule("skills-folder", System.Text.RegularExpressions.Regex.Escape(SkillScenarios.FolderMask), "<skills>")]);   // the fixture folder sits in the test output
            return;
        }

        if (string.Equals(slug, "board-cards-card", StringComparison.Ordinal) && string.Equals(scenario, "waiting", StringComparison.Ordinal))
        {
            ApiGolden.Match(body, host.Home, slug, scenario, [new NormalizationRule("sent-at", "\"at\": \"[^\"]*\"", "\"at\": \"<time>\"")]);   // a waiting message carries the database's own time
            return;
        }

        ApiGolden.Match(body, host.Home, slug, scenario);
    }
}
