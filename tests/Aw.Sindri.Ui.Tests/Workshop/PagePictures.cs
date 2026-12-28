using Aw.Sindri.Ui.Platform;

namespace Aw.Sindri.Ui.Tests.Workshop;

/// <summary>Pictures of 100 by 100 pixels.</summary>
internal static class PagePictures
{
    private const int Count = 100 * 100;

    /// <summary>A PNG file of a small page, made up: a bar, two lines and a red button.</summary>
    internal static byte[] File { get; } = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAPAAAACWCAIAAABvmpKCAAABeElEQVR42u3ZMQ3AMAxFwQDL4LGQPBdJIYVMpI6hkCFL3ZMOgfWGL7n164EymhMgaBA0CBoEjaBB0CBoEDQIGkGDoEHQIGgQNIIGQYOgQdAgaAQNnwt6zhfKEDSCBkGDoEHQCBoEDYIGQYOgETT8J+jMGzYJGkGbHCBoBA2CBkGDoEHQCBp8CvFYETSCNjlA0AgaBA2CBkEjaBA0CBoEDYJG0CBoEDQI+oQRUYyIBS1oQQta0IIWtKAFLWhBC1rQCFrQgha0oAUtaEELWtCCFrSgBS1oQQta0IIWtKAFLWhBC1rQgha0oAUtaEELWtCCFrSgBS1oQSNoEDQIGgQNgkbQIGgQNAgaBI2gQdAgaBA0CBpBg6BB0CBoEDSCBkGDoEHQIGgEDYIGQYOgETQIGgQNggZBI2gQNAgaBA2CRtAgaBA0CBoEjaBB0CBoEDQIGkGDoEHQIGgQNIIGQYOgQdAgaAQNggZBg6ARtBMgaBA0CBoEjaChhAX148dttS8T2wAAAABJRU5ErkJggg==");

    /// <summary>One colour, with some pixels of another.</summary>
    internal static PagePicture Of(byte ground, int others = 0, byte other = 255)
    {
        var pixels = new byte[Count * 4];
        for (var i = 0; i < Count; i++)
        {
            var shade = i < others ? other : ground;
            (pixels[i * 4], pixels[(i * 4) + 1], pixels[(i * 4) + 2], pixels[(i * 4) + 3]) = (shade, shade, shade, 255);
        }

        return new PagePicture(File, pixels);
    }
}
