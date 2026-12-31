namespace Aw.Sindri.Ui.iOS.Host;

/// <summary>The iPhone head's entry point.</summary>
internal static class Program
{
    private static void Main(string[] args)
    {
        Intents.IntentNativeBridge.Register();
        UIApplication.Main(args, principalClass: null, typeof(AppDelegate));
    }
}
