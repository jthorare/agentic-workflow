using Aw.Sindri.Ui.Phone.Intents;

namespace Aw.Sindri.Ui.iOS.Host.Adapters;

/// <summary>Takes what a widget's button left in the shared App Group (WidgetDoorIntents.swift). It is read once and removed before anything is done with it.</summary>
internal static class WidgetDoors
{
    private const string Key = "widget.door";

    /// <summary>Gets what Swift posts when a button's intent ran in this process.</summary>
    internal static NSString Left { get; } = new("SindriWidgetDoor");

    /// <summary>Follows the door that was left, if there is one.</summary>
    /// <param name="host">What checks it and goes there.</param>
    /// <returns>Ends when the way is kept.</returns>
    internal static async Task Follow(PhoneIntentHost host)
    {
        using var shared = new NSUserDefaults(WidgetFile.Group, NSUserDefaultsType.SuiteName);
        using var left = shared.DataForKey(Key);
        if (left is null)
        {
            return;
        }

        shared.RemoveObject(Key);
        await host.OpenDoor(left.ToArray()).ConfigureAwait(true);
    }
}
