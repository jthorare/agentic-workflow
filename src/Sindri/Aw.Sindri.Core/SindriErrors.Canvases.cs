using Aw.Kernel;

namespace Aw.Sindri.Core;

public static partial class SindriErrors
{
    /// <summary>SND-CANVAS-404: no page has that id (W39, #6098).</summary>
    public static readonly ErrorDefinition CanvasNotFound = new("SND-CANVAS-404", ErrorKind.NotFound, "No such page");

    /// <summary>SND-CANVAS-001: the page, a block, a link, an image, an SVG or a size limit is invalid (W39, #6098).</summary>
    public static readonly ErrorDefinition CanvasInvalid = new("SND-CANVAS-001", ErrorKind.Invalid, "The page is not valid");

    /// <summary>SND-CANVAS-002: an agent session tried to publish, mark or remove a page outside its own card (W39, #6098).</summary>
    public static readonly ErrorDefinition CanvasNotYourCard = new("SND-CANVAS-002", ErrorKind.Forbidden, "An agent may write pages only on its own card");

    private static ErrorDefinition[] EveryCanvases() => [CanvasNotFound, CanvasInvalid, CanvasNotYourCard];
}
