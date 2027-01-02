using System.Globalization;
using Aw.Evidence.Core.Geometry;
using Aw.Evidence.Core.Images;
using Aw.Evidence.Core.Ios;

namespace Aw.Evidence.Tests.Ios;

/// <summary>Made-up phone frames and element trees, at one pixel per point.</summary>
internal static class Phone
{
    internal const uint Dark = 0x101010FF;
    internal const uint Light = 0xF0F0F0FF;

    internal static RgbaImage Blank(IosPose pose) => RgbaImage.Filled(IosPoses.SizeOf(pose).W, IosPoses.SizeOf(pose).H, Dark);

    /// <summary>The dark screen with one filled rectangle per entry.</summary>
    internal static RgbaImage Drawn(IosPose pose, params (Region Area, uint Color)[] marks)
    {
        var (w, h) = (IosPoses.SizeOf(pose).W, IosPoses.SizeOf(pose).H);
        var pixels = new byte[w * h * 4];
        for (var i = 0; i < w * h; i++)
        {
            var (x, y) = (i % w, i / w);
            var color = Dark;
            foreach (var (area, mark) in marks)
            {
                color = x >= area.X && x < area.Right && y >= area.Y && y < area.Bottom ? mark : color;
            }

            (pixels[i * 4], pixels[(i * 4) + 1], pixels[(i * 4) + 2], pixels[(i * 4) + 3]) = ((byte)(color >> 24), (byte)(color >> 16), (byte)(color >> 8), (byte)color);
        }

        return RgbaImage.Create(w, h, pixels).Value;
    }

    internal static PhoneNode Node(string type, Region at, string? text = null, string? name = null, bool visible = true, bool enabled = true, params PhoneNode[] children) =>
        new(type, name, text, visible, enabled, at.X, at.Y, at.W, at.H, children);

    internal static PhoneNode Screen(IosPose pose, params PhoneNode[] children) => Node("PhoneView", new Region(0, 0, IosPoses.SizeOf(pose).W, IosPoses.SizeOf(pose).H), children: children);

    /// <summary>The driver's JSON of a screen with one button of the given height.</summary>
    internal static string Tree(IosPose pose, int buttonHeight = 44)
    {
        var size = IosPoses.SizeOf(pose);
        return string.Create(
            CultureInfo.InvariantCulture,
            $$"""{"root":{"id":"0","type":"PhoneView","automationId":"x","name":null,"text":null,"visible":true,"enabled":true,"x":0,"y":0,"width":{{size.W}},"height":{{size.H}},"children":[{"id":"0/0","type":"Button","automationId":null,"name":"Reload","text":null,"visible":true,"enabled":true,"x":16,"y":20,"width":100,"height":{{buttonHeight}},"children":[]} ] } }""");
    }

    /// <summary>The driver's JSON of a screen with a title and a text box named Reply.</summary>
    internal static string FormTree(IosPose pose, string typed)
    {
        static string Part(string type, string name, string text, int y) => string.Create(
            CultureInfo.InvariantCulture,
            $$"""{"type":"{{type}}","name":"{{name}}","text":"{{text}}","visible":true,"enabled":true,"x":16,"y":{{y}},"width":200,"height":44,"children":[]}""");
        var (w, h) = (IosPoses.SizeOf(pose).W, IosPoses.SizeOf(pose).H);
        var parts = $"{Part("TextBlock", "Title", "Retry the export", 20)},{Part("TextBox", "Reply", typed, 100)}";
        return string.Create(
            CultureInfo.InvariantCulture,
            $$"""{"root":{"type":"PhoneView","name":null,"text":null,"visible":true,"enabled":true,"x":0,"y":0,"width":{{w}},"height":{{h}},"children":[{{parts}}] } }""");
    }
}
