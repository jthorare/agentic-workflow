using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Aw.Kernel;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.ProofFiles;
using Aw.Sindri.Core.Text;

namespace Aw.Sindri.Core.Canvases;

/// <summary>Validates, cleans and hashes pages and enforces who may write or must read fenced (W39, #6098).</summary>
public static partial class CanvasRules
{
    /// <summary>The most UTF-8 bytes a cleaned page may hold (1 MiB).</summary>
    public const int MaxBytes = 1024 * 1024;
    /// <summary>The most blocks one page may hold.</summary>
    public const int MaxBlocks = 40;
    private const int MaxTitle = 200;
    private const int MaxSummary = 400;
    private const int MaxAddress = 2048;
    private static readonly string[] _defaultChartColumns = ["Label", "Value"];
    private static readonly HashSet<string> _chartKinds = new(StringComparer.Ordinal) { "line", "bar", "donut" };

    /// <summary>The closed allowlist of block kinds a page may carry.</summary>
    public static IReadOnlySet<string> BlockKinds { get; } = new HashSet<string>(StringComparer.Ordinal)
    {
        "heading", "text", "table", "numbers", "checklist", "options", "note",
        "picture", "link", "cards", "diagram", "chart", "steps", "svg",
    };

    /// <summary>Validates, cleans SVGs, scrubs secrets and hashes a page before storage.</summary>
    public static Result<CanvasPage> Prepare(CanvasPage draft, ITextScrubber scrubber)
    {
        var title = SafeText.Clean(scrubber, draft.Title, MaxTitle);
        if (title.Length == 0)
        {
            return SindriErrors.CanvasInvalid.With("Page title is required");
        }

        var summary = SafeText.Clean(scrubber, draft.Summary, MaxSummary);
        var link = CleanExternalLink(draft.ExternalLink, scrubber);
        var blocks = link.IsError ? Results.Failure<IReadOnlyList<CanvasBlock>>(link.Error) : CleanBlocks(draft.Blocks, scrubber);
        if (blocks.IsError)
        {
            return blocks.Error;
        }

        var canonical = Canonical(title, summary, link.Value, blocks.Value);
        return canonical.Length > MaxBytes
            ? SindriErrors.CanvasInvalid.With(string.Create(CultureInfo.InvariantCulture, $"Page is {canonical.Length} bytes; the limit is {MaxBytes}"))
            : draft with { Title = title, Summary = summary, ExternalLink = link.Value, Blocks = blocks.Value, ContentHash = Convert.ToHexStringLower(SHA256.HashData(canonical)) };
    }

    /// <summary>True only for an absolute <c lang="text">https://</c> address with a host.</summary>
    public static bool IsSafeLink(string address) =>
        address.Trim() is var trimmed && Uri.TryCreate(trimmed, UriKind.Absolute, out var uri)
        && string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase) && uri.Host.Length > 0 && !trimmed.Any(char.IsControl);

    /// <summary>True only for an inline base64 raster data image (never a network or file URL).</summary>
    public static bool IsSafePicture(string source) => DataImage.IsMatch(source.Trim());

    /// <summary>True only for a 64-character lowercase SHA-256 hex digest.</summary>
    public static bool IsContentHash(string hash) => ContentHashPattern.IsMatch(hash);

    /// <summary>Checks whether <paramref name="caller"/> may write, mark or remove a page on <paramref name="card"/>.</summary>
    public static Result<Unit> CanWrite(CallerContext? caller, BoardCardId? card, bool ownsCard) =>
        caller is not ({ Class: CallerClass.Human } or { Class: CallerClass.Session })
            ? SindriErrors.AuthRefused.With("Only the owner, the Mate or the card's agent may write pages")
            : caller.Class == CallerClass.Session && (card is null || !ownsCard)
                ? SindriErrors.CanvasNotYourCard.With("An agent session may write, mark or remove pages only on its own card")
                : Results.Ok();

    /// <summary>True when reading a page must fence its text as untrusted data: for every caller but a person, so for an agent, the Mate, a workflow step and an unknown caller.</summary>
    public static bool NeedsFence(CallerContext? caller) => caller is not ({ Class: CallerClass.Human, IsMate: false } or { Class: CallerClass.RemoteHuman });

    private static Result<string?> CleanExternalLink(string? externalLink, ITextScrubber scrubber) =>
        string.IsNullOrWhiteSpace(externalLink) ? Results.Success<string?>(value: null)
        : SafeText.Clean(scrubber, externalLink, MaxAddress) is var cleaned && IsSafeLink(cleaned) ? Results.Success<string?>(cleaned)
        : SindriErrors.CanvasInvalid.With("External links must use https://");

    private static Result<IReadOnlyList<CanvasBlock>> CleanBlocks(IReadOnlyList<CanvasBlock> blocks, ITextScrubber scrubber) =>
        blocks.Count > MaxBlocks
            ? SindriErrors.CanvasInvalid.With(string.Create(CultureInfo.InvariantCulture, $"Page has {blocks.Count} blocks; the limit is {MaxBlocks}"))
            : MapAll(blocks, b => CleanBlock(b, scrubber));

    private static Result<CanvasBlock> CleanBlock(CanvasBlock block, ITextScrubber scrubber) =>
        !BlockKinds.Contains(block.Kind)
            ? SindriErrors.CanvasInvalid.With($"Unknown block kind '{SafeText.Line(SafeText.Escape(block.Kind), 40)}'")
            : block.Kind switch
            {
                "svg" => CleanSvg(block, scrubber),
                "link" => CleanLink(block, scrubber),
                "picture" => CleanPicture(block, scrubber),
                "chart" => CleanChart(block, scrubber),
                "steps" => CleanSteps(block, scrubber),
                _ => CleanPlain(block, scrubber),
            };

    private static Result<CanvasBlock> CleanSvg(CanvasBlock block, ITextScrubber scrubber) =>
        block.Address is not null || string.IsNullOrWhiteSpace(block.Text)
            ? SindriErrors.CanvasInvalid.With("SVG blocks require SVG content and no address")
            : ArtifactSanitizer.Sanitize("canvas.svg", Encoding.UTF8.GetBytes(block.Text), scrubber).Match<Result<CanvasBlock>>(
                static clean => new CanvasBlock("svg") { Text = Encoding.UTF8.GetString(clean.Content.Span) },
                static error => SindriErrors.CanvasInvalid.With(error.Message));

    private static Result<CanvasBlock> CleanLink(CanvasBlock block, ITextScrubber scrubber) =>
        (block.Address is null ? string.Empty : SafeText.Clean(scrubber, block.Address, MaxAddress)) is var address && !IsSafeLink(address)
            ? SindriErrors.CanvasInvalid.With("Link blocks only allow https:// addresses")
            : new CanvasBlock("link") { Text = string.IsNullOrWhiteSpace(block.Text) ? address : SafeText.Clean(scrubber, block.Text, MaxTitle), Address = address };

    private static Result<CanvasBlock> CleanPicture(CanvasBlock block, ITextScrubber scrubber) =>
        (block.Address?.Trim() ?? string.Empty) is var source && !IsSafePicture(source)
            ? SindriErrors.CanvasInvalid.With("Picture blocks only allow inline raster data images")
            : new CanvasBlock("picture") { Text = block.Text is null ? null : SafeText.Clean(scrubber, block.Text, MaxTitle), Address = source };

    private static Result<CanvasBlock> CleanChart(CanvasBlock block, ITextScrubber scrubber) =>
        block.Address is not null || block.Format is null || !_chartKinds.Contains(block.Format) || block.Rows is not { Count: > 0 }
            ? SindriErrors.CanvasInvalid.With("Chart blocks require format line, bar or donut, data rows and no address")
            : MapAll(block.Rows, r => CleanChartRow(r, scrubber)).Map(rows => new CanvasBlock("chart")
            {
                Format = block.Format,
                Text = block.Text is null ? null : SafeText.Clean(scrubber, block.Text, MaxTitle),
                Columns = block.Columns is { Count: > 0 } ? CleanCells(block.Columns, scrubber) : _defaultChartColumns,
                Rows = rows,
            });

    private static Result<IReadOnlyList<string>> CleanChartRow(IReadOnlyList<string> row, ITextScrubber scrubber)
    {
        if (row.Count < 2 || SafeText.Clean(scrubber, row[0], MaxTitle) is not { Length: > 0 } label)
        {
            return SindriErrors.CanvasInvalid.With("Each chart row requires a non-empty label and at least one number");
        }

        var cells = new List<string>(row.Count) { label };
        for (var i = 1; i < row.Count; i++)
        {
            var cell = row[i].Trim();
            if (!double.TryParse(cell, NumberStyles.Float, CultureInfo.InvariantCulture, out var value) || !double.IsFinite(value))
            {
                return SindriErrors.CanvasInvalid.With("Chart values must be finite numbers");
            }

            cells.Add(cell);
        }

        return Results.Success<IReadOnlyList<string>>(cells);
    }

    private static Result<CanvasBlock> CleanSteps(CanvasBlock block, ITextScrubber scrubber) =>
        block.Address is not null || block.Rows is not { Count: > 0 }
            ? SindriErrors.CanvasInvalid.With("Steps blocks require at least one step and no address")
            : MapAll(block.Rows, r => CleanStepRow(r, scrubber)).Map(rows => new CanvasBlock("steps")
            {
                Text = block.Text is null ? null : SafeText.CleanBlock(scrubber, block.Text, MaxBytes + 1),
                Rows = rows,
            });

    private static Result<IReadOnlyList<string>> CleanStepRow(IReadOnlyList<string> row, ITextScrubber scrubber) =>
        row.Count >= 2 && SafeText.Clean(scrubber, row[0], MaxTitle) is { Length: > 0 } boxes && SafeText.Clean(scrubber, row[1], MaxSummary) is { Length: > 0 } sentence
            ? Results.Success<IReadOnlyList<string>>([boxes, sentence])
            : SindriErrors.CanvasInvalid.With("Each step requires boxes and one sentence");

    private static Result<CanvasBlock> CleanPlain(CanvasBlock block, ITextScrubber scrubber) =>
        block.Address is not null
            ? SindriErrors.CanvasInvalid.With("Only link and picture blocks may carry an address")
            : new CanvasBlock(block.Kind)
            {
                Text = block.Text is null ? null : SafeText.CleanBlock(scrubber, block.Text, MaxBytes + 1),
                Format = block.Format is null ? null : SafeText.Clean(scrubber, block.Format, MaxTitle),
                Columns = block.Columns is null ? null : CleanCells(block.Columns, scrubber),
                Rows = block.Rows is null ? null : CleanRows(block.Rows, scrubber),
            };

    private static Result<IReadOnlyList<TOut>> MapAll<TIn, TOut>(IReadOnlyList<TIn> items, Func<TIn, Result<TOut>> map)
    {
        var list = new List<TOut>(items.Count);
        foreach (var item in items)
        {
            var next = map(item);
            if (next.IsError)
            {
                return next.Error;
            }

            list.Add(next.Value);
        }

        return Results.Success<IReadOnlyList<TOut>>(list);
    }

    private static IReadOnlyList<string> CleanCells(IReadOnlyList<string> cells, ITextScrubber scrubber) =>
        [.. cells.Select(c => SafeText.Clean(scrubber, c, MaxSummary))];

    private static IReadOnlyList<IReadOnlyList<string>> CleanRows(IReadOnlyList<IReadOnlyList<string>> rows, ITextScrubber scrubber) =>
        [.. rows.Select(r => CleanCells(r, scrubber))];

    // Every part says its length first and an absent one is '-', so no two pages share an input (a column is not a row, null is not "").
    private static byte[] Canonical(string title, string summary, string? externalLink, IReadOnlyList<CanvasBlock> blocks)
    {
        var sb = new StringBuilder();
        AppendCells(sb, [title, summary]);
        AppendPart(sb, externalLink);
        _ = AppendLength(sb, blocks.Count);
        foreach (var block in blocks)
        {
            AppendBlock(sb, block);
        }

        return Encoding.UTF8.GetBytes(sb.ToString());
    }

    private static void AppendBlock(StringBuilder sb, CanvasBlock b)
    {
        AppendPart(sb, b.Kind);
        AppendPart(sb, b.Format);
        AppendPart(sb, b.Address);
        AppendPart(sb, b.Text);
        AppendCells(sb, b.Columns);
        _ = AppendLength(sb, b.Rows?.Count);
        foreach (var row in b.Rows ?? [])
        {
            AppendCells(sb, row);
        }
    }

    private static void AppendCells(StringBuilder sb, IReadOnlyList<string>? cells)
    {
        _ = AppendLength(sb, cells?.Count);
        foreach (var cell in cells ?? [])
        {
            AppendPart(sb, cell);
        }
    }

    private static void AppendPart(StringBuilder sb, string? part) => _ = AppendLength(sb, part?.Length).Append(part);

    private static StringBuilder AppendLength(StringBuilder sb, int? length) => length is { } known ? sb.Append(CultureInfo.InvariantCulture, $"{known}:") : sb.Append('-');

    [GeneratedRegex(@"\Adata:image/(png|jpeg|jpg|gif|webp);base64,[A-Za-z0-9+/=]+\z", RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture | RegexOptions.IgnoreCase, matchTimeoutMilliseconds: 1000)]
    private static partial Regex DataImage { get; }

    [GeneratedRegex(@"\A[0-9a-f]{64}\z", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex ContentHashPattern { get; }
}
