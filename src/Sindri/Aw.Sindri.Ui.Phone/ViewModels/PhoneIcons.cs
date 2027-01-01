namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>The tab bar's icons: our own line drawings on a 22 by 22 square, as path data.</summary>
internal static class PhoneIcons
{
    /// <summary>Three columns of different heights.</summary>
    internal const string Boards = "M 1,2 H 6 V 20 H 1 Z M 8.5,2 H 13.5 V 14 H 8.5 Z M 16,2 H 21 V 17 H 16 Z";

    internal const string Projects = "M 2,5 H 9 L 11,7 H 20 V 18 H 2 Z M 2,10 H 20";

    internal const string Reviews = "M 5,7 V 15 M 17,15 V 9 Q 17,5 13,5 H 10 M 13,2 L 10,5 L 13,8 "
        + "M 3,5 A 2,2 0 1 1 7,5 A 2,2 0 1 1 3,5 M 3,17 A 2,2 0 1 1 7,17 A 2,2 0 1 1 3,17 M 15,17 A 2,2 0 1 1 19,17 A 2,2 0 1 1 15,17";

    /// <summary>A bell.</summary>
    internal const string NeedsYou = "M 3,16 H 19 L 17,13 V 8 C 17,4.5 14.3,2 11,2 C 7.7,2 5,4.5 5,8 V 13 Z M 9,19 C 9.5,20.3 12.5,20.3 13,19";

    /// <summary>Four panes.</summary>
    internal const string LiveWall = "M 1,3 H 10 V 10 H 1 Z M 12,3 H 21 V 10 H 12 Z M 1,12 H 10 V 19 H 1 Z M 12,12 H 21 V 19 H 12 Z";

    /// <summary>A speech bubble.</summary>
    internal const string Mate = "M 2,3 H 20 V 16 H 10 L 5,20 V 16 H 2 Z";

    /// <summary>A gauge.</summary>
    internal const string Usage = "M 2,17 C 2,11 6,7 11,7 C 16,7 20,11 20,17 Z M 11,16 L 15,11";

    /// <summary>A prompt in a window.</summary>
    internal const string Terminal = "M 1,3 H 21 V 19 H 1 Z M 5,8 L 9,11 L 5,14 M 11,15 H 16";

    /// <summary>A plain square, for a tab that names none.</summary>
    internal const string Other = "M 2,2 H 20 V 20 H 2 Z";
}
