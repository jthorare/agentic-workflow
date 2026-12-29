namespace Aw.Sindri.Core.Canvases;

/// <summary>One data block of a page (W39, #6098): never HTML, never a script and never an API call.</summary>
public sealed record CanvasBlock(string Kind)
{
    /// <summary>Plain text, heading, note, diagram source, alt text, link label or cleaned SVG.</summary>
    public string? Text { get; init; }
    /// <summary>Link address (<c lang="text">https</c> only) or inline raster data image (<c lang="text">picture</c> only).</summary>
    public string? Address { get; init; }
    /// <summary>Chart kind (<c lang="text">line</c>, <c lang="text">bar</c>, <c lang="text">donut</c>), diagram format or note tone.</summary>
    public string? Format { get; init; }
    /// <summary>Table, options or chart column headings.</summary>
    public IReadOnlyList<string>? Columns { get; init; }
    /// <summary>Table rows, numbers pairs, checklist rows, option points, chart data rows or numbered steps.</summary>
    public IReadOnlyList<IReadOnlyList<string>>? Rows { get; init; }
}
