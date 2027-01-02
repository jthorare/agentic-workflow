namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>Why a computer doesn't have the address it should, or still has the one it shouldn't.</summary>
internal enum NoticeFault
{
    /// <summary>Apple gave this phone no address.</summary>
    NoAddress,

    /// <summary>The computer's Sindri can't take one.</summary>
    Outdated,

    /// <summary>The call didn't work.</summary>
    Failed,
}
