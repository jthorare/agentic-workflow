using UIKit;

namespace Aw.Sindri.Ui.iOS;

/// <summary>The iPhone head's entry point.</summary>
internal static class Program
{
    private static void Main(string[] args) => UIApplication.Main(args, principalClass: null, typeof(AppDelegate));
}
