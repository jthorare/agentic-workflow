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

    /// <summary>The phone couldn't save that the computer gets the address, so it wasn't sent.</summary>
    NotKept,
}
