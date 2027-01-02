namespace Aw.Evidence.Core.Ios;

/// <summary>One frame to take: a screen, how the phone is held and what its owner chose in the settings.</summary>
/// <param name="Screen">The screen.</param>
/// <param name="Pose">The pose.</param>
/// <param name="Look">The look.</param>
public sealed record IosShot(IosScreen Screen, IosPose Pose, IosLook Look = IosLook.Light)
{
    /// <summary>The name of the frame: its folder, its picture and its approved frame share it. '&lt;screen&gt;-&lt;pose&gt;', and the look when it isn't the plain one.</summary>
    public string Name { get; } = Look == IosLook.Light
        ? $"{Screen.Name}-{IosPoses.NameOf(Pose)}"
        : $"{Screen.Name}-{IosPoses.NameOf(Pose)}-{IosLooks.NameOf(Look)}";
}
