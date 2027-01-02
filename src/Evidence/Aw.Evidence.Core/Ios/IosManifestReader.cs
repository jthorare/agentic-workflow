using System.Text.Json;
using System.Text.RegularExpressions;
using Aw.Evidence.Core.Data;
using Aw.Kernel;

namespace Aw.Evidence.Core.Ios;

/// <summary>Reads a phone screens manifest and checks its rules.</summary>
public static partial class IosManifestReader
{
    private const int MaxTimeoutSeconds = 3600;

    /// <summary>Parses and validates a phone screens manifest.</summary>
    /// <param name="utf8Json">The file's bytes.</param>
    /// <param name="options">The package's AwJson options.</param>
    /// <returns>The manifest, or AW-EVIDENCE-027 naming every problem.</returns>
    public static Result<IosManifest> Read(ReadOnlySpan<byte> utf8Json, JsonSerializerOptions options) =>
        JsonInput.Read<IosManifest>(utf8Json, options, EvidenceErrors.IosManifestInvalid).Bind(Validate);

    private static Result<IosManifest> Validate(IosManifest manifest)
    {
        var problems = new Problems();
        problems.AddIf(manifest.Schema != IosManifest.SchemaName, $"$.schema: must be {IosManifest.SchemaName}");
        problems.AddIf(
            manifest.Capture.Count == 0 || manifest.Capture.Any(string.IsNullOrEmpty),
            "$.capture: must list a program and its arguments, none empty");
        problems.AddIf(
            manifest.Baselines is { } folder && !DesktopTargetsRules.IsRepoRelative(folder),
            "$.baselines: must be a folder below the manifest's folder");
        problems.AddIf(manifest.TimeoutSeconds is < 1 or > MaxTimeoutSeconds, "$.timeoutSeconds: must be 1 to 3600");
        problems.AddIf(manifest.Screens.Count == 0, "$.screens: must list at least one screen");
        problems.AddIf(manifest.Screens.Any(static s => s is null), "$.screens: holds a null entry");
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);   // a frame is a file, and a Mac's file names ignore case
        foreach (var screen in manifest.Screens.Where(static s => s is not null))
        {
            problems.AddIf(!seen.Add(screen.Name), $"$.screens: the name '{screen.Name}' is used twice");
            CheckScreen(screen, problems);
        }

        return problems.Into(manifest, EvidenceErrors.IosManifestInvalid);
    }

    private static void CheckScreen(IosScreen screen, Problems problems)
    {
        var at = $"$.screens[{screen.Name}]";
        problems.AddIf(!ScreenName.IsMatch(screen.Name), $"{at}.name: letters, digits, '.', '_' and '-', at most 64");
        problems.AddIf(screen.Poses is { Count: 0 }, $"{at}.poses: must name at least one pose");
        problems.AddIf(screen.Looks is { Count: 0 }, $"{at}.looks: must name at least one look");
        problems.AddIf(screen.Shows is { } shows && !ScreenName.IsMatch(shows), $"{at}.shows: must be a screen's name");
        problems.AddIf(screen.Keyboard is { } box && string.IsNullOrWhiteSpace(box), $"{at}.keyboard: must name a text box");
        problems.AddIf(screen.Fold is not null && (screen.Poses is not null || screen.Keyboard is not null), $"{at}.fold: goes with neither poses nor keyboard");
        problems.AddIf(
            screen.Fold is { } fold && (string.IsNullOrWhiteSpace(fold.Box) || string.IsNullOrWhiteSpace(fold.Draft)),
            $"{at}.fold: needs a box and a draft");
        problems.AddIf(
            screen.FirstCard is { } card && (string.IsNullOrWhiteSpace(card.Within) || card.MaxTop <= 0),
            $"{at}.firstCard: needs a list's name and a maxTop above 0");
    }

    [GeneratedRegex("^[A-Za-z0-9][A-Za-z0-9._-]{0,63}\\z", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 100)]
    private static partial Regex ScreenName { get; }
}
