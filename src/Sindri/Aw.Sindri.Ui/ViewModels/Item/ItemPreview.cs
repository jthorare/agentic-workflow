using System.Runtime.InteropServices;

namespace Aw.Sindri.Ui.ViewModels.Item;

/// <summary>What the item list already holds for an item, so its sheet shows title and status on frame 1 with no skeleton (#3136).</summary>
/// <param name="Title">The item's title.</param>
/// <param name="Repo">The item's repo, or empty.</param>
/// <param name="StateWord">The item's state as a word.</param>
/// <param name="Age">How long since the item entered its state.</param>
/// <param name="Step">The engine step, or empty.</param>
[StructLayout(LayoutKind.Auto)]
internal readonly record struct ItemPreview(string Title, string Repo, string StateWord, string Age, string Step);
